namespace OniArt;

/// <summary>"latest": the newest image in the user's Downloads folder (what the owner just saved from the image model).</summary>
static class Downloads
{
    static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".webp"];

    public static string Latest()
    {
        string folder = Folder();
        FileInfo? newest = Directory.Exists(folder)
            ? new DirectoryInfo(folder).EnumerateFiles()
                .Where(f => ImageExtensions.Contains(f.Extension, StringComparer.OrdinalIgnoreCase))
                .MaxBy(f => f.LastWriteTimeUtc)
            : null;
        return newest?.FullName ?? throw new ArtException($"no image in {folder}");
    }

    /// <summary>
    /// Windows: %USERPROFILE%\Downloads. Elsewhere: XDG_DOWNLOAD_DIR from user-dirs.dirs (the XDG config folder,
    /// ~/.config by default), else ~/Downloads.
    /// </summary>
    static string Folder()
    {
        if (OperatingSystem.IsWindows())
        {
            string profile = Environment.GetEnvironmentVariable("USERPROFILE") is { Length: > 0 } p ? p : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(profile, "Downloads");
        }
        string home = Environment.GetEnvironmentVariable("HOME") is { Length: > 0 } h ? h : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c ? c : Path.Combine(home, ".config");
        string dirs = Path.Combine(config, "user-dirs.dirs");
        if (File.Exists(dirs))
            foreach (string line in File.ReadLines(dirs))
            {
                string t = line.Trim();
                if (!t.StartsWith("XDG_DOWNLOAD_DIR=", StringComparison.Ordinal)) continue;
                string value = t["XDG_DOWNLOAD_DIR=".Length..].Trim('"').Replace("${HOME}", home, StringComparison.Ordinal).Replace("$HOME", home, StringComparison.Ordinal);
                if (value.Length > 0) return value;
            }
        return Path.Combine(home, "Downloads");
    }
}
