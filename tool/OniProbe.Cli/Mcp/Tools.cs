using System.Globalization;
using System.Text.RegularExpressions;
using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace OniProbe.Cli.Mcp;

/// <summary>
/// The tools an MCP client (Claude Code, or any other) sees. Every call runs the game in background mode only (an isolated run home inside the mod
/// repository): nothing here can touch the player's real profile. Instances are named ("a", "b", ...) so several
/// can run at once; the harness refuses a start when free memory or the instance cap does not allow it.
/// </summary>
[McpServerToolType]
internal static class Tools
{
    internal static readonly TimeSpan Quick = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan Launch = TimeSpan.FromMinutes(9);
    private static readonly TimeSpan TestRun = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan AcceptRun = TimeSpan.FromMinutes(180);

    internal static CallToolResult Text(SelfRunner.Result result)
    {
        return new CallToolResult
        {
            IsError = !result.Ok,
            Content = [new TextContentBlock { Text = result.Output.Length > 0 ? result.Output : "(no output)" }],
        };
    }

    internal static List<string> Instance(string command, string? instance)
    {
        return [command, "--instance", string.IsNullOrWhiteSpace(instance) ? "a" : instance];
    }

    [McpServerTool(Name = "instances"), Description("Lists the game instances the test harness runs on this machine (any mod repository): instance, repository, port, process, memory. Also shows free and total memory.")]
    public static async Task<CallToolResult> Instances(
        [Description("Mod repository (default: the current project).")] string? repo = null,
        CancellationToken cancel = default)
    {
        return Text(await SelfRunner.RunAsync(SelfRunner.Repo(repo), ["list"], Quick, cancel).ConfigureAwait(false));
    }

