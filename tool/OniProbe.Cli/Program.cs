using System.CommandLine;
using System.Reflection;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OniProbe.Harness;
using OniProbe.Harness.Platform;

Console.OutputEncoding = Encoding.UTF8;
TextWriter output = Console.Out;

// ---------------------------------------------------------------- options shared by every command
Option<string?> repo = new("--repo") { Description = "The mod repository (default: the one holding the current folder)", Recursive = true };
Option<string> instance = new("--instance", "-i") { Description = "The instance name: each has its own run home and port", DefaultValueFactory = _ => "a", Recursive = true };
Option<bool> foreground = new("--foreground") { Description = "Drive the player's own game in the real profile (Windows; only when the player allows it)", Recursive = true };
Option<int?> port = new("--port") { Description = "The probe's port (default: the instance's)", Recursive = true };
Option<int> timeout = new("--timeout") { Description = "Seconds to wait (default: per command)" };

Session Open(ParseResult r) =>
    new(ModConfig.Load(ModConfig.FindRepo(r.GetValue(repo), Environment.CurrentDirectory)), r.GetValue(instance)!, !r.GetValue(foreground), output, port: r.GetValue(port));

// Runs a command body: a HarnessException is one message and an exit code, not a stack trace.
int Guard(Func<int> body)
{
    try
    {
        return body();
    }
    catch (HarnessException e)
    {
        Console.Error.WriteLine(e.Message);
        return e.Code;
    }
}

RootCommand root = new("Test Oxygen Not Included mods inside the real game: isolated background game instances, a probe to drive them, C# tests and Gherkin acceptance specs.");
root.Options.Add(repo);
root.Options.Add(instance);
root.Options.Add(foreground);
root.Options.Add(port);

// ---------------------------------------------------------------- list
Command list = new("list", "Every harness instance on this machine (any repository), other game processes, memory");
list.SetAction(_ => Guard(() =>
{
    Instances.WriteList(IPlatform.Current, output);
    return ExitCode.Ok;
}));
root.Subcommands.Add(list);

// ---------------------------------------------------------------- start
Option<string?> save = new("--save") { Description = "A save of the test-save folder to load (default: the configured one, else the newest)" };
Option<bool> noBuild = new("--no-build") { Description = "Do not build and deploy the mod and the probe" };
Option<bool> mainMenu = new("--main-menu") { Description = "Stop at the main menu instead of loading a save" };
Option<bool> withoutMod = new("--without-mod") { Description = "Start with the mod under test disabled" };
Option<string[]> extraMod = new("--extra-mod") { Description = "Another mod's .csproj to build, deploy and enable beside the mod (repeatable)", AllowMultipleArgumentsPerToken = true };
Option<string[]> contentMod = new("--content-mod") { Description = "A folder holding a mod without code (and maybe a make.cs writing its files) to install and enable in the run home (repeatable)", AllowMultipleArgumentsPerToken = true };
Option<bool> baseGame = new("--base-game") { Description = "The base game instead of Spaced Out" };
Option<bool> freshSaves = new("--fresh-saves") { Description = "Copy the test saves again, dropping saves a test wrote" };
Option<string> size = new("--size") { Description = "The game's window size, WIDTHxHEIGHT", DefaultValueFactory = _ => "2560x1440" };
Option<int> maxFps = new("--max-fps") { Description = "Frame-rate cap (0: none)", DefaultValueFactory = _ => 60 };
Option<bool> keepDialogs = new("--keep-dialogs") { Description = "Leave the dialogs open once loaded" };
Option<bool> allowOthers = new("--allow-others") { Description = "Start even while a game that is not a harness instance runs" };
Option<double?> minFreeGB = new("--min-free-gb") { Description = "Free memory a new game needs, besides what running games have still to grow (default 9, or ONIPROBE_MIN_FREE_GB)" };
Option<int?> maxInstances = new("--max-instances") { Description = "Most games at once (default one per 12 GB of RAM, or ONIPROBE_MAX_INSTANCES)" };
Option<string?> moono = new("--moono") { Description = "Windows: the OniMoono.exe to run (default: the newest installed)" };
Option<string[]> moonoArg = new("--moono-arg") { Description = "An extra argument for Moono or the game (repeatable)", AllowMultipleArgumentsPerToken = true };
Option<bool> realSteam = new("--real-steam") { Description = "Sign the test game into Steam instead of the offline stand-in" };
Option<bool> headless = new("--headless") { Description = "Moono's headless renderer (no screenshots)" };
Option<bool> keepOnTop = new("--keep-on-top") { Description = "Leave the game window where it opens" };
Option<bool> noMinimize = new("--no-minimize") { Description = "Behind every window but not minimised" };
Option<bool> lockInput = new("--lock-input") { Description = "Moono's --background: the game ignores the real mouse and keyboard" };
Option<string> gameTweak = new("--game-tweak") { Description = "Moono's game tweak preset", DefaultValueFactory = _ => "none" };
Option<bool> vsyncOff = new("--vsync-off") { Description = "Turn vertical sync off" };
Option<string> windowMode = new("--window-mode") { Description = "borderless, windowed or exclusive", DefaultValueFactory = _ => "borderless" };
windowMode.AcceptOnlyFromAmong("borderless", "windowed", "exclusive");
Option<string> priority = new("--priority") { Description = "The game's process priority", DefaultValueFactory = _ => "BelowNormal" };
priority.AcceptOnlyFromAmong("Idle", "BelowNormal", "Normal");

