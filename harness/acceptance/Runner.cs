// Runs Gherkin scenarios inside the game. oniprobe accept compiles this folder, the mod's step files and
// TestKit/TestLab into one assembly and calls Runner.Run through the probe's run command, one scenario per call:
//   list:<feature file>                      the scenarios: index, line, tags, name; undefined steps with a stub
//   run:<feature file>#<index>[:control][;isolate]  one scenario; control runs it with its @option: options off;
//                                            isolate turns every other option off for it (a launch with every option on)
//   reload:                                  loads the launch's save again in the running game (seconds, no restart)
//   restart:<ids>, atload:<id>=0|1,...       options that need a restart; writes options for the next start (* = all)
// Before and after each scenario the runner compares the colony's state outside the labs (ColonyState): a difference
// is printed as LEAK lines, and the harness then reloads the save before the next scenario.
// A scenario's verdict: pass; fail (a When or Then step failed, or a new error signature in the log); blocked (a Given
// step failed, a step is undefined, or the harness failed): blocked never counts against a feature.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace OniTests.Acceptance
{
    /// <summary>The mod's hooks: implemented once per mod in its step files (a non-abstract subclass is found by type).</summary>
    public abstract class AcceptanceMod
    {
        /// <summary>Sets one of the mod's options at run time, as its options screen would (nothing written to disk).</summary>
        public abstract void SetOption(string id, bool on);

        /// <summary>The ids of the mod's on/off options.</summary>
        public abstract IEnumerable<string> OptionIds();

        /// <summary>The current value of an on/off option.</summary>
        public abstract bool GetOption(string id);

        /// <summary>True when turning the option off takes effect only after a restart: a control run cannot test it.</summary>
        public virtual bool NeedsRestart(string id) => false;

        /// <summary>True when turning the option on takes effect only after a restart: a scenario that needs it on runs in a
        /// launch started with it on (<see cref="SetOptionsAtLoad"/>).</summary>
        public virtual bool NeedsRestartToTurnOn(string id) => NeedsRestart(id);

        /// <summary>Writes these on/off options to the mod's settings file, as its options screen's OK does, for the next
        /// start only (the running game may ignore them). Needed for options that need a restart.</summary>
        public virtual void SetOptionsAtLoad(IDictionary<string, bool> values) =>
            throw new NotSupportedException("the mod's AcceptanceMod does not implement SetOptionsAtLoad");

        /// <summary>The mod's own colony-wide state, compared before and after each scenario with the harness's own
        /// (Duplicants, buildings outside the labs, research, schedules, sandbox, options): name to a short value.</summary>
        public virtual IDictionary<string, string> State() => new Dictionary<string, string>();
    }

    /// <summary>The running scenario: what its steps share. Reset before each scenario.</summary>
    public static class ScenarioContext
    {
        public static string Name { get; internal set; }
        public static List<string> Tags { get; internal set; } = new List<string>();
        /// <summary>True in the control run: the scenario's @option: options are off.</summary>
        public static bool Control { get; internal set; }
        /// <summary>The kind of the step running now.</summary>
        public static StepKind Kind { get; internal set; }
        /// <summary>Named objects the steps made or found ("the Neural Vacillator", "the Duplicant").</summary>
        public static Dictionary<string, GameObject> Objects { get; } = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Values one step keeps for a later one.</summary>
        public static Dictionary<string, object> Values { get; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        internal static StringBuilder Output;
        internal static readonly List<System.Action> Cleanups = new List<System.Action>();

        /// <summary>Names of the objects the scenario made (<see cref="Add"/>): deleted after it.</summary>
        internal static readonly HashSet<string> Created = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static void Note(string line) => Output?.Append("  ").Append(line).Append('\n');

        /// <summary>
        /// Names an object the scenario made: deleted when the scenario ends, and found again (the loaded copy) after
        /// "the colony is saved and loaded again". Use it for everything a step creates.
        /// </summary>
        public static void Add(string name, GameObject go)
        {
            Objects[name] = go;
            if (!Created.Add(name)) return;
            OnCleanup(() =>
            {
                GameObject current;
                if (Objects.TryGetValue(name, out current) && current != null) Util.KDestroyGameObject(current);
            });
        }

        /// <summary>Runs after the scenario, pass or fail, last registered first.</summary>
        public static void OnCleanup(System.Action a) => Cleanups.Add(a);

        /// <summary>Why the launch's save must be loaded again after this scenario (null: no need).</summary>
        internal static string ReloadReason;

        /// <summary>
        /// For a change no cleanup can undo (the game made something of its own, such as the schedule it adds for the
        /// first Bionic Duplicant): the launch's save is loaded again after the scenario, and the change is not a leak.
        /// </summary>
        public static void ReloadAfter(string why)
        {
            if (ReloadReason == null) ReloadReason = why;
        }

        /// <summary>
        /// For setup that a player could not do (placing a finished building, moving a Duplicant, editing the world):
        /// allowed only in Given steps, so that When and Then go through what a player does and sees.
        /// </summary>
        public static void SetupOnly(string what)
        {
            if (Kind != StepKind.Given) throw new Exception(what + " is setup a player cannot do: only a Given step may do it");
        }

        public static GameObject Get(string name) =>
            Objects.TryGetValue(name, out GameObject go) && go != null ? go : throw new StepFailed("no " + name + " in this scenario");

        public static AcceptanceMod Mod { get; internal set; }

        internal static void Reset(GherkinScenario sc, bool control)
        {
            Name = sc.Name;
            Tags = sc.Tags;
            Control = control;
            Objects.Clear();
            Values.Clear();
            Cleanups.Clear();
            Created.Clear();
            ReloadReason = null;
        }
    }

    public static class Runner
    {
        private static Assembly Asm => typeof(Runner).Assembly;

        public static IEnumerator Run(string arg, StringBuilder output)
        {
            ScenarioContext.Output = output;
            if (arg.StartsWith("list:"))
            {
                List(arg.Substring(5), output);
                yield break;
            }
            if (arg.StartsWith("restart:") || arg.StartsWith("atload:"))
            {
                AtLoad(arg, output);
                yield break;
            }
            if (arg == "reload:")
            {
                yield return Reload(output);
                yield break;
            }
            if (!arg.StartsWith("run:"))
            {
                output.Append("ERR use list:<feature>, run:<feature>#<index>[:control][;isolate], reload:, restart:<ids> or atload:<id>=0|1,...\n");
                yield break;
            }
            string spec = arg.Substring(4);
            bool isolate = spec.EndsWith(";isolate");
            if (isolate) spec = spec.Substring(0, spec.Length - 8);
            bool control = spec.EndsWith(":control");
            if (control) spec = spec.Substring(0, spec.Length - 8);
            int hash = spec.LastIndexOf('#');
            GherkinFeature feature;
            GherkinScenario sc;
            try
            {
                feature = Gherkin.Parse(File.ReadAllText(spec.Substring(0, hash)), spec.Substring(0, hash));
                int index = int.Parse(spec.Substring(hash + 1));
                sc = feature.Scenarios.FirstOrDefault(s => s.Index == index) ?? throw new Exception("no scenario " + index);
            }
            catch (Exception e)
            {
                output.Append("VERDICT blocked ").Append(e.Message).Append('\n');
                yield break;
            }
            LaunchSave();
            yield return RunScenario(feature, sc, control, isolate, output);
        }

        private const string LaunchSaveKey = "OniTests.Acceptance.launchSave";

        /// <summary>The save this launch loaded, noted before its first scenario (a scenario may save and load another).</summary>
        public static string LaunchSavePath => LaunchSave();

        private static string LaunchSave()
        {
            if (!(AppDomain.CurrentDomain.GetData(LaunchSaveKey) is string path))
            {
                path = SaveLoader.GetActiveSaveFilePath();
                AppDomain.CurrentDomain.SetData(LaunchSaveKey, path);
            }
            return path;
        }

        /// <summary>
        /// Gives back the memory a colony load left in holes: each load allocates the colony's big arrays anew, and .NET
        /// does not compact large objects by default, so without this a game grows about 150 MB a load.
        /// </summary>
        public static void CompactMemory()
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect();
        }

        private static IEnumerator Reload(StringBuilder output)
        {
            string path = LaunchSave();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                output.Append("ERR no save to reload (").Append(path).Append(")\n");
                yield break;
            }
            if (SpeedControlScreen.Instance != null) Kit.Pause();
            Game old = Game.Instance;
            Lab.ForgetAll();   // the launch's save has none of the labs
            LoadScreen.DoLoad(path);
            float t0 = Time.realtimeSinceStartup;
            while (!(Game.Instance != null && Game.Instance != old && !Game.Instance.IsLoading() && SpeedControlScreen.Instance != null
                && GameClock.Instance != null && Kit.Dupes().Count > 0))
            {
                if (Time.realtimeSinceStartup - t0 > 240f)
                {
                    output.Append("ERR the colony did not load again within 240 s\n");
                    yield break;
                }
                yield return null;
            }
            yield return Kit.Frames(30);
            OniProbe.Ui.CloseDialogs();
            Kit.Pause();
            CompactMemory();
            output.Append("ok reloaded ").Append(Path.GetFileName(path)).Append('\n');
        }

        private static void List(string path, StringBuilder output)
        {
            GherkinFeature f;
            try { f = Gherkin.Parse(File.ReadAllText(path), path); }
            catch (Exception e) { output.Append("ERR ").Append(e.Message).Append('\n'); return; }
            output.Append("FEATURE\t").Append(f.Name).Append('\n');
            foreach (GherkinScenario sc in f.Scenarios)
            {
                output.Append("SCENARIO\t").Append(sc.Index).Append('\t').Append(sc.Line).Append('\t')
                    .Append(string.Join(",", sc.Tags.ToArray())).Append('\t').Append(sc.Name).Append('\n');
                foreach (GherkinStep st in sc.Background.Concat(sc.Steps))
                {
                    string why = null;
                    try { if (StepRegistry.Find(Asm, st) == null) why = "undefined, add: " + StepRegistry.Snippet(st); }
                    catch (Exception e) { why = e.Message; }
                    if (why != null) output.Append("UNDEFINED\t").Append(sc.Index).Append('\t').Append(st.Line).Append('\t').Append(st.Text).Append('\t').Append(why).Append('\n');
                }
            }
        }

        private static IEnumerator RunScenario(GherkinFeature feature, GherkinScenario sc, bool control, bool isolate, StringBuilder output)
        {
            ScenarioContext.Reset(sc, control);
            ScenarioContext.Mod = FindMod();
            if (SpeedControlScreen.Instance != null) Kit.Pause();   // the state counts the pauses held
            SortedDictionary<string, string> stateBefore = ColonyState.Take(ScenarioContext.Mod);
            Game colony = Game.Instance;
            output.Append("SCENARIO ").Append(feature.Name).Append(" / ").Append(sc.Name).Append(control ? " (control: options off)" : "").Append('\n');
            long logStart = LogSignatures.Length();
            string verdict = "pass", reason = "";
            StepKind? failedKind = null;
            var restore = new Dictionary<string, bool>();
            try
            {
                foreach (string opt in sc.Tags.Where(t => t.StartsWith("option:")).Select(t => t.Substring(7)))
                {
                    if (ScenarioContext.Mod == null) { verdict = "blocked"; reason = "@option:" + opt + " but the mod has no AcceptanceMod class"; break; }
                    if (control && ScenarioContext.Mod.NeedsRestart(opt)) { verdict = "skipped"; reason = "the option " + opt + " needs a restart"; break; }
                    restore[opt] = ScenarioContext.Mod.GetOption(opt);
                    ScenarioContext.Mod.SetOption(opt, !control);
                    output.Append("  option ").Append(opt).Append(control ? " off" : " on").Append('\n');
                }
                if (isolate && verdict == "pass" && ScenarioContext.Mod != null)
                {
                    // A launch with every option on at load: only the scenario's own options stay on.
                    var off = new List<string>();
                    foreach (string id in ScenarioContext.Mod.OptionIds())
                    {
                        if (restore.ContainsKey(id) || !ScenarioContext.Mod.GetOption(id)) continue;
                        if (ScenarioContext.Mod.NeedsRestart(id)) { output.Append("  option ").Append(id).Append(" stays on: turning it off needs a restart\n"); continue; }
                        restore[id] = true;
                        ScenarioContext.Mod.SetOption(id, false);
                        off.Add(id);
                    }
                    output.Append("  ").Append(off.Count).Append(" other options off\n");
                }
                if (verdict == "pass")
                {
                    if (!Kit.Paused) Kit.Pause();
                    foreach (GherkinStep st in sc.Background.Concat(sc.Steps))
                    {
                        if (failedKind != null)
                        {
                            output.Append("STEP skip ").Append(st.Keyword).Append(' ').Append(st.Text).Append('\n');
                            continue;
                        }
                        StepMatch m;
                        try { m = StepRegistry.Find(Asm, st); }
                        catch (Exception e) { m = null; reason = e.Message; }
                        if (m == null)
                        {
                            output.Append("STEP undefined ").Append(st.Keyword).Append(' ').Append(st.Text).Append(" -- ")
                                .Append(reason.Length > 0 ? reason : "add: " + StepRegistry.Snippet(st)).Append('\n');
                            verdict = "blocked";
                            reason = "undefined step: " + st.Text;
                            failedKind = StepKind.Given;
                            continue;
                        }
                        ScenarioContext.Kind = st.Kind;
                        var error = new Exception[1];
                        float t0 = Time.realtimeSinceStartup;
                        object result = null;
                        try { result = m.Binding.Method.Invoke(null, m.Args); }
                        catch (TargetInvocationException e) { error[0] = e.InnerException; }
                        if (error[0] == null && result is IEnumerator routine) yield return Pump(routine, error);
                        string took = (Time.realtimeSinceStartup - t0).ToString("0.0") + " s";
                        if (error[0] == null)
                        {
                            output.Append("STEP pass ").Append(st.Keyword).Append(' ').Append(st.Text).Append(" (").Append(took).Append(")\n");
                            continue;
                        }
                        failedKind = st.Kind;
                        bool check = error[0] is StepFailed;
                        string msg = check ? error[0].Message : error[0].GetType().Name + ": " + error[0].Message + " at " + FirstFrame(error[0]);
                        output.Append("STEP fail ").Append(st.Keyword).Append(' ').Append(st.Text).Append(" -- ").Append(msg).Append('\n');
                        verdict = st.Kind == StepKind.Given ? "blocked" : "fail";
                        reason = (st.Kind == StepKind.Given ? "setup failed: " : "") + st.Text + ": " + msg;
                    }
                }
            }
            finally
            {
                for (int i = ScenarioContext.Cleanups.Count - 1; i >= 0; i--)
                {
                    try { ScenarioContext.Cleanups[i](); }
                    catch (Exception e) { output.Append("  cleanup: ").Append(e.Message).Append('\n'); }
                }
                foreach (var kv in restore)
                {
                    try { ScenarioContext.Mod.SetOption(kv.Key, kv.Value); }
                    catch (Exception e) { output.Append("  restoring ").Append(kv.Key).Append(": ").Append(e.Message).Append('\n'); }
                }
                if (SpeedControlScreen.Instance != null && !Kit.Paused) Kit.Pause();
            }
            // A scenario may go to the main menu or start another colony (New colony screens): the next one expects the
            // launch's colony, so it is loaded again.
            bool left = Game.Instance == null || Game.Instance != colony || SpeedControlScreen.Instance == null;
            if (left || ScenarioContext.ReloadReason != null)
            {
                output.Append(left ? "  the scenario left the colony" : "  " + ScenarioContext.ReloadReason).Append(": loading the launch's save again\n");
                yield return Reload(output);
                if (Game.Instance == null || SpeedControlScreen.Instance == null)
                {
                    output.Append("VERDICT fail the launch's colony could not be loaded again\nRESULT FAIL 1/1 failed\n");
                    yield break;
                }
            }
            // Objects deleted by the cleanups go at the end of the frame: counted before that, they would be reported.
            yield return null;
            foreach (string leak in ColonyState.Compare(stateBefore, ColonyState.Take(ScenarioContext.Mod)))
                output.Append("LEAK ").Append(leak).Append('\n');
            List<string> fresh = LogSignatures.NewSince(logStart);
            foreach (string s in fresh) output.Append("LOGERR ").Append(s).Append('\n');
            if (fresh.Count > 0 && verdict == "pass" && !sc.Tags.Contains("allow-log-errors"))
            {
                verdict = "fail";
                reason = fresh.Count + " new error signature(s) in the log";
            }
            output.Append("VERDICT ").Append(verdict).Append(reason.Length > 0 ? " " + reason.Replace('\n', ' ') : "").Append('\n');
            output.Append(verdict == "pass" ? "RESULT PASS 1/1\n" : "RESULT FAIL 1/1 failed\n");
        }

        // restart:<a,b>: prints RESTART <id> for each that needs a restart to turn on. atload:<a>=1,<b>=0: writes them for the next
        // start and prints WAS <id>=<0|1>, the values they had.
        private static void AtLoad(string arg, StringBuilder output)
        {
            AcceptanceMod mod = FindMod();
            string[] items = arg.Substring(arg.IndexOf(':') + 1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (mod == null)
            {
                output.Append(arg.StartsWith("restart:") ? "" : "ERR the mod has no AcceptanceMod class\n");
                return;
            }
            try
            {
                if (arg.StartsWith("restart:"))
                {
                    foreach (string id in items.Where(mod.NeedsRestartToTurnOn)) output.Append("RESTART ").Append(id).Append('\n');
                    return;
                }
                var values = new Dictionary<string, bool>();
                if (items.Length == 1 && items[0].StartsWith("*="))
                    items = mod.OptionIds().Select(id => id + items[0].Substring(1)).ToArray();
                foreach (string item in items)
                {
                    string[] kv = item.Split('=');
                    output.Append("WAS ").Append(kv[0]).Append('=').Append(mod.GetOption(kv[0]) ? "1" : "0").Append('\n');
                    values[kv[0]] = kv[1] == "1";
                }
                mod.SetOptionsAtLoad(values);
                output.Append("ok\n");
            }
            catch (Exception e)
            {
                output.Append("ERR ").Append(e.Message).Append('\n');
            }
        }

        private static AcceptanceMod FindMod()
        {
            Type[] types;
            try { types = Asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
            Type t = types.FirstOrDefault(x => typeof(AcceptanceMod).IsAssignableFrom(x) && !x.IsAbstract);
            if (t == null) return null;
            try { return (AcceptanceMod)Activator.CreateInstance(t); }
            catch (Exception) { return null; }   // the mod is not loaded (a launch without it)
        }

        private static string FirstFrame(Exception e)
        {
            string st = e.StackTrace ?? "";
            string line = st.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
            return line.StartsWith("at ") ? line.Substring(3) : line;
        }

        /// <summary>
        /// Pumps a step's iterator and the iterators it yields, catching their exceptions into <paramref name="error"/>;
        /// Unity's own yield values (null, WaitForSeconds...) pass through to the probe.
        /// </summary>
        private static IEnumerator Pump(IEnumerator routine, Exception[] error)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(routine);
            while (stack.Count > 0)
            {
                IEnumerator top = stack.Peek();
                bool more;
                try { more = top.MoveNext(); }
                catch (Exception e)
                {
                    stack.Pop();
                    while (stack.Count > 0) { try { (stack.Pop() as IDisposable)?.Dispose(); } catch (Exception) { } }
                    error[0] = e;
                    yield break;
                }
                if (!more) { stack.Pop(); continue; }
                object y = top.Current;
                if (y is CustomYieldInstruction cy)
                {
                    while (cy.keepWaiting) yield return null;
                    continue;
                }
                if (y is IEnumerator nested) { stack.Push(nested); continue; }
                yield return y;
            }
        }
    }

    /// <summary>
    /// The colony's state outside the scenarios' labs, compared before and after each scenario: what one scenario left
    /// behind that the next would see. Game time, speed (each wait sets its own), needs and items on the floor are left out.
    /// </summary>
    public static class ColonyState
    {
        private static readonly FieldInfo PauseCount = typeof(SpeedControlScreen).GetField("pauseCount", BindingFlags.Instance | BindingFlags.NonPublic);

        public static SortedDictionary<string, string> Take(AcceptanceMod mod)
        {
            var s = new SortedDictionary<string, string>(StringComparer.Ordinal);
            if (Game.Instance == null) return s;
            string[] dupes = Components.LiveMinionIdentities.Items.Where(m => m != null).Select(m => m.GetProperName())
                .OrderBy(n => n, StringComparer.Ordinal).ToArray();
            s["Duplicants"] = dupes.Length + " (" + string.Join(", ", dupes) + ")";
            List<BuildingComplete> outside = Components.BuildingCompletes.Items.Where(b => b != null && !Lab.InAnyLab(Grid.PosToCell(b))).ToList();
            s["buildings outside the labs"] = outside.Count + " (" + string.Join(", ", outside.GroupBy(b => b.PrefabID().Name)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Take(4).Select(g => g.Key + " " + g.Count()).ToArray()) + ")";
            if (Research.Instance != null)
            {
                TechInstance active = Research.Instance.GetActiveResearch();
                s["research"] = Db.Get().Techs.resources.Count(t => t.IsComplete()) + " done, active " + (active?.tech?.Id ?? "none");
            }
            if (ScheduleManager.Instance != null)
                s["schedules"] = string.Join(" | ", ScheduleManager.Instance.GetSchedules().Select(sch => sch.name + ":" + string.Join(",", sch.GetBlocks().Select(b => b.GroupId).ToArray())).ToArray());
            s["sandbox"] = (SaveGame.Instance != null && SaveGame.Instance.sandboxEnabled) + "/" + Game.Instance.SandboxModeActive;
            // A screen left open takes the next scenarios' clicks and keys, and holds a pause.
            s["dialogs open"] = string.Join(", ", OniProbe.Ui.Dialogs().Select(d => d.Split('(')[0]).OrderBy(n => n, StringComparer.Ordinal).ToArray());
            if (SpeedControlScreen.Instance != null) s["pauses held"] = PauseCount.GetValue(SpeedControlScreen.Instance).ToString();
            if (mod != null)
            {
                try
                {
                    s["options on"] = string.Join(",", mod.OptionIds().Where(mod.GetOption).OrderBy(i => i, StringComparer.Ordinal).ToArray());
                    foreach (KeyValuePair<string, string> kv in mod.State()) s["mod: " + kv.Key] = kv.Value;
                }
                catch (Exception e) { s["mod"] = "state unreadable: " + e.Message; }
            }
            return s;
        }

        /// <summary>One line per difference: "what: before -> after".</summary>
        public static List<string> Compare(SortedDictionary<string, string> before, SortedDictionary<string, string> after)
        {
            var leaks = new List<string>();
            foreach (string k in before.Keys.Union(after.Keys).OrderBy(k => k, StringComparer.Ordinal))
            {
                string a, b;
                before.TryGetValue(k, out a);
                after.TryGetValue(k, out b);
                if (a != b) leaks.Add(k + ": " + (a ?? "none") + " -> " + (b ?? "none"));
            }
            return leaks;
        }
    }

    /// <summary>
    /// Error lines of Player.log reduced to a signature (numbers, paths, ids and addresses masked), so the same error
    /// reads the same in every run. The baseline is the log before the first scenario of the launch.
    /// </summary>
    public static class LogSignatures
    {
        private static readonly Regex ErrorLine = new Regex(@"\[ERROR\]|Exception\b|^\s*Error\b|\[Error\s*\]|LogError", RegexOptions.CultureInvariant);
        private static HashSet<string> baseline;

        public static string LogPath => Application.consoleLogPath;

        public static long Length()
        {
            try { return new FileInfo(LogPath).Length; } catch (Exception) { return 0; }
        }

        public static string Signature(string line)
        {
            string s = line.Trim();
            s = Regex.Replace(s, @"[A-Za-z]:[\\/][^\s:""']*|/[^\s:""']*/[^\s:""']*", "<path>");
            s = Regex.Replace(s, @"0x[0-9A-Fa-f]+", "<hex>");
            s = Regex.Replace(s, @"\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b", "<id>");
            s = Regex.Replace(s, @"\d+(\.\d+)?", "#");
            s = Regex.Replace(s, @"^\[[^\]]*#[^\]]*\]\s*", "");   // a time stamp in brackets
            return s.Length > 200 ? s.Substring(0, 200) : s;
        }

        private static List<string> ReadLines(long from, long to)
        {
            var lines = new List<string>();
            try
            {
                using (var fs = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (to < 0 || to > fs.Length) to = fs.Length;
                    if (from > to) from = 0;
                    fs.Seek(from, SeekOrigin.Begin);
                    var buf = new byte[to - from];
                    int n = 0;
                    while (n < buf.Length) { int k = fs.Read(buf, n, buf.Length - n); if (k <= 0) break; n += k; }
                    lines.AddRange(Encoding.UTF8.GetString(buf, 0, n).Split('\n'));
                }
            }
            catch (Exception) { }
            return lines;
        }

        private static IEnumerable<string> Errors(IEnumerable<string> lines) =>
            lines.Where(l => ErrorLine.IsMatch(l) && !l.Contains("[OniProbe]")).Select(Signature).Distinct();

        /// <summary>Signatures of error lines after <paramref name="from"/> that the launch's baseline does not have.</summary>
        public static List<string> NewSince(long from)
        {
            if (baseline == null) baseline = new HashSet<string>(Errors(ReadLines(0, from)));
            return Errors(ReadLines(from, -1)).Where(s => !baseline.Contains(s)).ToList();
        }

        /// <summary>Every error signature in the log so far.</summary>
        public static List<string> All() => Errors(ReadLines(0, -1)).ToList();
    }
}
