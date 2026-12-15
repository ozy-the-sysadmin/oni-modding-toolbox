using System.Security.Cryptography;
using OniProbe.Harness.Platform;

namespace OniProbe.Harness;

/// <summary>
/// The real profile as far as a session could touch it, as lines (path, size, time or hash), compared before and
/// after a background session: a difference means a test game wrote where it must not (or the player played meanwhile).
/// </summary>
public static class OwnerProfile
{
    public static List<string> Snapshot(IPlatform platform, string modId)
    {
        string doc = platform.OwnerUserDir;
        List<string> r = [];
        foreach (string f in new[] { Path.Combine(doc, "mods", "mods.json"), Path.Combine(doc, "kplayerprefs.yaml"), Path.Combine(doc, "mods", "config", modId, "config.json") })
        {
            r.Add($"FILE {f} {Hash(f)}");
        }
        r.AddRange(Listing("CFG", Path.Combine(doc, "mods", "config")));
        r.AddRange(Listing("SAVE", Path.Combine(doc, "save_files")));
        r.AddRange(Listing("CLOUD", Path.Combine(doc, "cloud_save_files")));
        r.AddRange(Listing("RC", Path.Combine(doc, "RetiredColonies")));
        r.AddRange(Listing("DEV", Path.Combine(doc, "mods", "Dev")));
        foreach ((string tag, string dir) in platform.OwnerWatchedDirs)
        {
            r.AddRange(Listing(tag, dir));
        }
        return r;
    }

    /// <summary>Lines only before ("&lt;= ...") and only after ("=&gt; ...").</summary>
    public static List<string> Diff(IReadOnlyList<string> before, IReadOnlyList<string> after)
    {
        HashSet<string> b = [.. before], a = [.. after];
        return [.. before.Where(l => !a.Contains(l)).Select(l => "<= " + l), .. after.Where(l => !b.Contains(l)).Select(l => "=> " + l)];
    }

    private static string Hash(string file)
    {
        if (!File.Exists(file))
        {
            return "ABSENT";
        }
        try
        {
            using FileStream f = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Convert.ToHexString(SHA256.HashData(f));
        }
        catch (IOException)
        {
            return "LOCKED";
        }
    }

    private static IEnumerable<string> Listing(string tag, string dir)
    {
        if (!Directory.Exists(dir))
        {
            return [$"{tag} ({dir} absent)"];
        }
        return new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 })
            .OrderBy(f => f.FullName, StringComparer.Ordinal)
            .Select(f => $"{tag} {f.FullName[dir.Length..]}|{f.Length}|{f.LastWriteTimeUtc.Ticks}");
    }
}