Command start = new("start", "Build and deploy the mod and the probe, launch the game in the background and load a test save")
{
    save, noBuild, mainMenu, withoutMod, extraMod, contentMod, baseGame, freshSaves, size, maxFps, keepDialogs, allowOthers, minFreeGB, maxInstances,
    moono, moonoArg, realSteam, headless, keepOnTop, noMinimize, lockInput, gameTweak, vsyncOff, windowMode, priority, timeout,
};
start.SetAction(r => Guard(() =>
{
    string[] wh = r.GetValue(size)!.Split('x', 'X');
    if (wh.Length != 2 || !int.TryParse(wh[0], out int w) || !int.TryParse(wh[1], out int h))
    {
        throw new HarnessException("--size: WIDTHxHEIGHT, e.g. 1280x800", ExitCode.Usage);
    }
    Open(r).Start(new StartOptions
    {
        Save = r.GetValue(save),
        NoBuild = r.GetValue(noBuild),
        MainMenu = r.GetValue(mainMenu),
        WithoutMod = r.GetValue(withoutMod),
        ExtraMods = r.GetValue(extraMod) ?? [],
        ContentMods = r.GetValue(contentMod) ?? [],
        BaseGame = r.GetValue(baseGame),
        FreshSaves = r.GetValue(freshSaves),
        Width = w,
        Height = h,
        MaxFps = r.GetValue(maxFps),
        KeepDialogs = r.GetValue(keepDialogs),
        AllowOthers = r.GetValue(allowOthers),
        MinFreeGB = r.GetValue(minFreeGB),
        MaxInstances = r.GetValue(maxInstances),
        Port = r.GetValue(port),
        MoonoExe = r.GetValue(moono),
        MoonoArgs = r.GetValue(moonoArg) ?? [],
        RealSteam = r.GetValue(realSteam),
        Headless = r.GetValue(headless),
        KeepOnTop = r.GetValue(keepOnTop),
        NoMinimize = r.GetValue(noMinimize),
        LockInput = r.GetValue(lockInput),
        GameTweak = r.GetValue(gameTweak)!,
        VSyncOff = r.GetValue(vsyncOff),
        WindowMode = r.GetValue(windowMode)!,
        Priority = r.GetValue(priority)!,
        TimeoutSeconds = r.GetValue(timeout),
    });
    return ExitCode.Ok;
}));
root.Subcommands.Add(start);

