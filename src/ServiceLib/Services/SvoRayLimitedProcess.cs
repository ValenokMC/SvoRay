using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace ServiceLib.Services;

/// <summary>
/// Starts a program without SvoRay's administrator rights. SvoRay runs elevated (TUN, the kill
/// switch), and a helper it starts would inherit that: the FreeTurn client would write its state
/// next to its exe in the program folder and open the browser as administrator. The child gets a
/// restricted copy of SvoRay's own token instead: every group the elevation added (Administrators,
/// Backup Operators and the like, the domain admin groups) only denies, every privilege but the
/// basic ones is gone, and the integrity level is medium, as for a program the user starts from
/// the desktop. A restricted copy of the caller's own token needs no privilege to start a process
/// with (CreateProcessAsUser), so this needs neither Explorer's token nor the Secondary Logon
/// service.
/// <para>
/// Only the child's three standard handles are inherited (a handle list), so it gets nothing of
/// SvoRay's, such as the pipes of a core started at the same moment. Its output arrives on named
/// pipes SvoRay reads asynchronously, so closing them ends a read even when some other process
/// still holds the writing end. The process starts suspended, so the caller can put it into a
/// job before it runs; anything that fails before the caller gets it terminates it.
/// </para>
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SvoRayLimitedProcess : IDisposable
{
    public const string MediumIntegritySid = "S-1-16-8192";
    public const uint SeGroupEnabled = 0x4;
    public const uint SeGroupUseForDenyOnly = 0x10;

    /// <summary>Local groups that carry rights an ordinary desktop program never has.</summary>
    private static readonly string[] _privilegedLocalGroups =
    [
        "S-1-5-32-544", // Administrators
        "S-1-5-32-547", // Power Users
        "S-1-5-32-548", // Account Operators
        "S-1-5-32-549", // Server Operators
        "S-1-5-32-550", // Print Operators
        "S-1-5-32-551", // Backup Operators
        "S-1-5-32-556", // Network Configuration Operators
    ];

    /// <summary>Domain Admins, Schema Admins, Enterprise Admins: S-1-5-21-…-512/518/519.</summary>
    private static readonly string[] _privilegedDomainRids = ["-512", "-518", "-519"];

    private nint _processHandle;
    private nint _threadHandle;

    public Process Process { get; }
    public StreamReader Output { get; }
    public StreamReader Error { get; }

    private SvoRayLimitedProcess(Process process, nint processHandle, nint threadHandle, StreamReader output, StreamReader error)
    {
        Process = process;
        _processHandle = processHandle;
        _threadHandle = threadHandle;
        Output = output;
        Error = error;
    }

    /// <summary>The process handle with full access, for a job object.</summary>
    public nint Handle => _processHandle;

    /// <summary>Lets the suspended process run.</summary>
    public void Resume()
    {
        if (_threadHandle != 0)
        {
            if (ResumeThread(_threadHandle) == uint.MaxValue)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "ResumeThread");
            }
            CloseHandle(_threadHandle);
            _threadHandle = 0;
        }
    }

    /// <summary>Ends the process; for a child that must not run, such as one that never got into its job.</summary>
    public void Terminate()
    {
        if (_processHandle != 0)
        {
            TerminateProcess(_processHandle, 1);
        }
    }

    /// <summary>
    /// Starts <paramref name="exe"/> suspended with <paramref name="arguments"/> (each one quoted
    /// as Windows programs read them back) and exactly <paramref name="environment"/>.
    /// </summary>
    public static SvoRayLimitedProcess Start(string exe, IReadOnlyList<string> arguments, string workingDirectory,
        IReadOnlyDictionary<string, string> environment)
    {
        nint token = 0;
        nint restricted = 0;
        nint environmentBlock = 0;
        nint attributeList = 0;
        nint processHandle = 0;
        nint threadHandle = 0;
        var pinned = new List<GCHandle>();
        NamedPipeServerStream? outServer = null;
        NamedPipeServerStream? errServer = null;
        SafeFileHandle? outClient = null;
        SafeFileHandle? errClient = null;
        SafeFileHandle? input = null;
        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), TokenQuery | TokenDuplicate | TokenAssignPrimary | TokenAdjustDefault, out token))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcessToken");
            }

            var disable = DenyOnlyGroups(token)
                .Select(sid => new SidAndAttributes { Sid = Pin(new SecurityIdentifier(sid), pinned), Attributes = 0 })
                .ToArray();
            if (!CreateRestrictedToken(token, DisableMaxPrivilege, (uint)disable.Length, disable, 0, null, 0, null, out restricted))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateRestrictedToken");
            }

            using (var identity = WindowsIdentity.GetCurrent())
            {
                var user = identity.User ?? throw new InvalidOperationException("No user SID.");
                // The Administrators group owned what the elevated token created; it only denies now.
                SetTokenStruct(restricted, TokenInformationClass.TokenOwner, new TokenOwnerInfo { Owner = Pin(user, pinned) });

                var dacl = new RawSecurityDescriptor($"D:(A;;GA;;;{user.Value})(A;;GA;;;SY)(A;;GA;;;BA)").DiscretionaryAcl!;
                var daclBytes = new byte[dacl.BinaryLength];
                dacl.GetBinaryForm(daclBytes, 0);
                var daclHandle = GCHandle.Alloc(daclBytes, GCHandleType.Pinned);
                pinned.Add(daclHandle);
                SetTokenStruct(restricted, TokenInformationClass.TokenDefaultDacl, new TokenDefaultDaclInfo { DefaultDacl = daclHandle.AddrOfPinnedObject() });
            }
            if (IntegrityRid(token) > 0x2000)
            {
                var label = new TokenMandatoryLabel
                {
                    Label = new SidAndAttributes { Sid = Pin(new SecurityIdentifier(MediumIntegritySid), pinned), Attributes = SeGroupIntegrity },
                };
                SetTokenStruct(restricted, TokenInformationClass.TokenIntegrityLevel, label, extra: GetLengthSid(label.Label.Sid));
            }

            (outServer, outClient) = CreateOutputPipe();
            (errServer, errClient) = CreateOutputPipe();
            input = CreateFile("NUL", GenericRead, FileShareRead | FileShareWrite, 0, OpenExisting, 0, 0);
            if (input.IsInvalid)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateFile(NUL)");
            }

            var childHandles = new[] { input.DangerousGetHandle(), outClient.DangerousGetHandle(), errClient.DangerousGetHandle() };
            // Inheritable only now, and only these three through the handle list below.
            foreach (var handle in childHandles)
            {
                if (!SetHandleInformation(handle, HandleFlagInherit, HandleFlagInherit))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "SetHandleInformation");
                }
            }
            var listHandle = GCHandle.Alloc(childHandles, GCHandleType.Pinned);
            pinned.Add(listHandle);
            nint listSize = 0;
            InitializeProcThreadAttributeList(0, 1, 0, ref listSize);
            attributeList = Marshal.AllocHGlobal(listSize);
            if (!InitializeProcThreadAttributeList(attributeList, 1, 0, ref listSize))
            {
                Marshal.FreeHGlobal(attributeList);
                attributeList = 0;
                throw new Win32Exception(Marshal.GetLastWin32Error(), "InitializeProcThreadAttributeList");
            }
            if (!UpdateProcThreadAttribute(attributeList, 0, ProcThreadAttributeHandleList, listHandle.AddrOfPinnedObject(),
                    (nint)(nint.Size * childHandles.Length), 0, 0))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "UpdateProcThreadAttribute");
            }

            var startup = new StartupInfoEx
            {
                StartupInfo = new StartupInfo
                {
                    Cb = Marshal.SizeOf<StartupInfoEx>(),
                    Flags = StartfUseStdHandles,
                    StdInput = childHandles[0],
                    StdOutput = childHandles[1],
                    StdError = childHandles[2],
                },
                AttributeList = attributeList,
            };
            var commandLine = new StringBuilder();
            AppendArgument(commandLine, exe);
            foreach (var argument in arguments)
            {
                AppendArgument(commandLine, argument);
            }
            // Copied whole, with its inner terminators, which a string parameter would not promise.
            environmentBlock = Marshal.StringToHGlobalUni(BuildEnvironmentBlock(environment));

            if (!CreateProcessAsUser(restricted, exe, commandLine, 0, 0, true,
                    CreateSuspended | CreateNoWindow | CreateUnicodeEnvironment | ExtendedStartupInfoPresent,
                    environmentBlock, workingDirectory, ref startup, out var info))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcessAsUser");
            }
            processHandle = info.Process;
            threadHandle = info.Thread;

            // The child holds its ends now; the parent keeps only the reading ones.
            input.Dispose();
            outClient.Dispose();
            errClient.Dispose();

            // The handle stays open until Dispose, so the id cannot be reused meanwhile.
            var result = new SvoRayLimitedProcess(Process.GetProcessById(info.ProcessId), processHandle, threadHandle,
                new StreamReader(outServer, Encoding.UTF8), new StreamReader(errServer, Encoding.UTF8));
            processHandle = 0;
            threadHandle = 0;
            outServer = null;
            errServer = null;
            return result;
        }
        finally
        {
            if (processHandle != 0)
            {
                // Created, but the caller never got it: it must not stay suspended outside any job.
                TerminateProcess(processHandle, 1);
                CloseHandle(processHandle);
            }
            if (threadHandle != 0)
            {
                CloseHandle(threadHandle);
            }
            outServer?.Dispose();
            errServer?.Dispose();
            outClient?.Dispose();
            errClient?.Dispose();
            input?.Dispose();
            if (attributeList != 0)
            {
                DeleteProcThreadAttributeList(attributeList);
                Marshal.FreeHGlobal(attributeList);
            }
            if (environmentBlock != 0)
            {
                Marshal.FreeHGlobal(environmentBlock);
            }
            foreach (var handle in pinned)
            {
                handle.Free();
            }
            if (restricted != 0)
            {
                CloseHandle(restricted);
            }
            if (token != 0)
            {
                CloseHandle(token);
            }
        }
    }

    /// <summary>
    /// The groups the child gets only for denying: Administrators and the other privileged local
    /// and domain groups when present, and every group that is enabled in the elevated token but
    /// only denies (or is missing) in its linked, unelevated twin.
    /// </summary>
    private static HashSet<string> DenyOnlyGroups(nint token)
    {
        var deny = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "S-1-5-32-544" };
        var elevated = ReadGroups(token);
        foreach (var (sid, attributes) in elevated)
        {
            if (_privilegedLocalGroups.Contains(sid, StringComparer.OrdinalIgnoreCase)
                || (sid.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase) && _privilegedDomainRids.Any(sid.EndsWith)))
            {
                deny.Add(sid);
            }
        }

        var linked = ReadLinkedGroups(token);
        if (linked is not null)
        {
            var unelevated = linked.ToDictionary(g => g.Sid, g => g.Attributes, StringComparer.OrdinalIgnoreCase);
            foreach (var (sid, attributes) in elevated)
            {
                if ((attributes & SeGroupEnabled) == 0 || (attributes & (SeGroupIntegrity | SeGroupLogonId)) != 0)
                {
                    continue;
                }
                if (!unelevated.TryGetValue(sid, out var plain) || (plain & SeGroupUseForDenyOnly) != 0)
                {
                    deny.Add(sid);
                }
            }
        }
        return deny;
    }

    /// <summary>The groups of a process's token with their attributes; for tests and checks.</summary>
    public static List<(string Sid, uint Attributes)> ReadProcessGroups(nint processHandle)
    {
        if (!OpenProcessToken(processHandle, TokenQuery, out var token))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcessToken");
        }
        try
        {
            return ReadGroups(token);
        }
        finally
        {
            CloseHandle(token);
        }
    }

    /// <summary>The integrity level RID of a process's token (0x2000 medium, 0x3000 high).</summary>
    public static uint ReadProcessIntegrity(nint processHandle)
    {
        if (!OpenProcessToken(processHandle, TokenQuery, out var token))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcessToken");
        }
        try
        {
            return IntegrityRid(token);
        }
        finally
        {
            CloseHandle(token);
        }
    }

    /// <summary>
    /// Appends one argument the way CommandLineToArgvW and Go's runtime split it again: quoted
    /// when it has spaces, tabs or quotes, with the backslashes before a quote doubled.
    /// </summary>
    public static void AppendArgument(StringBuilder commandLine, string argument)
    {
        if (commandLine.Length > 0)
        {
            commandLine.Append(' ');
        }
        if (argument.Length > 0 && argument.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0)
        {
            commandLine.Append(argument);
            return;
        }
        commandLine.Append('"');
        var backslashes = 0;
        foreach (var c in argument)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }
            if (c == '"')
            {
                commandLine.Append('\\', (backslashes * 2) + 1).Append('"');
            }
            else
            {
                commandLine.Append('\\', backslashes).Append(c);
            }
            backslashes = 0;
        }
        commandLine.Append('\\', backslashes * 2).Append('"');
    }

    private static string BuildEnvironmentBlock(IReadOnlyDictionary<string, string> environment)
    {
        var block = new StringBuilder();
        foreach (var (name, value) in environment.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (name.IsNullOrEmpty() || name.Contains('=') || name.Contains('\0') || value.Contains('\0'))
            {
                continue;
            }
            block.Append(name).Append('=').Append(value).Append('\0');
        }
        return block.Append('\0').ToString();
    }

    /// <summary>
    /// A pipe the child writes its output into: SvoRay keeps the server end, read with overlapped
    /// I/O, and passes the client end on. Only SvoRay's user can open it.
    /// </summary>
    private static (NamedPipeServerStream Server, SafeFileHandle Client) CreateOutputPipe()
    {
        var name = $"svoray-freeturn-{Guid.NewGuid():N}";
        // With a buffer the child's writes return at once, as with an anonymous pipe; without one a
        // stream nobody happens to be reading at that moment would stop the child on its next line.
        var server = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, inBufferSize: 64 * 1024, outBufferSize: 0);
        try
        {
            var client = CreateFile($@"\\.\pipe\{name}", GenericWrite, 0, 0, OpenExisting, 0, 0);
            if (client.IsInvalid)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateFile(pipe)");
            }
            server.WaitForConnection();
            return (server, client);
        }
        catch
        {
            server.Dispose();
            throw;
        }
    }

    private static List<(string Sid, uint Attributes)> ReadGroups(nint token)
    {
        GetTokenInformation(token, TokenInformationClass.TokenGroups, 0, 0, out var length);
        var buffer = Marshal.AllocHGlobal(length);
        try
        {
            if (!GetTokenInformation(token, TokenInformationClass.TokenGroups, buffer, length, out _))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "GetTokenInformation(TokenGroups)");
            }
            var count = Marshal.ReadInt32(buffer);
            var entrySize = Marshal.SizeOf<SidAndAttributes>();
            var groups = new List<(string, uint)>(count);
            for (var i = 0; i < count; i++)
            {
                // TOKEN_GROUPS: a DWORD count, then the array aligned like a pointer.
                var entry = Marshal.PtrToStructure<SidAndAttributes>(buffer + nint.Size + (i * entrySize));
                groups.Add((new SecurityIdentifier(entry.Sid).Value, entry.Attributes));
            }
            return groups;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>The groups of the unelevated twin of an elevated token; null without one (UAC off, not elevated).</summary>
    private static List<(string Sid, uint Attributes)>? ReadLinkedGroups(nint token)
    {
        var size = Marshal.SizeOf<TokenLinkedTokenInfo>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (!GetTokenInformation(token, TokenInformationClass.TokenLinkedToken, buffer, size, out _))
            {
                return null;
            }
            var linked = Marshal.PtrToStructure<TokenLinkedTokenInfo>(buffer).LinkedToken;
            if (linked == 0)
            {
                return null;
            }
            try
            {
                return ReadGroups(linked);
            }
            finally
            {
                CloseHandle(linked);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static uint IntegrityRid(nint token)
    {
        GetTokenInformation(token, TokenInformationClass.TokenIntegrityLevel, 0, 0, out var length);
        var buffer = Marshal.AllocHGlobal(length);
        try
        {
            if (!GetTokenInformation(token, TokenInformationClass.TokenIntegrityLevel, buffer, length, out _))
            {
                // Unknown counts as high, so the level is set rather than left as it was.
                return 0x3000;
            }
            var label = Marshal.PtrToStructure<TokenMandatoryLabel>(buffer);
            var sid = new SecurityIdentifier(label.Label.Sid).Value;
            return uint.Parse(sid[(sid.LastIndexOf('-') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static nint Pin(SecurityIdentifier sid, List<GCHandle> pinned)
    {
        var bytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(bytes, 0);
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        pinned.Add(handle);
        return handle.AddrOfPinnedObject();
    }

    private static void SetTokenStruct<T>(nint token, TokenInformationClass type, T value, int extra = 0) where T : struct
    {
        var size = Marshal.SizeOf<T>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(value, buffer, false);
            if (!SetTokenInformation(token, type, buffer, size + extra))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"SetTokenInformation({type})");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public void Dispose()
    {
        if (_threadHandle != 0)
        {
            CloseHandle(_threadHandle);
            _threadHandle = 0;
        }
        if (_processHandle != 0)
        {
            CloseHandle(_processHandle);
            _processHandle = 0;
        }
        Output.Dispose();
        Error.Dispose();
        Process.Dispose();
    }

    #region Win32

    private const uint TokenQuery = 0x0008;
    private const uint TokenDuplicate = 0x0002;
    private const uint TokenAssignPrimary = 0x0001;
    private const uint TokenAdjustDefault = 0x0080;
    private const uint DisableMaxPrivilege = 0x1;
    private const uint SeGroupIntegrity = 0x20;
    private const uint SeGroupLogonId = 0xC0000000;
    private const int StartfUseStdHandles = 0x100;
    private const uint HandleFlagInherit = 0x1;
    private const uint CreateSuspended = 0x4;
    private const uint CreateNoWindow = 0x08000000;
    private const uint CreateUnicodeEnvironment = 0x400;
    private const uint ExtendedStartupInfoPresent = 0x80000;
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareRead = 0x1;
    private const uint FileShareWrite = 0x2;
    private const uint OpenExisting = 3;
    private static readonly nint ProcThreadAttributeHandleList = 0x20002;

    private enum TokenInformationClass
    {
        TokenGroups = 2,
        TokenOwner = 4,
        TokenDefaultDacl = 6,
        TokenLinkedToken = 19,
        TokenIntegrityLevel = 25,
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SidAndAttributes
    {
        public nint Sid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenMandatoryLabel
    {
        public SidAndAttributes Label;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenOwnerInfo
    {
        public nint Owner;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenDefaultDaclInfo
    {
        public nint DefaultDacl;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenLinkedTokenInfo
    {
        public nint LinkedToken;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Cb;
        public string? Reserved;
        public string? Desktop;
        public string? Title;
        public int X;
        public int Y;
        public int XSize;
        public int YSize;
        public int XCountChars;
        public int YCountChars;
        public int FillAttribute;
        public int Flags;
        public short ShowWindow;
        public short Reserved2;
        public nint Reserved2Pointer;
        public nint StdInput;
        public nint StdOutput;
        public nint StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public StartupInfo StartupInfo;
        public nint AttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public nint Process;
        public nint Thread;
        public int ProcessId;
        public int ThreadId;
    }

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(nint handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool TerminateProcess(nint process, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint ResumeThread(nint thread);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetHandleInformation(nint handle, uint mask, uint flags);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string fileName, uint access, uint share, nint securityAttributes,
        uint creationDisposition, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(nint list, int count, int flags, ref nint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(nint list, uint flags, nint attribute, nint value, nint size,
        nint previousValue, nint returnSize);

    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(nint list);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(nint process, uint access, out nint token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CreateRestrictedToken(nint token, uint flags, uint disableCount, SidAndAttributes[] sidsToDisable,
        uint deleteCount, SidAndAttributes[]? privilegesToDelete, uint restrictCount, SidAndAttributes[]? sidsToRestrict, out nint newToken);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetTokenInformation(nint token, TokenInformationClass type, nint information, int length);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(nint token, TokenInformationClass type, nint information, int length, out int returned);

    [DllImport("advapi32.dll")]
    private static extern int GetLengthSid(nint sid);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessAsUser(nint token, string applicationName, StringBuilder commandLine,
        nint processAttributes, nint threadAttributes, bool inheritHandles, uint creationFlags, nint environment,
        string currentDirectory, ref StartupInfoEx startupInfo, out ProcessInformation processInformation);

    #endregion Win32
}
