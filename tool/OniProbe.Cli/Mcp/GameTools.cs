using System.ComponentModel;
using System.Globalization;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace OniProbe.Cli.Mcp;

/// <summary>
/// Tools that drive a running instance's game: each builds one probe command (see the harness README's HTTP commands;
/// <c>send</c> stays for the rest) and can return a screenshot taken right after it. Input goes through the probe's
/// in-process virtual input, never the real mouse or keyboard, so it works with the window minimised and several games
/// side by side. Screen coordinates are full-resolution game pixels, origin top-left (a full-size screenshot's).
/// </summary>
[McpServerToolType]
internal static class GameTools
{
    private static readonly TimeSpan InputWait = TimeSpan.FromMinutes(6);

    private sealed class Query
    {
        private readonly List<string> parts = [];
        private readonly string path;

        public Query(string path)
        {
            this.path = path;
        }

        public string? Problem { get; private set; }

        public Query Add(string key, string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return this;
            }
            if (value.Contains('&', StringComparison.Ordinal))
            {
                Problem = key + " cannot contain '&'";
            }
            parts.Add(key + "=" + value.Trim());
            return this;
        }

        public Query Add(string key, int? value)
        {
            return value.HasValue ? Add(key, value.Value.ToString(CultureInfo.InvariantCulture)) : this;
        }

        public Query Add(string key, double? value)
        {
            return value.HasValue ? Add(key, value.Value.ToString(CultureInfo.InvariantCulture)) : this;
        }

        public bool Any => parts.Count > 0;