// ---------------------------------------------------------------- stop, restore
Command stop = new("stop", "Quit the instance; report leftovers, desktop focus grabs and the player-profile check");
stop.SetAction(r => Guard(() =>
{
    Open(r).Stop();
    return ExitCode.Ok;
}));
root.Subcommands.Add(stop);

Command restore = new("restore", "Foreground: remove the probe from the player's profile. Background: stop and report");
restore.SetAction(r => Guard(() =>
{
    Open(r).Restore();
    return ExitCode.Ok;
}));
root.Subcommands.Add(restore);

// ---------------------------------------------------------------- send
Argument<string> command = new("command") { Description = "A probe command, e.g. status, \"screenshot?maxw=1600\", help" };
Command send = new("send", "Send one command to the probe and print its reply") { command, timeout };
send.SetAction(r => Guard(() =>
{
    string reply = Open(r).Send(r.GetValue(command)!, r.GetValue(timeout));
    output.WriteLine(reply);
    return reply.StartsWith("ERR", StringComparison.Ordinal) ? ExitCode.Failed : ExitCode.Ok;
}));
root.Subcommands.Add(send);

// ---------------------------------------------------------------- test
Argument<string> testFile = new("file") { Description = "The test's .cs file" };
Argument<string?> typeMethod = new("type-method") { Description = "Type.Method to run (default: the file's public static class, Run)", Arity = ArgumentArity.ZeroOrOne };
Argument<string?> testArg = new("arg") { Description = "The argument passed to the test", Arity = ArgumentArity.ZeroOrOne };
Command test = new("test", "Compile one test file and run it in the game; passes when it ends RESULT PASS") { testFile, typeMethod, testArg, timeout };
test.SetAction(r => Guard(() => Open(r).Test(r.GetValue(testFile)!, r.GetValue(typeMethod), r.GetValue(testArg) ?? "", r.GetValue(timeout)) ? ExitCode.Ok : ExitCode.Failed));
root.Subcommands.Add(test);

// ---------------------------------------------------------------- accept
Argument<string[]> features = new("features") { Description = "Feature files or folders (default: the acceptance folder of oniprobe.json)", Arity = ArgumentArity.ZeroOrMore };
Option<string[]> acceptOptions = new("--option") { Description = "Only the specs of this mod option, by its id (its @option: tag); repeatable", AllowMultipleArgumentsPerToken = true };
Option<int?> acceptSeed = new("--seed") { Description = "Repeat a run's random order (its report gives the seed); 0: the files' order" };
Option<bool> acceptHealth = new("--health") { Description = "Only the toolbox's generic health specs (every option on, off and on again, saved and loaded, without the mod)" };
Option<bool> acceptCompile = new("--compile-only") { Description = "Build the mod and compile the step files, without launching the game" };
Option<int> acceptParallel = new("--parallel") { Description = "Share the features out over this many instances at once (named after --instance: a, a2, a3...), each started when memory allows", DefaultValueFactory = _ => 1 };
Option<bool> acceptNoBuild = new("--no-build") { Description = "The mod and the probe are already built into the run home (a parallel run's workers)", Hidden = true };
Command accept = new("accept", "Run the Gherkin acceptance specs, each scenario in the launch it needs, with control runs; writes report.md and junit.xml") { features, acceptOptions, acceptSeed, acceptHealth, acceptCompile, acceptParallel, acceptNoBuild, allowOthers };
accept.SetAction(r => Guard(() =>
{
    AcceptRequest request = new(r.GetValue(features) ?? [], r.GetValue(acceptOptions) ?? [], r.GetValue(acceptSeed), r.GetValue(acceptHealth), r.GetValue(acceptCompile), r.GetValue(acceptNoBuild), r.GetValue(allowOthers));
    int n = r.GetValue(acceptParallel);
    if (n > 1 && !request.CompileOnly)
    {
        string baseName = r.GetValue(instance)!;
        List<string> names = [.. Enumerable.Range(1, n).Select(i => i == 1 ? baseName : baseName + i.ToString(System.Globalization.CultureInfo.InvariantCulture))];
        ModConfig cfg = ModConfig.Load(ModConfig.FindRepo(r.GetValue(repo), Environment.CurrentDirectory));
        return new ParallelAcceptance(name => new Session(cfg, name, true, output), output).Run(request, names) ? ExitCode.Ok : ExitCode.Failed;
    }
    AcceptanceResult result = new Acceptance(Open(r), output).Run(request);
    return result.Passed ? ExitCode.Ok : ExitCode.Failed;
}));
root.Subcommands.Add(accept);

