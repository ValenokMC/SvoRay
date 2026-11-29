using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace ServiceLib.Common;

/// <summary>
/// Refuses to start a program from SvoRay's bin folder (<see cref="Utils.GetCoreBinPath"/>) when
/// someone other than an administrator could have changed it.
/// </summary>
/// <remarks>
/// SvoRay runs elevated, so every core it starts runs as administrator. The installer puts it
/// in Program Files and locks the folder (build/SvoRay.iss, SetProgramFolderAcl), but a ZIP copy
/// unpacked into Downloads, or an install in a folder like C:\SvoRay made by an older installer,
/// can be written by any program of the user: one could swap xray.exe or drop a DLL next to it
/// and be run as administrator at the next connect. Only Windows is checked; elsewhere the
/// package manager owns the folder.
/// </remarks>
public static class SvoRayCoreGuard
{
    // Rights that let their holder change what runs: write or add files and folders, delete or
    // rename entries, rewrite the DACL or take ownership, and the generic rights that include them.
    // The access mask bits as numbers: FileSystemRights itself is marked Windows-only.
    private const int WriteData = 0x2; // also: add a file to a folder
    private const int AppendData = 0x4; // also: add a subfolder
    private const int DeleteChild = 0x40;
    private const int Delete = 0x10000;
    private const int WriteDac = 0x40000;
    private const int WriteOwner = 0x80000;
    private const int GenericAll = 0x10000000;
    private const int GenericWrite = 0x40000000;

    private const int WriteMask =
        WriteData | AppendData | DeleteChild | Delete | WriteDac | WriteOwner | GenericAll | GenericWrite;

    // On the folder holding the program folder, only what lets one remove or rename it.
    private const int ParentMask = DeleteChild | WriteDac | WriteOwner | GenericAll;

    private static readonly HashSet<string> TrustedSids =
    [
        "S-1-5-18", // SYSTEM
        "S-1-5-32-544", // Administrators
        "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", // TrustedInstaller
        "S-1-3-0", // CREATOR OWNER: only ever an inheritable placeholder
        "S-1-3-4", // OWNER RIGHTS: the owner, which is checked to be trusted itself
    ];

    /// <summary>
    /// The file or folder a non-administrator could change, which makes <paramref name="exe"/>
    /// unsafe to start; null when it is safe. Settable for tests.
    /// </summary>
    public static Func<string, string?> FindProblem { get; set; } = DefaultFindProblem;

    /// <summary>The warning for a program that is not started because of <paramref name="problem"/>.</summary>
    public static string RefusedMessage(string exe, string problem)
        => string.Format(ResUI.SvoRayCoreFolderUnprotected, Path.GetFileName(exe), problem);

    /// <summary>
    /// Starts a helper program of the bin folder (EnableLoopback) unless the guard refuses it,
    /// in which case the window's notice and the log say why.
    /// </summary>
    public static void StartProgram(string exe)
    {
        if (FindProblem(exe) is { } problem)
        {
            var msg = RefusedMessage(exe, problem);
            Logging.SaveLog(msg);
            NoticeManager.Instance.SendMessageAndEnqueue(msg);
            return;
        }
        ProcUtils.ProcessStart(exe);
    }

    private static string? DefaultFindProblem(string exe)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }
        return FindWritable(exe, Utils.GetBaseDirectory());
    }

    /// <summary>
    /// Checks <paramref name="exe"/> and every folder from its own up to <paramref name="root"/>
    /// (the program folder): none may be a link, owned by or writable for anyone but SYSTEM,
    /// Administrators or TrustedInstaller. The folder holding <paramref name="root"/> must not let
    /// anyone else delete or rename it. Returns the first path that fails, or null.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static string? FindWritable(string exe, string root)
    {
        string file;
        string top;
        try
        {
            file = Path.GetFullPath(exe);
            top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return exe;
        }

        if (!file.StartsWith(top + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return file;
        }

        try
        {
            var info = new FileInfo(file);
            if (!info.Exists || IsLink(info) || !IsLocked(info.GetAccessControl(), WriteMask))
            {
                return file;
            }

            for (var dir = info.Directory; dir is not null; dir = dir.Parent)
            {
                if (IsLink(dir) || !IsLocked(dir.GetAccessControl(), WriteMask))
                {
                    return dir.FullName;
                }
                if (string.Equals(Path.TrimEndingDirectorySeparator(dir.FullName), top, StringComparison.OrdinalIgnoreCase))
                {
                    if (dir.Parent is { } parent && !IsLocked(parent.GetAccessControl(), ParentMask))
                    {
                        return parent.FullName;
                    }
                    return null;
                }
            }
            return file;
        }
        catch (SystemException ex)
        {
            Logging.SaveLog($"SvoRayCoreGuard: could not read the permissions of {file}: {ex.GetType().Name}");
            return file;
        }
    }

    private static bool IsLink(FileSystemInfo info) => info.Attributes.HasFlag(FileAttributes.ReparsePoint);

    /// <summary>Owned by a trusted account, and no allow entry gives anyone else a right of <paramref name="mask"/>.</summary>
    [SupportedOSPlatform("windows")]
    private static bool IsLocked(FileSystemSecurity security, int mask)
    {
        if (security.GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier owner || !TrustedSids.Contains(owner.Value))
        {
            return false;
        }

        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType != AccessControlType.Allow
                || rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly)
                || ((int)rule.FileSystemRights & mask) == 0)
            {
                continue;
            }
            if (rule.IdentityReference is not SecurityIdentifier sid || !TrustedSids.Contains(sid.Value))
            {
                return false;
            }
        }
        return true;
    }
}
