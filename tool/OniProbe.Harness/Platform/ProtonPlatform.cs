using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;

namespace OniProbe.Harness.Platform;

/// <summary>
/// The game's Windows version on Linux, under Proton: started like the native one (virtual display, a copy of the
/// install made of links with the Steam stand-in in it), but by Proton's own script, without Steam and without Steam's
/// container runtime. Every run home holds a Proton prefix of its own (pfx), and in it the Windows folders the game
/// writes to. Chosen when the game's folder holds OxygenNotIncluded.exe and no Linux executable;
/// ONIPROBE_PLATFORM=proton or linux overrides that.
/// </summary>
[SupportedOSPlatform("linux")]
internal sealed class ProtonPlatform : LinuxPlatform
{
    private const string GameExe = "OxygenNotIncluded.exe";
    private const string AppId = "457140";
    private const string WindowsUser = "pfx/drive_c/users/steamuser";

    public static bool IsChosen()
    {
        switch (Environment.GetEnvironmentVariable("ONIPROBE_PLATFORM"))
        {
            case null or "":
                break;
            case "proton":
                return true;
            case "linux":
                return false;
            case string other:
                throw new HarnessException($"ONIPROBE_PLATFORM: '{other}' is neither proton nor linux", ExitCode.Usage);
        }
        try
        {
            string dir = new LinuxPlatform().FindGameDir();
            return File.Exists(Path.Combine(dir, GameExe)) && !File.Exists(Path.Combine(dir, "OxygenNotIncluded"));
        }
        catch (HarnessException)
        {
            return false;   // no game found: said when one is needed
        }
    }

    /// <summary>The player's prefix: Steam's, in the library that holds the game, else in Steam's own folder.</summary>
    private string OwnerPrefix
    {
        get
        {
            string beside = Path.GetFullPath(Path.Combine(FindGameDir(), "..", "..", "compatdata", AppId));
            return Directory.Exists(beside) ? beside : Path.Combine(SteamRoots[0], "steamapps", "compatdata", AppId);
        }
    }

    public override string OwnerUserDir => UserDirIn(OwnerPrefix);

    public override string OwnerLogFile => LogFileIn(OwnerPrefix);

    public override string UserDirIn(string runHome) => Path.Combine(runHome, WindowsUser, "Documents", "Klei", "OxygenNotIncluded");

    public override string LogFileIn(string runHome) => Path.Combine(runHome, WindowsUser, "AppData", "LocalLow", "Klei", "Oxygen Not Included", "Player.log");

    // Wine's drive Z: is the root folder. Without the drive, a path would mean the game's current one, which need not be Z:.
    public override string GamePath(string path) => path.StartsWith('/') ? "Z:" + path : path;

    public override void LaunchBackground(LaunchSpec spec, TextWriter output)
    {
        if (!File.Exists(Path.Combine(spec.GameDir, GameExe)))
        {
            throw new HarnessException($"the game's Windows executable was not found: {Path.Combine(spec.GameDir, GameExe)}", ExitCode.Usage);
        }
        if (spec.RealSteam)
        {
            throw new HarnessException("--real-steam does not work under Proton: test games run without Steam", ExitCode.Usage);
        }
        string proton = FindProton();
        if (Which("python3") is null)
        {
            throw new HarnessException("Proton needs python3 (install the python3 package)", ExitCode.Usage);
        }
        string standIn = SteamStandIn.Build(spec.GameDir, output, windowsGame: true);
        string gameDir = GameMirror.Make(spec.GameDir, Path.Combine(spec.RunHome, "game"), GameExe, "steam_api64.dll", standIn);
        output.WriteLine($"Steam: offline stand-in ({standIn})");
        output.WriteLine($"Proton: {proton}");
        string noSteam = Path.Combine(spec.RunHome, "no-steam");
        Directory.CreateDirectory(noSteam);
        // Under Direct3D 11 (DXVK) on a virtual display, Unity's Time.unscaledTime jumps to 6.5e10 s in the first frames and
        // stops there: nothing the game's UIScheduler plans happens, such as a new colony's welcome. Not so with Vulkan.
        // Another renderer: --moono-arg=-force-d3d11.
        if (!spec.ExtraArgs.Any(a => a.StartsWith("-force-", StringComparison.Ordinal)))
        {
            spec = spec with { ExtraArgs = ["-force-vulkan", .. spec.ExtraArgs] };
        }
        StartGame(spec, gameDir, ["python3", Path.Combine(proton, "proton"), "waitforexitandrun", Path.Combine(gameDir, GameExe)], new()
        {
            ["STEAM_COMPAT_DATA_PATH"] = spec.RunHome,
            // Proton asks for Steam's folder but runs without what it looks for there.
            ["STEAM_COMPAT_CLIENT_INSTALL_PATH"] = noSteam,
            // As the umu launcher does for games outside Steam: community builds of Proton then start the game itself, not
            // through their steam.exe.
            ["UMU_ID"] = "umu-" + AppId,
            // Nothing a test needs: downloads of upscaler libraries into the prefix, the gamepad helper.
            ["PROTONFIXES_DISABLE_UPSCALERS"] = "1",
            ["PROTON_USE_XALIA"] = "0",
        }, output);
    }

    /// <summary>Wine's server and services outlive the game for a while: ended with the prefix's own wineserver.</summary>
    public override void EndRun(string runHome)
    {
        string prefix = Path.Combine(runHome, "pfx");
        if (!Directory.Exists(prefix))
        {
            return;
        }
        foreach (string option in new[] { "-k", "-w" })
        {
            ProcessStartInfo psi = new(WineServer(FindProton()), option) { UseShellExecute = false };
            psi.Environment["WINEPREFIX"] = prefix;
            using Process? p = Process.Start(psi);
            p?.WaitForExit(15_000);
        }
    }

    private static string WineServer(string proton) => Path.Combine(proton, "files", "bin", "wineserver");

    private static bool IsProton(string dir) => File.Exists(Path.Combine(dir, "proton")) && File.Exists(WineServer(dir));

    /// <summary>ONIPROBE_PROTON (the folder of a Proton build), else the newest among Steam's compatibility tools.</summary>
    private static string FindProton()
    {
        string? fromEnv = Environment.GetEnvironmentVariable("ONIPROBE_PROTON");
        if (!string.IsNullOrEmpty(fromEnv))
        {
            return IsProton(fromEnv) ? fromEnv
                : throw new HarnessException($"ONIPROBE_PROTON: {fromEnv} is not the folder of a Proton build (no proton script with files/bin/wineserver)", ExitCode.Usage);
        }
        return SteamRoots.Append("/usr/share/steam").Select(r => Path.Combine(r, "compatibilitytools.d"))
            .Where(Directory.Exists).SelectMany(Directory.EnumerateDirectories).Where(IsProton).MaxBy(BuildTime)
            ?? throw new HarnessException($"no Proton build found: unpack one (GE-Proton, Proton CachyOS) into {Path.Combine(SteamRoots[0], "compatibilitytools.d")}, or set ONIPROBE_PROTON to its folder", ExitCode.Usage);
    }

    // Proton's version file: "<unix time> <name>".
    private static long BuildTime(string proton)
    {
        string file = Path.Combine(proton, "version");
        return File.Exists(file) && long.TryParse(File.ReadAllText(file).Split(' ')[0], NumberStyles.None, CultureInfo.InvariantCulture, out long t) ? t : 0;
    }
}
