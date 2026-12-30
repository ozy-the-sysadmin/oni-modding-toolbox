using System.Text;
using System.Text.RegularExpressions;

namespace OniProbe.Harness;

// The files written for the game: mods.json, kplayerprefs.yaml, the probe's settings, the save to load.
public sealed partial class Session
{
    private void WriteBackgroundModsJson(StartOptions o)
    {
        // Exactly our Dev mods; the probe first, so it loads before the mod under test and sees its install lines.
        List<ModsJson.DevMod> mods = [new(ModConfig.ProbeId, ProbeTitle, true), new(Config.ModId, Config.Title, !o.WithoutMod)];
        mods.AddRange(ExtraMods().Select(x => new ModsJson.DevMod(x.Name, x.Name, true)));
        mods.AddRange(ContentModNames(o).Select(n => new ModsJson.DevMod(n, n, true)));
        Mods.WriteExactly(mods);
    }

    /// <summary>kplayerprefs.yaml of the run home: no intro video, no patch notes, sound off, window size, game mode.</summary>
    private void WritePlayerPrefs(StartOptions o)
    {
        string shortVideo = @"intro\Spaced_Out_Intro", notes = "9";
        string own = Path.Combine(platform.OwnerUserDir, "kplayerprefs.yaml");
        if (File.Exists(own))
        {
            string text = File.ReadAllText(own);   // read only
            Match m = Regex.Match(text, @"(?m)^\s*PlayShortOnLaunch:\s*(.+?)\s*$");
            if (m.Success)
            {
                shortVideo = m.Groups[1].Value;
            }
            m = Regex.Match(text, @"(?m)^\s*PatchNotesVersion:\s*(\d+)\s*$");
            if (m.Success)
            {
                notes = m.Groups[1].Value;
            }
        }
        // A windowed size larger than the work area makes Moono maximise the window when the game applies its
        // resolution at boot, which restores and activates it: a focus grab while loading. Such sizes run as a
        // fullscreen window instead (moved without activation); sizes that fit stay windowed.
        (int Width, int Height)? wa = platform.WorkArea();
        int fullScreen = wa is { } w && (o.Width >= w.Width || o.Height >= w.Height - 40) ? 1 : 0;
        File.WriteAllText(Path.Combine(UserDir, "kplayerprefs.yaml"),
            $"strings:\n  PlayShortOnLaunch: {shortVideo}\nints:\n  EXPANSION1_ID.ENABLED: {(o.BaseGame ? 0 : 1)}\n  PatchNotesVersion: {notes}\n" +
            $"  ResolutionWidth: {o.Width}\n  ResolutionHeight: {o.Height}\n  FullScreen: {fullScreen}\n  LoadScreenCloudTutorialTimes: 5\n  MuteOnFocusLost: 1\n" +
            "floats:\n  Volume_Master: 0\n  Volume_SFX: 0\n  Volume_Music: 0\n  Volume_Ambience: 0\n  Volume_UI: 0\n");
    }

    /// <summary>
    /// The probe's settings ("key=value" lines). The probe never names the mod itself: log tag, feature registry and
    /// test-save folder come from here. Written only when changed.
    /// </summary>
    private void WriteProbeSettings(string file, string? stateDir, StartOptions o)
    {
        StringBuilder t = new();
        if (stateDir != null)
        {
            t.Append("state=").Append(platform.GamePath(stateDir)).Append('\n');
        }
        t.Append($"port={Port}\nlogTag={Config.LogTag}\nfeatureRegistry={Config.FeatureRegistry}\ntestSaves={Config.TestSaves}\n");
        // Background: the probe's focus guard hands the desktop focus back whenever the game takes it. Not under Proton,
        // where the game believes to be on Windows but has a display of its own.
        t.Append($"focusGuard={(o.KeepOnTop || !OperatingSystem.IsWindows() ? 0 : 1)}\nminimise={(o.NoMinimize ? 0 : 1)}\n");
        string text = t.ToString();
        if (!File.Exists(file) || File.ReadAllText(file) != text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }
    }

    /// <summary>The save loaded when none is given: the first configured default present, else the newest save; null when none.</summary>
    private string? DefaultSave(string dir)
    {
        foreach (string n in Config.DefaultSaves.Where(n => File.Exists(Path.Combine(dir, n))))
        {
            return n;
        }
        return Directory.Exists(dir) ? new DirectoryInfo(dir).GetFiles("*.sav").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()?.Name : null;
    }

    /// <summary>Copies the test saves (read from the real profile, never written); <paramref name="mirror"/> drops other files.</summary>
    private static void CopyTree(string from, string to, bool mirror)
    {
        Directory.CreateDirectory(to);
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        foreach (string f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(from, f);
            string dest = Path.Combine(to, rel);
            seen.Add(rel);
            FileInfo src = new(f), dst = new(dest);
            if (!dst.Exists || dst.Length != src.Length || dst.LastWriteTimeUtc != src.LastWriteTimeUtc)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                src.CopyTo(dest, true);
            }
        }
        if (mirror)
        {
            foreach (string f in Directory.EnumerateFiles(to, "*", SearchOption.AllDirectories).Where(f => !seen.Contains(Path.GetRelativePath(to, f))))
            {
                File.Delete(f);
            }
        }
    }

    private void WriteAutoload(string? save)
    {
        string f = Path.Combine(ProbeDir, "autoload.txt");
        if (save is null)
        {
            File.Delete(f);
        }
        else
        {
            Directory.CreateDirectory(ProbeDir);
            File.WriteAllText(f, platform.GamePath(save).Replace('\\', '/'));
        }
    }
}
