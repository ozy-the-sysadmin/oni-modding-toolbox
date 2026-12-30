namespace OniProbe.Harness.Platform;

/// <summary>
/// A copy of the game's install folder made of symbolic links, with one library replaced: a Linux test game runs from
/// it so it loads the offline Steam stand-in without the real install being touched. The executable is a real copy,
/// as Unity finds its data folder from the executable's resolved path; the folders on the way to the replaced library
/// are real folders; everything else links to the install.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("linux")]
internal static class GameMirror
{
    /// <summary>Builds the mirror of <paramref name="gameDir"/> in <paramref name="mirrorDir"/> afresh, with
    /// <paramref name="library"/> in place of the file named <paramref name="steamLibrary"/>, and returns it.</summary>
    public static string Make(string gameDir, string mirrorDir, string executable, string steamLibrary, string library)
    {
        string target = Directory.EnumerateFiles(gameDir, steamLibrary, SearchOption.AllDirectories).FirstOrDefault()
            ?? throw new HarnessException($"Steam stand-in: no {steamLibrary} in {gameDir}");
        if (Directory.Exists(mirrorDir))
        {
            RemoveWithoutFollowingLinks(mirrorDir);
        }
        Mirror(gameDir, mirrorDir, Path.GetRelativePath(gameDir, target), library, executable);
        return mirrorDir;
    }

    private static void Mirror(string from, string to, string replaced, string library, string? executable)
    {
        Directory.CreateDirectory(to);
        string first = replaced.Split(Path.DirectorySeparatorChar)[0];
        foreach (string entry in Directory.EnumerateFileSystemEntries(from))
        {
            string name = Path.GetFileName(entry);
            string dest = Path.Combine(to, name);
            if (name == first && name == replaced)
            {
                File.Copy(library, dest);
            }
            else if (name == first)
            {
                Mirror(entry, dest, replaced[(first.Length + 1)..], library, null);
            }
            else if (name == executable)
            {
                File.Copy(entry, dest);
                File.SetUnixFileMode(dest, File.GetUnixFileMode(entry));
            }
            else if (Directory.Exists(entry))
            {
                Directory.CreateSymbolicLink(dest, entry);
            }
            else
            {
                File.CreateSymbolicLink(dest, entry);
            }
        }
    }

    // A link is removed, never what it points to: the links lead into the game's install.
    private static void RemoveWithoutFollowingLinks(string dir)
    {
        foreach (FileSystemInfo entry in new DirectoryInfo(dir).EnumerateFileSystemInfos())
        {
            if (entry.LinkTarget != null || entry is FileInfo)
            {
                entry.Delete();
            }
            else
            {
                RemoveWithoutFollowingLinks(entry.FullName);
            }
        }
        Directory.Delete(dir);
    }
}