// ---------------------------------------------------------------- log
Option<string?> since = new("--since") { Description = "From the last line containing this marker" };
Option<bool> all = new("--all") { Description = "From the start of the log" };
Command log = new("log", "New Player.log lines that matter: the mod's, the probe's, errors and exceptions") { since, all };
log.SetAction(r => Guard(() =>
{
    IReadOnlyList<string> lines = Open(r).Log(r.GetValue(since), r.GetValue(all));
    output.WriteLine(lines.Count == 0 ? "(no matching lines)" : string.Join(Environment.NewLine, lines));
    return ExitCode.Ok;
}));
root.Subcommands.Add(log);

// ---------------------------------------------------------------- os (Windows, foreground)
Argument<string> osAction = new("action") { Description = "focus, click, move, wheel, drag or key" };
Argument<string?> osA = new("x-or-key") { Arity = ArgumentArity.ZeroOrOne };
Argument<string?> osB = new("y") { Arity = ArgumentArity.ZeroOrOne };
Option<string?> mods = new("--mods") { Description = "Modifiers held: shift, ctrl, alt (comma-separated)" };
Option<string> button = new("--button") { DefaultValueFactory = _ => "left" };
Option<int> notches = new("--notches") { Description = "Wheel notches; negative scrolls down", DefaultValueFactory = _ => -3 };
Option<string?> to = new("--to") { Description = "Drag end, \"X,Y\"" };
Command os = new("os", "Real mouse and keyboard input to the player's own game (foreground only; takes the desktop; Linux needs xdotool)") { osAction, osA, osB, mods, button, notches, to };
os.SetAction(r => Guard(() =>
{
    if (!r.GetValue(foreground))
    {
        throw new HarnessException("os input takes the real mouse and the desktop: --foreground only (background games take click, key and input over the probe)", ExitCode.Usage);
    }
    Session s = Open(r);
    System.Diagnostics.Process game = s.Game() ?? throw new HarnessException("game not running", ExitCode.NotRunning);
    string action = r.GetValue(osAction)!;
    string? a = r.GetValue(osA);
    int x = action == "key" || a is null ? 0 : int.Parse(a, System.Globalization.CultureInfo.InvariantCulture);
    int y = r.GetValue(osB) is string b ? int.Parse(b, System.Globalization.CultureInfo.InvariantCulture) : 0;
    output.WriteLine(OsInput.Run(IPlatform.Current.DesktopInput, game, action, x, y, r.GetValue(mods), r.GetValue(button)!, r.GetValue(notches), r.GetValue(to), action == "key" ? a : null));
    return ExitCode.Ok;
}));
root.Subcommands.Add(os);

// ---------------------------------------------------------------- mcp
Command mcp = new("mcp", "Serve these commands as Model Context Protocol tools over stdio, for AI coding assistants (register: oniprobe mcp)");
mcp.SetAction(async (_, cancel) =>
{
    // stdout carries the protocol, so every log line goes to stderr.
    HostApplicationBuilder builder = Host.CreateApplicationBuilder([]);
    builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
    builder.Logging.SetMinimumLevel(LogLevel.Warning);
    builder.Services.AddMcpServer(o => o.ServerInfo = new() { Name = "oniprobe", Version = ToolVersion() })
        .WithStdioServerTransport().WithToolsFromAssembly();
    await builder.Build().RunAsync(cancel).ConfigureAwait(false);
    return ExitCode.Ok;
});
root.Subcommands.Add(mcp);

return await root.Parse(args).InvokeAsync().ConfigureAwait(false);

static string ToolVersion() =>
    typeof(Session).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