        public override string ToString() => parts.Count == 0 ? path : path + "?" + string.Join('&', parts);
    }

    /// <summary>Sends the command; with <paramref name="shot"/>, appends a screenshot taken after the reply.</summary>
    private static async Task<CallToolResult> Run(Query q, string? instance, string? repo, bool shot, CancellationToken cancel, TimeSpan? timeout = null)
    {
        if (q.Problem != null)
        {
            return Tools.Error(q.Problem);
        }
        string repoPath = SelfRunner.Repo(repo);
        List<string> args = Tools.Instance("send", instance);
        args.Insert(1, q.ToString());
        SelfRunner.Result result = await SelfRunner.RunAsync(repoPath, args, timeout ?? Tools.Quick, cancel).ConfigureAwait(false);
        bool failed = !result.Ok || result.Output.StartsWith("ERR", StringComparison.Ordinal);
        CallToolResult reply = Tools.Text(result with { ExitCode = failed ? Math.Max(1, result.ExitCode) : 0 });
        if (!shot || failed)
        {
            return reply;
        }
        CallToolResult image = await Tools.Shot(repoPath, instance, 1280, null, cancel).ConfigureAwait(false);
        reply.Content = [.. reply.Content, .. image.Content];
        return reply;
    }

    private const string ShotHelp = "Also return a screenshot taken after it (default false).";
    private const string InstanceHelp = "Instance name (default a).";
    private const string RepoHelp = "Mod repository (default: the current project).";

    [McpServerTool(Name = "status"), Description("State of an instance's game: main menu / loading / colony, paused, speed, cycle, active world, overlay, camera, selected object, open dialogs, log counters (mod warnings, errors, exceptions), the focus guard.")]
    public static Task<CallToolResult> Status(
        [Description(InstanceHelp)] string? instance = null,
        [Description(RepoHelp)] string? repo = null,
        CancellationToken cancel = default)
    {
        return Run(new Query("status"), instance, repo, false, cancel);
    }

    [McpServerTool(Name = "control"), Description("Game controls: pause, unpause, speed 1-3, overlay (None, Power, Logic, Oxygen, GasConduit, LiquidConduit, SolidConveyor, Temperature, Light, Decor, Rooms, ...), close open dialogs. Give one.")]
    public static Task<CallToolResult> Control(
        [Description("pause, unpause, close_dialogs, list_dialogs")] string? action = null,
        [Description("Game speed 1, 2 or 3.")] int? speed = null,
        [Description("Overlay id, e.g. Power; None to leave the overlay.")] string? overlay = null,
        [Description(ShotHelp)] bool screenshot = false,
        [Description(InstanceHelp)] string? instance = null,
        [Description(RepoHelp)] string? repo = null,
        CancellationToken cancel = default)
    {
        Query q;
        if (speed.HasValue)
        {
            q = new Query("speed").Add("v", speed);
        }
        else if (!string.IsNullOrWhiteSpace(overlay))
        {
            q = new Query("overlay").Add("mode", overlay);
        }
        else
        {
            switch (action?.Trim().ToLowerInvariant())
            {
                case "pause":
                    q = new Query("pause");
                    break;
                case "unpause":
                    q = new Query("unpause");
                    break;
                case "close_dialogs":
                    q = new Query("dialogs/close");
                    break;
                case "list_dialogs":
                    q = new Query("dialogs");
                    break;
                default:
                    return Task.FromResult(Tools.Error("give action (pause, unpause, close_dialogs, list_dialogs), speed or overlay"));
            }
        }
        return Run(q, instance, repo, screenshot, cancel);
    }

    [McpServerTool(Name = "camera"), Description("Moves the camera to a cell or world position and/or sets the zoom; switches asteroid or rocket interior with world. No argument: reports camera, zoom and the worlds.")]
    public static async Task<CallToolResult> Camera(
        [Description("Cell number to centre on.")] int? cell = null,
        [Description("World x (instead of cell).")] double? x = null,
        [Description("World y (instead of cell).")] double? y = null,
        [Description("Orthographic size: 8 close, 20 normal, 75+ far.")] double? zoom = null,
        [Description("World id to switch to first (see the worlds list).")] int? world = null,
        [Description(ShotHelp)] bool screenshot = false,
        [Description(InstanceHelp)] string? instance = null,
        [Description(RepoHelp)] string? repo = null,
        CancellationToken cancel = default)
    {
        if (world.HasValue)
        {
            CallToolResult switched = await Run(new Query("world").Add("id", world), instance, repo, false, cancel).ConfigureAwait(false);
            if (switched.IsError == true)
            {
                return switched;
            }
        }
        Query q = new Query("camera").Add("cell", cell).Add("x", x).Add("y", y).Add("zoom", zoom);
        if (!q.Any && !world.HasValue)
        {
            CallToolResult cam = await Run(q, instance, repo, false, cancel).ConfigureAwait(false);
            CallToolResult worlds = await Run(new Query("worlds"), instance, repo, false, cancel).ConfigureAwait(false);
            cam.Content = [.. cam.Content, .. worlds.Content];
            return cam;
        }
        return await Run(q, instance, repo, screenshot, cancel).ConfigureAwait(false);
    }

    [McpServerTool(Name = "find"), Description("Live objects of a prefab (building, critter, item, Duplicant: e.g. Minion, Ladder, ManualGenerator), active world first, nearest the camera first, with cell, world, position and screen point.")]
    public static Task<CallToolResult> Find(
        [Description("Prefab id.")] string prefab,
        [Description("At most this many (default 10).")] int? n = null,
        [Description("Only this world id.")] int? world = null,
        [Description(InstanceHelp)] string? instance = null,
        [Description(RepoHelp)] string? repo = null,
        CancellationToken cancel = default)
    {
        return Run(new Query("find").Add("id", prefab).Add("n", n).Add("world", world), instance, repo, false, cancel);
    }

    [McpServerTool(Name = "select"), Description("Selects an object like a click: its details panel and side screens open, the camera goes to it. By prefab (and index from find) or by cell; none deselects. Returns what is selected and its side screens.")]
    public static async Task<CallToolResult> Select(
        [Description("Prefab id.")] string? prefab = null,
        [Description("Which one of that prefab (find order, default 0).")] int? index = null,
        [Description("Cell (instead of prefab).")] int? cell = null,
        [Description("Object layer at that cell, e.g. Building, Pickupables (default: the game's click order).")] string? layer = null,
        [Description("Deselect.")] bool none = false,
        [Description("Leave the camera where it is.")] bool noFocus = false,
        [Description(ShotHelp)] bool screenshot = false,
        [Description(InstanceHelp)] string? instance = null,
        [Description(RepoHelp)] string? repo = null,
        CancellationToken cancel = default)
    {
        Query q = new Query("select");
        if (none)
        {
            q.Add("none", "1");
        }
        else if (!string.IsNullOrWhiteSpace(prefab))
        {
            q.Add("id", prefab).Add("index", index);
        }
        else if (cell.HasValue)
        {
            q.Add("cell", cell).Add("layer", layer);
        }
        else
        {
            return Tools.Error("give prefab, cell or none");
        }
        if (noFocus)
        {
            q.Add("focus", "0");
        }
        CallToolResult result = await Run(q, instance, repo, false, cancel).ConfigureAwait(false);
        if (result.IsError == true || none)
        {
            return result;
        }
        return await Run(new Query("selected"), instance, repo, screenshot, cancel).ConfigureAwait(false);
    }

    [McpServerTool(Name = "click"), Description("Clicks in the world (tools, buildings, cells) through the probe's virtual mouse: by screen point, cell or world position, with any button and Shift/Ctrl/Alt. The target must be on screen (camera first). For the interface (buttons, tabs, side screens) use ui_click.")]
    public static Task<CallToolResult> Click(
        [Description("Screen x (with y).")] int? x = null,
        [Description("Screen y (with x).")] int? y = null,
        [Description("Cell number (instead of x,y).")] int? cell = null,
        [Description("World x (with worldY).")] double? worldX = null,
        [Description("World y (with worldX).")] double? worldY = null,
        [Description("left (default), right or middle.")] string? button = null,
        [Description("Modifier keys held, e.g. shift or ctrl,alt.")] string? mods = null,
        [Description(ShotHelp)] bool screenshot = false,
        [Description(InstanceHelp)] string? instance = null,
        [Description(RepoHelp)] string? repo = null,
        CancellationToken cancel = default)
    {
        Query q = new Query("click").Add("x", x).Add("y", y).Add("cell", cell).Add("wx", worldX).Add("wy", worldY)
            .Add("button", button).Add("mods", mods);
        return Run(q, instance, repo, screenshot, cancel, InputWait);
    }

    [McpServerTool(Name = "key"), Description("Presses a key through the probe's virtual input, as the game's key bindings see it. Names are Unity KeyCode names: F1, A, Alpha1, Escape, Return, Tab, Space, LeftShift, ...")]
    public static Task<CallToolResult> Key(
        [Description("KeyCode name.")] string key,
        [Description("Modifier keys held, e.g. shift or ctrl,alt.")] string? mods = null,
        [Description(ShotHelp)] bool screenshot = false,
        [Description(InstanceHelp)] string? instance = null,
        [Description(RepoHelp)] string? repo = null,
        CancellationToken cancel = default)
    {
        return Run(new Query("key").Add("k", key).Add("mods", mods), instance, repo, screenshot, cancel, InputWait);
    }

    [McpServerTool(Name = "input"), Description("Runs a virtual input script, for drags, holds and sequences: steps separated by ';' — move:X:Y, cell:N, world:X:Y, down:Key, up:Key, tap:Key, click[:Mouse0], wait:frames, waitms:ms, release. Keys are KeyCode names (Mouse0 = left button). Example drag: move:800:600;down:Mouse0;wait:3;move:1200:600;wait:3;up:Mouse0")]
    public static Task<CallToolResult> Input(
        [Description("The steps.")] string seq,
        [Description(ShotHelp)] bool screenshot = false,
        [Description(InstanceHelp)] string? instance = null,
        [Description(RepoHelp)] string? repo = null,
        CancellationToken cancel = default)
    {
        return Run(new Query("input").Add("seq", seq), instance, repo, screenshot, cancel, InputWait);
    }

    [McpServerTool(Name = "hover"), Description("Moves the virtual mouse over a screen point or cell and returns the hover card text the game shows there.")]
    public static Task<CallToolResult> Hover(
        [Description("Screen x (with y).")] int? x = null,
        [Description("Screen y (with x).")] int? y = null,
        [Description("Cell number (instead of x,y).")] int? cell = null,
        [Description("Keep the mouse there afterwards (e.g. to screenshot the card); release it with input 'release'.")] bool keep = false,
        [Description(ShotHelp)] bool screenshot = false,
        [Description(InstanceHelp)] string? instance = null,
        [Description(RepoHelp)] string? repo = null,
        CancellationToken cancel = default)
    {
        Query q = new Query("hover").Add("x", x).Add("y", y).Add("cell", cell);
        if (keep || screenshot)
        {
            q.Add("release", "0");
        }
        return Run(q, instance, repo, screenshot, cancel, InputWait);
    }

    [McpServerTool(Name = "ui_find"), Description("Finds visible interface elements by their text or object name: screen rectangle, centre, full path and the clickable handler above each. Use before ui_click when a text is ambiguous.")]
    public static Task<CallToolResult> UiFind(
        [Description("Visible text, or part of it.")] string? text = null,
        [Description("Object name, or part of it (instead of text).")] string? name = null,
        [Description("At most this many (default 20).")] int? n = null,
        [Description(InstanceHelp)] string? instance = null,
        [Description(RepoHelp)] string? repo = null,
        CancellationToken cancel = default)
    {
        if (string.IsNullOrWhiteSpace(text) && string.IsNullOrWhiteSpace(name))
        {
            return Task.FromResult(Tools.Error("give text or name"));
        }
        return Run(new Query("ui/find").Add("text", text).Add("name", name).Add("n", n), instance, repo, false, cancel);
    }

    [McpServerTool(Name = "ui_click"), Description("Clicks an interface element (button, tab, toggle, side screen entry) without the mouse, through the UI's pointer events: by visible text, object name, full path from ui_find, or screen point.")]
    public static Task<CallToolResult> UiClick(
        [Description("Visible text.")] string? text = null,
        [Description("Object name.")] string? name = null,
        [Description("Full path as ui_find prints it.")] string? path = null,
        [Description("Screen x (with y).")] int? x = null,
        [Description("Screen y (with x).")] int? y = null,
        [Description("right for a right click (default left).")] string? button = null,
        [Description(ShotHelp)] bool screenshot = false,
        [Description(InstanceHelp)] string? instance = null,
        [Description(RepoHelp)] string? repo = null,
        CancellationToken cancel = default)
    {
        Query q = new Query("ui/click").Add("text", text).Add("name", name).Add("path", path).Add("x", x).Add("y", y).Add("button", button);
        if (!q.Any)
        {
            return Task.FromResult(Tools.Error("give text, name, path or x,y"));
        }
        return Run(q, instance, repo, screenshot, cancel, InputWait);
    }

    [McpServerTool(Name = "inspect"), Description("Reads, sets or calls any game or mod member by a dotted path from a type name, e.g. SpeedControlScreen.Instance.IsPaused, GameClock.Instance.GetCycle, Klei.GenericGameSettings.instance.disableAutosave; [i] indexes lists and dictionaries. For more than a value or two, write a test instead.")]
    public static Task<CallToolResult> Inspect(
        [Description("Dotted member path.")] string path,
        [Description("Value to set (a set).")] string? set = null,
        [Description("Call the method at path, with these comma-separated arguments (empty string for none).")] string? call = null,
        [Description(InstanceHelp)] string? instance = null,
        [Description(RepoHelp)] string? repo = null,
        CancellationToken cancel = default)
    {
        Query q;
        if (set != null)
        {
            q = new Query("set").Add("p", path).Add("v", set);
        }
        else if (call != null)
        {
            q = new Query("call").Add("p", path).Add("a", call);
        }
        else
        {
            q = new Query("get").Add("p", path);
        }
        return Run(q, instance, repo, false, cancel);
    }

    [McpServerTool(Name = "features"), Description("The mod's features (from oniprobe.json's featureRegistry): id, wanted, active, broken, conflicting.")]
    public static Task<CallToolResult> Features(
        [Description(InstanceHelp)] string? instance = null,
        [Description(RepoHelp)] string? repo = null,
        CancellationToken cancel = default)
    {
        return Run(new Query("features"), instance, repo, false, cancel);
    }
}
