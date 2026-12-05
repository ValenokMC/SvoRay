namespace ServiceLib.Common;

/// <summary>
/// Deleting under the data folder (%LOCALAPPDATA%\SvoRay), which other programs of the user can
/// change while SvoRay runs as administrator. A junction or symbolic link found there may lead
/// anywhere, so it is never entered: only the link itself is removed.
/// </summary>
public static class SvoRayFileSystem
{
    /// <summary>
    /// Whether <paramref name="path"/> is a junction, a symbolic link or another reparse point.
    /// The attributes are those of the entry itself, not of what it points to. A path that is not
    /// on a local drive (a share or a device path) is not looked at and counts as one too: nothing
    /// is cleaned through it either.
    /// </summary>
    public static bool IsReparsePoint(string path)
    {
        if (!SvoRayPaths.IsLocalPath(path))
        {
            return true;
        }
        return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    }

    /// <summary>
    /// Deletes the folder <paramref name="path"/> and everything in it without leaving it. A
    /// junction or symbolic link inside (a folder or a file) is deleted as a link and its target
    /// is left alone; when <paramref name="path"/> is itself a link, only the link goes. Nothing
    /// happens when the folder does not exist or is not on a local drive.
    /// </summary>
    public static void DeleteDirectory(string path)
    {
        if (!SvoRayPaths.IsLocalPath(path))
        {
            return;
        }
        var info = new DirectoryInfo(path);
        if (!info.Exists)
        {
            return;
        }
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            // Not recursive: removes the link, never what is behind it.
            Directory.Delete(path, recursive: false);
            return;
        }
        DeleteContents(info);
        info.Delete(recursive: false);
    }

    private static void DeleteContents(DirectoryInfo folder)
    {
        // The attributes come from the folder listing: those of each entry itself.
        foreach (var entry in folder.EnumerateFileSystemInfos())
        {
            if (entry is DirectoryInfo sub)
            {
                if (!sub.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    DeleteContents(sub);
                }
                sub.Delete(recursive: false);
            }
            else
            {
                // A file that is a symbolic link: the link is deleted, not its target.
                entry.Delete();
            }
        }
    }
}
