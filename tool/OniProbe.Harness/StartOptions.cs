namespace OniProbe.Harness;

/// <summary>How to start a game (start command; harness/README.md, "Background mode").</summary>
public sealed record StartOptions
{
    /// <summary>A save of the test-save folder to load (file name, or a path inside that folder); default: the configured default save.</summary>
    public string? Save { get; init; }
    public bool NoBuild { get; init; }
    public bool KeepDialogs { get; init; }
    /// <summary>Stop at the main menu instead of loading a save.</summary>
    public bool MainMenu { get; init; }
    /// <summary>The probe only: the mod under test installed but disabled.</summary>
    public bool WithoutMod { get; init; }
    /// <summary>Other mods to build, deploy and enable beside the mod under test (their .csproj; its file name is the staticID).</summary>
    public IReadOnlyList<string> ExtraMods { get; init; } = [];
    /// <summary>Mods without code to install as Dev mods and enable (their folders; the folder name is the staticID). A folder
    /// may hold make.cs, a file-based C# program run to write files into the installed copy (harness/README.md).</summary>
    public IReadOnlyList<string> ContentMods { get; init; } = [];
    public int TimeoutSeconds { get; init; }
    /// <summary>Start even while a game that is not a harness instance runs.</summary>
    public bool AllowOthers { get; init; }
    public double? MinFreeGB { get; init; }
    public int? MaxInstances { get; init; }
    public int? Port { get; init; }
    public string? MoonoExe { get; init; }
    public int Width { get; init; } = 2560;
    public int Height { get; init; } = 1440;
    public int MaxFps { get; init; } = 60;
    /// <summary>Copy the test saves again, dropping saves a test wrote in the run home.</summary>
    public bool FreshSaves { get; init; }
    /// <summary>The base game instead of Spaced Out.</summary>
    public bool BaseGame { get; init; }
    public bool KeepOnTop { get; init; }
    /// <summary>Behind every window but not minimised (a window size change needs it).</summary>
    public bool NoMinimize { get; init; }
    public bool LockInput { get; init; }
    public string GameTweak { get; init; } = "none";
    public bool VSyncOff { get; init; }
    public string WindowMode { get; init; } = "borderless";
    public IReadOnlyList<string> MoonoArgs { get; init; } = [];
    /// <summary>Sign the test game into Steam instead of the offline stand-in.</summary>
    public bool RealSteam { get; init; }
    public bool Headless { get; init; }
    public string Priority { get; init; } = "BelowNormal";
}