    [McpServerTool(Name = "start"), Description("Builds the mod and the probe into the instance's own run home, launches the game in the background (under Moono on Windows) and loads a test save (or the main menu). Takes 30 s to a few minutes. Refused when a game the harness did not start runs (unless allowOthers), when this instance already runs, or when free memory or the instance cap does not allow another game (each takes 7.5-9 GB).")]
    public static async Task<CallToolResult> Start(
        [Description("Instance name, e.g. a, b (default a). Use another name to run a second game beside the first.")] string? instance = null,
        [Description("Test save to load, a file name in the mod's test save folder (default: the configured default save).")] string? save = null,
        [Description("Open the main menu instead of loading a save (world generation, Mods screen).")] bool mainMenu = false,
        [Description("Skip the build and use what is already deployed in the run home.")] bool noBuild = false,
        [Description("Window size, e.g. 1280x800 (the Steam Deck); default the harness's own.")] string? size = null,
        [Description("Launch with the mod disabled (\"loads without the mod\" checks).")] bool withoutMod = false,
        [Description("Start even though a game the harness did not start is running (the player's own, or another tool's). Only when the user said so: their game keeps running beside this one and both need memory.")] bool allowOthers = false,
        [Description("Mod repository (default: the current project).")] string? repo = null,
        CancellationToken cancel = default)
    {
        List<string> args = Instance("start", instance);
        if (!string.IsNullOrWhiteSpace(save))
        {
            args.AddRange(["--save", save]);
        }
        if (mainMenu)
        {
            args.Add("--main-menu");
        }
        if (noBuild)
        {
            args.Add("--no-build");
        }
        if (withoutMod)
        {
            args.Add("--without-mod");
        }
        if (allowOthers)
        {
            args.Add("--allow-others");
        }
        if (!string.IsNullOrWhiteSpace(size))
        {
            string[] wh = size.ToLowerInvariant().Split('x');
            if (wh.Length != 2 || !int.TryParse(wh[0], out int w) || !int.TryParse(wh[1], out int h))
            {
                return Error("size must look like 1280x800");
            }
            args.AddRange(["--size", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{w}x{h}"), "--no-minimize"]);
        }
        return Text(await SelfRunner.RunAsync(SelfRunner.Repo(repo), args, Launch, cancel).ConfigureAwait(false));
    }

    [McpServerTool(Name = "stop"), Description("Quits an instance's game cleanly and reports leftovers and the player's-profile check. Always stop what you started.")]
    public static async Task<CallToolResult> Stop(
        [Description("Instance name (default a).")] string? instance = null,
        [Description("Mod repository (default: the current project).")] string? repo = null,
        CancellationToken cancel = default)
    {
        return Text(await SelfRunner.RunAsync(SelfRunner.Repo(repo), Instance("stop", instance), Launch, cancel).ConfigureAwait(false));
    }

    [McpServerTool(Name = "send"), Description("Sends one command to an instance's probe over HTTP and returns the reply, e.g. status, help, camera?cell=123, select?x=&y=, get?p=SpeedControlScreen.Instance.IsPaused, ui/click?path=. 'help' lists them all.")]
    public static async Task<CallToolResult> Send(
        [Description("The probe command with its query string.")] string command,
        [Description("Instance name (default a).")] string? instance = null,
        [Description("Mod repository (default: the current project).")] string? repo = null,
        CancellationToken cancel = default)
    {
        List<string> args = Instance("send", instance);
        args.Insert(1, command);
        return Text(await SelfRunner.RunAsync(SelfRunner.Repo(repo), args, Quick, cancel).ConfigureAwait(false));
    }

    [McpServerTool(Name = "test"), Description("Compiles a C# test file of the mod (tools/tests/*.cs) and runs it inside an instance's game. Returns the test's report; a passing test ends with 'RESULT PASS n/n'.")]
    public static async Task<CallToolResult> Test(
        [Description("Test file, relative to the mod repository, e.g. tools/tests/MyFeatureTest.cs.")] string file,
        [Description("Argument passed to the test's Run method (its steps), optional.")] string? arg = null,
        [Description("Entry point Namespace.Type.Method when it is not the file's Run (optional).")] string? method = null,
        [Description("Instance name (default a).")] string? instance = null,
        [Description("Mod repository (default: the current project).")] string? repo = null,
        CancellationToken cancel = default)
    {
        string repoPath = SelfRunner.Repo(repo);
        List<string> args = Instance("test", instance);
        args.Insert(1, Path.GetFullPath(Path.Combine(repoPath, file)));
        if (!string.IsNullOrWhiteSpace(method) || !string.IsNullOrWhiteSpace(arg))
        {
            string entry = !string.IsNullOrWhiteSpace(method) ? method : "OniTests." + Path.GetFileNameWithoutExtension(file) + ".Run";
            args.Insert(2, entry);
            if (!string.IsNullOrWhiteSpace(arg))
            {
                args.Insert(3, arg);
            }
        }
        SelfRunner.Result result = await SelfRunner.RunAsync(repoPath, args, TestRun, cancel).ConfigureAwait(false);
        bool passed = result.Ok && result.Output.Contains("RESULT PASS", StringComparison.Ordinal);
        return new CallToolResult { IsError = !passed, Content = [new TextContentBlock { Text = result.Output }] };
    }

    [McpServerTool(Name = "accept"), Description("Acceptance run (harness ACCEPTANCE.md): the mod's Gherkin specs (its oniprobe.json acceptance folder) run in the game, each scenario in its launch, a failure run again once, a scenario tagged @option: run again with the option off (it must fail then); random order within a launch (the report gives the seed); a full run adds the toolbox's generic health specs; parallel shares it out over several games; the end lists what is now failing or passing since the last run. Starts the instance when it is not running and stops it after. Long: minutes to an hour. Returns the report (junit.xml beside it); for after a game update or by hand, never per change.")]
    public static async Task<CallToolResult> Accept(
        [Description("Feature files or folders, relative to the mod repository, comma-separated (default: every .feature of the acceptance folder).")] string? features = null,
        [Description("Only the specs of these mod options, by id (their @option: tags), comma-separated, e.g. \"AutoEject,UnburyItems\". The run says which options have no spec.")] string? options = null,
        [Description("Repeat a run's random order: the seed its report gives; 0: the files' order.")] int? seed = null,
        [Description("Only the toolbox's generic health specs (every option on, off and on again, saved and loaded, without the mod).")] bool health = false,
        [Description("Share the specs out over this many instances at once (named after instance: a, a2...), each started when memory allows.")] int parallel = 1,
        [Description("Launch even though a game the harness did not start is running (the player's own). Only when the user said so; the memory guard still applies.")] bool allowOthers = false,
        [Description("Instance name (default a).")] string? instance = null,
        [Description("Mod repository (default: the current project).")] string? repo = null,
        CancellationToken cancel = default)
    {
        string repoPath = SelfRunner.Repo(repo);
        List<string> args = Instance("accept", instance);
        if (seed is int sd)
        {
            args.Add("--seed");
            args.Add(sd.ToString(CultureInfo.InvariantCulture));
        }
        if (health)
        {
            args.Add("--health");
        }
        if (allowOthers)
        {
            args.Add("--allow-others");
        }
        if (parallel > 1)
        {
            args.Add("--parallel");
            args.Add(parallel.ToString(CultureInfo.InvariantCulture));
        }
        if (!string.IsNullOrWhiteSpace(features))
        {
            args.InsertRange(1, features.Split(',').Select(f => Path.GetFullPath(Path.Combine(repoPath, f.Trim()))));
        }
        foreach (string o in (options ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            args.Add("--option");
            args.Add(o);
        }
        SelfRunner.Result result = await SelfRunner.RunAsync(repoPath, args, AcceptRun, cancel).ConfigureAwait(false);
        // The report says it all; the launch logs before it are left out.
        Match m = Regex.Match(result.Output, @"(?m)^report: (.+?)\s*$");
        string text = m.Success && File.Exists(m.Groups[1].Value)
            ? File.ReadAllText(m.Groups[1].Value) + "\n" + m.Value + "\n" + Regex.Match(result.Output, @"(?m)^RESULT .*$").Value
            : result.Output;
        return new CallToolResult { IsError = !result.Ok, Content = [new TextContentBlock { Text = text }] };
    }

    [McpServerTool(Name = "log"), Description("New mod, probe, error, exception and assert lines from an instance's game log since the last call.")]
    public static async Task<CallToolResult> Log(
        [Description("Instance name (default a).")] string? instance = null,
        [Description("Mod repository (default: the current project).")] string? repo = null,
        CancellationToken cancel = default)
    {
        return Text(await SelfRunner.RunAsync(SelfRunner.Repo(repo), Instance("log", instance), Quick, cancel).ConfigureAwait(false));
    }

    [McpServerTool(Name = "screenshot"), Description("Takes a screenshot of an instance's game (all UI included) and returns it as an image. Optional crop in screen pixels.")]
    public static async Task<CallToolResult> Screenshot(
        [Description("Instance name (default a).")] string? instance = null,
        [Description("Width the image is scaled down to (default 1280; 0 = full size).")] int maxWidth = 1280,
        [Description("Crop rectangle x,y,w,h in screen pixels (optional).")] string? crop = null,
        [Description("Mod repository (default: the current project).")] string? repo = null,
        CancellationToken cancel = default)
    {
        return await Shot(SelfRunner.Repo(repo), instance, maxWidth, crop, cancel).ConfigureAwait(false);
    }

    /// <summary>Screenshot of an instance as an image block plus the probe's reply (the mapping back to screen pixels).</summary>
    internal static async Task<CallToolResult> Shot(string repoPath, string? instance, int maxWidth, string? crop, CancellationToken cancel)
    {
        string path = Path.Combine(Path.GetTempPath(), "oniprobe-shot-" + Guid.NewGuid().ToString("N") + ".png");
        string command = "screenshot?path=" + path + "&maxw=" + maxWidth.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!string.IsNullOrWhiteSpace(crop))
        {
            string[] r = crop.Split(',');
            if (r.Length != 4)
            {
                return Error("crop must be x,y,w,h");
            }
            command += "&x=" + r[0].Trim() + "&y=" + r[1].Trim() + "&w=" + r[2].Trim() + "&h=" + r[3].Trim();
        }
        List<string> args = Instance("send", instance);
        args.Insert(1, command);
        SelfRunner.Result result = await SelfRunner.RunAsync(repoPath, args, Quick, cancel).ConfigureAwait(false);
        try
        {
            if (!result.Ok || !File.Exists(path))
            {
                return Text(result with { ExitCode = result.Ok ? 1 : result.ExitCode });
            }
            byte[] png = await File.ReadAllBytesAsync(path, cancel).ConfigureAwait(false);
            return new CallToolResult
            {
                Content = [ImageContentBlock.FromBytes(png, "image/png"), new TextContentBlock { Text = result.Output }],
            };
        }
        finally
        {
            File.Delete(path);
        }
    }

    internal static CallToolResult Error(string text)
    {
        return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = text }] };
    }
}
