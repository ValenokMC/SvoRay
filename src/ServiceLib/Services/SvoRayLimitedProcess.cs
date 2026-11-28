using System.ComponentModel;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace ServiceLib.Services;

/// <summary>
/// Starts a program without SvoRay's administrator rights. SvoRay runs elevated (TUN, the kill
/// switch), and a helper it starts would inherit that: the FreeTurn client would write its state
/// next to its exe in the program folder and open the browser as administrator. The child gets a
/// restricted copy of SvoRay's own token instead: the Administrators group only denies, every
/// privilege but the basic ones is gone, and the integrity level is medium, as for a program the
/// user starts from the desktop. A restricted copy of the caller's own token needs no privilege
/// to start a process with (CreateProcessAsUser), so this needs neither Explorer's token nor the
/// Secondary Logon service, and the output pipes work as with <see cref="Process.Start()"/>.
/// The process starts suspended, so the caller can put it into a job before it runs.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SvoRayLimitedProcess : IDisposable
{
    public const string MediumIntegritySid = "S-1-16-8192";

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
        var pipes = new List<nint>();
        var pinned = new List<GCHandle>();
        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), TokenQuery | TokenDuplicate | TokenAssignPrimary | TokenAdjustDefault, out token))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcessToken");
            }

            var administrators = Pin(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), pinned);
            var disable = new SidAndAttributes { Sid = administrators, Attributes = 0 };
            if (!CreateRestrictedToken(token, DisableMaxPrivilege, 1, [disable], 0, null, 0, null, out restricted))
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

                if (IsAboveMedium(token))
                {
                    var label = new TokenMandatoryLabel
                    {
                        Label = new SidAndAttributes { Sid = Pin(new SecurityIdentifier(MediumIntegritySid), pinned), Attributes = SeGroupIntegrity },
                    };
                    SetTokenStruct(restricted, TokenInformationClass.TokenIntegrityLevel, label, extra: GetLengthSid(label.Label.Sid));
                }
            }

            var inherit = new SecurityAttributes { Length = Marshal.SizeOf<SecurityAttributes>(), InheritHandle = 1 };
            var (inRead, inWrite) = CreateInheritablePipe(ref inherit, parentEnd: 1, pipes);
            var (outRead, outWrite) = CreateInheritablePipe(ref inherit, parentEnd: 0, pipes);
            var (errRead, errWrite) = CreateInheritablePipe(ref inherit, parentEnd: 0, pipes);

            var startup = new StartupInfo
            {
                Cb = Marshal.SizeOf<StartupInfo>(),
                Flags = StartfUseStdHandles,
                StdInput = inRead,
                StdOutput = outWrite,
                StdError = errWrite,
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
                    CreateSuspended | CreateNoWindow | CreateUnicodeEnvironment, environmentBlock, workingDirectory,
                    ref startup, out var info))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcessAsUser");
            }

            // The child holds its ends now; the parent keeps only its own.
            foreach (var handle in new[] { inRead, outWrite, errWrite, inWrite })
            {
                CloseHandle(handle);
                pipes.Remove(handle);
            }
            var output = new StreamReader(new FileStream(new SafeFileHandle(outRead, true), FileAccess.Read, 4096, false), Encoding.UTF8);
            pipes.Remove(outRead);
            var error = new StreamReader(new FileStream(new SafeFileHandle(errRead, true), FileAccess.Read, 4096, false), Encoding.UTF8);
            pipes.Remove(errRead);

            // The handle stays open until Dispose, so the id cannot be reused meanwhile.
            return new SvoRayLimitedProcess(Process.GetProcessById(info.ProcessId), info.Process, info.Thread, output, error);
        }
        finally
        {
            if (environmentBlock != 0)
            {
                Marshal.FreeHGlobal(environmentBlock);
            }
            foreach (var handle in pipes)
            {
                CloseHandle(handle);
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

    private static bool IsAboveMedium(nint token)
    {
        GetTokenInformation(token, TokenInformationClass.TokenIntegrityLevel, 0, 0, out var length);
        var buffer = Marshal.AllocHGlobal(length);
        try
        {
            if (!GetTokenInformation(token, TokenInformationClass.TokenIntegrityLevel, buffer, length, out _))
            {
                return true;
            }
            var label = Marshal.PtrToStructure<TokenMandatoryLabel>(buffer);
            var sid = new SecurityIdentifier(label.Label.Sid);
            var rid = uint.Parse(sid.Value[(sid.Value.LastIndexOf('-') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
            return rid > 0x2000;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static (nint Read, nint Write) CreateInheritablePipe(ref SecurityAttributes attributes, int parentEnd, List<nint> handles)
    {
        if (!CreatePipe(out var read, out var write, ref attributes, 0))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreatePipe");
        }
        handles.Add(read);
        handles.Add(write);
        // Only the child's end is inherited.
        var parent = parentEnd == 0 ? read : write;
        if (!SetHandleInformation(parent, HandleFlagInherit, 0))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "SetHandleInformation");
        }
        return (read, write);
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
    private const int StartfUseStdHandles = 0x100;
    private const uint HandleFlagInherit = 0x1;
    private const uint CreateSuspended = 0x4;
    private const uint CreateNoWindow = 0x08000000;
    private const uint CreateUnicodeEnvironment = 0x400;

    private enum TokenInformationClass
    {
        TokenOwner = 4,
        TokenDefaultDacl = 6,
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
    private struct SecurityAttributes
    {
        public int Length;
        public nint SecurityDescriptor;
        public int InheritHandle;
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
    private static extern uint ResumeThread(nint thread);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CreatePipe(out nint read, out nint write, ref SecurityAttributes attributes, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetHandleInformation(nint handle, uint mask, uint flags);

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
        string currentDirectory, ref StartupInfo startupInfo, out ProcessInformation processInformation);

    #endregion Win32
}
