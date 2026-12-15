// Steps every mod can use. The mod adds its own in its acceptance folder's steps (see ACCEPTANCE.md).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace OniTests.Acceptance
{
    /// <summary>The scenario's lab: a sealed, breathable room of its own, away from the colony's buildings.</summary>
    public static class Lab
    {
        public static int X0, Y0, W, H, World = -1;
        private static int nextSlot;
        // Labs of this launch: a new lab never overlaps an earlier one (the assembly is loaded again for each
        // scenario, so the list lives in the game's process through the probe's state).
        private const string UsedKey = "OniTests.Acceptance.Lab.used";

        public static bool Exists => World >= 0;

        /// <summary>The lab cell at lab-relative x, y (0, 0 is the bottom-left wall; the floor's first free row is y 1).</summary>
        public static int Cell(int x, int y) => Grid.XYToCell(X0 + x, Y0 + y);

        public static IEnumerator Make(int w, int h)
        {
            ScenarioContext.SetupOnly("carving a lab");
            GameObject pod = Kit.FindOne("Headquarters") ?? Kit.FindOne("HeadquartersComplete");
            int world = ClusterManager.Instance.activeWorldId;
            int px, py;
            if (pod != null) Grid.CellToXY(Grid.PosToCell(pod), out px, out py);
            else Grid.CellToXY(Kit.CameraCell(), out px, out py);
            WorldContainer wc = ClusterManager.Instance.GetWorld(world);
            List<int[]> used = Used();
            int[] spot = null;
            for (int ring = 1; ring < 12 && spot == null; ring++)
                for (int dy = -ring; dy <= ring && spot == null; dy++)
                    for (int dx = -ring; dx <= ring && spot == null; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring) continue;
                        int x0 = px + dx * (w + 2) - w / 2, y0 = py + dy * (h + 2);
                        if (Fits(wc, x0, y0, w, h, used)) spot = new[] { x0, y0 };
                    }
            if (spot == null) throw new Exception("no room for a " + w + "x" + h + " lab near the printing pod");
            X0 = spot[0]; Y0 = spot[1]; W = w; H = h; World = world; nextSlot = 1;
            used.Add(new[] { X0, Y0, w, h });
            var deleted = new int[1];
            yield return TestLab.Carve(X0, Y0, w, h, new[] { new[] { 1, 1, w - 2, h - 2 } }, deleted);
            ScenarioContext.Note("lab " + w + "x" + h + " at " + X0 + "," + Y0);
        }

        private static bool Fits(WorldContainer wc, int x0, int y0, int w, int h, List<int[]> used)
        {
            if (x0 < wc.WorldOffset.x + 2 || y0 < wc.WorldOffset.y + 2 || x0 + w > wc.WorldOffset.x + wc.WorldSize.x - 2 || y0 + h > wc.WorldOffset.y + wc.WorldSize.y - 2)
                return false;
            foreach (int[] u in used)
                if (x0 < u[0] + u[2] + 2 && u[0] < x0 + w + 2 && y0 < u[1] + u[3] + 2 && u[1] < y0 + h + 2) return false;
            for (int y = -1; y <= h; y++)
                for (int x = -1; x <= w; x++)
                {
                    int c = Grid.XYToCell(x0 + x, y0 + y);
                    if (!Grid.IsValidCell(c) || Grid.WorldIdx[c] != wc.id) return false;
                    if (Grid.Element[c].id == SimHashes.Unobtanium) return false;
                    if (Grid.Objects[c, (int)ObjectLayer.Building] != null || Grid.Objects[c, (int)ObjectLayer.FoundationTile] != null
                        || Grid.Objects[c, (int)ObjectLayer.Minion] != null || Grid.Objects[c, (int)ObjectLayer.Backwall] != null)
                        return false;
                }
            return true;
        }

        private static List<int[]> Used()
        {
            // AppDomain data outlives the assembly, which the probe loads again for every scenario.
            if (!(AppDomain.CurrentDomain.GetData(UsedKey) is List<int[]> list))
            {
                list = new List<int[]>();
                AppDomain.CurrentDomain.SetData(UsedKey, list);
            }
            return list;   // a save made in this launch and loaded keeps its labs; reloading the launch's save clears them
        }

        /// <summary>The next free spot on the floor for something <paramref name="width"/> wide: its origin cell.</summary>
        public static int NextFloorCell(int width)
        {
            if (!Exists) throw new Exception("no lab: start the scenario with \"Given a lab\"");
            int x = nextSlot + (width - 1) / 2;
            nextSlot += width + 1;
            if (nextSlot > W - 1) throw new Exception("the lab is full: make it wider (\"Given a lab of N by M cells\")");
            return Cell(x, 1);
        }

        /// <summary>Every lab of this launch is gone: the launch's save was loaded again.</summary>
        internal static void ForgetAll()
        {
            Used().Clear();
            World = -1;
        }

        /// <summary>True when the cell is inside one of this launch's labs, walls included.</summary>
        public static bool InAnyLab(int cell)
        {
            int x, y;
            Grid.CellToXY(cell, out x, out y);
            foreach (int[] u in Used())
                if (x >= u[0] && x < u[0] + u[2] && y >= u[1] && y < u[1] + u[3]) return true;
            return false;
        }
    }

    /// <summary>Duplicants for a scenario.</summary>
    public static class LabDupes
    {
        /// <summary>
        /// A new Duplicant at lab x on the floor, as the printing pod makes one but with no trait of its own (only its
        /// model's base trait, so a random trait cannot decide a scenario; "the Duplicant has the trait ..." adds one),
        /// random personality and attributes, the colony's default priorities, fed and rested, named <paramref name="name"/> in the scenario and
        /// deleted after it, as the sandbox's Destroy tool deletes one: no memory, relationship or stress from an earlier
        /// scenario. <paramref name="model"/>: a Duplicant model (GameTags.Minions.Models.Standard, .Bionic); null: Standard.
        /// </summary>
        public static IEnumerator New(string name, int x, Tag? model = null)
        {
            ScenarioContext.SetupOnly("printing a Duplicant");
            if (!Lab.Exists) throw new Exception("no lab: start the scenario with \"Given a lab\"");
            var stats = new MinionStartingStats(model ?? GameTags.Minions.Models.Standard, is_starter_minion: false);
            stats.Traits.RemoveRange(1, stats.Traits.Count - 1);   // [0] is the model's base trait
            GameObject prefab = Assets.GetPrefab(BaseMinionConfig.GetMinionIDForModel(stats.personality.model));
            GameObject go = Util.KInstantiate(prefab);
            go.name = prefab.name;
            Immigration.Instance.ApplyDefaultPersonalPriorities(go);
            go.transform.SetLocalPosition(Grid.CellToPosCBC(Lab.Cell(x, 1), Grid.SceneLayer.Move));
            go.SetActive(true);
            stats.Apply(go);
            ScenarioContext.Add(name, go);
            yield return Kit.Frames(5);
            TestLab.FillDupe(go.GetComponent<MinionIdentity>());
            ScenarioContext.Note(name + ": new Duplicant " + go.GetProperName());
        }

        /// <summary>
        /// One of the colony's own Duplicants, the nearest to the lab, moved in, fed and rested; moved back after. It keeps
        /// what it is (memories, relationships, stress): only for what needs a Duplicant with a past.
        /// </summary>
        public static IEnumerator Borrow(string name, int x)
        {
            ScenarioContext.SetupOnly("moving a Duplicant");
            if (!Lab.Exists) throw new Exception("no lab: start the scenario with \"Given a lab\"");
            Vector3 centre = Grid.CellToPosCBC(Lab.Cell(Lab.W / 2, 1), Grid.SceneLayer.Move);
            MinionIdentity dupe = Kit.Dupes().Where(d => d.GetMyWorldId() == Lab.World && !ScenarioContext.Objects.Values.Contains(d.gameObject))
                .OrderBy(d => (d.transform.position - centre).sqrMagnitude).FirstOrDefault();
            if (dupe == null) throw new Exception("no Duplicant on the lab's world");
            Vector3 home = dupe.transform.position;
            TestLab.FillDupe(dupe);
            dupe.transform.SetPosition(Grid.CellToPosCBC(Lab.Cell(x, 1), Grid.SceneLayer.Move));
            ScenarioContext.Objects[name] = dupe.gameObject;
            ScenarioContext.OnCleanup(() =>
            {
                GameObject current;   // after a save and load, the loaded copy
                if (ScenarioContext.Objects.TryGetValue(name, out current) && current != null) current.transform.SetPosition(home);
            });
            yield return Kit.Frames(5);
        }
    }

    public static class CommonSteps
    {
        // ---------------------------------------------------------------- the world

        [Given("a lab")]
        public static IEnumerator ALab() => Lab.Make(16, 7);

        [Given("a lab of {int} by {int} cells")]
        public static IEnumerator ALabOf(int w, int h) => Lab.Make(w, h);

        [Given("a finished {building} in the lab")]
        public static IEnumerator AFinishedBuilding(BuildingDef def)
        {
            ScenarioContext.SetupOnly("placing a finished building");
            int cell = Lab.NextFloorCell(def.WidthInCells);
            var log = new System.Text.StringBuilder();
            GameObject go = TestLab.Build(def.PrefabID, cell, log, "lab floor");
            if (go == null) throw new Exception("could not place " + Names.Plain(def.Name) + ": " + log.ToString().Trim());
            ScenarioContext.Add("the " + Names.Plain(def.Name), go);
            yield return Kit.Frames(5);
        }

        [Given("a Duplicant in the lab")]
        public static IEnumerator ADuplicantInTheLab() => LabDupes.New("the Duplicant", Lab.W - 2);

        [Given("a Bionic Duplicant in the lab")]
        public static IEnumerator ABionicDuplicantInTheLab()
        {
            if (!DlcManager.IsContentSubscribed(DlcManager.DLC3_ID)) throw new Exception("Bionic Duplicants need the Bionic Booster Pack");
            if (ScheduleManager.Instance != null && ScheduleManager.Instance.GetDefaultBionicSchedule() == null)
                ScenarioContext.ReloadAfter("the first Bionic Duplicant added the game's Default Bionic Schedule");
            return LabDupes.New("the Duplicant", Lab.W - 2, GameTags.Minions.Models.Bionic);
        }

        [Given("the Duplicant has the trait {string}")]
        public static void DuplicantHasTrait(string trait)
        {
            ScenarioContext.SetupOnly("giving a trait");
            Klei.AI.Trait t = Db.Get().traits.TryGet(trait)
                ?? Db.Get().traits.resources.FirstOrDefault(r => string.Equals(Names.Plain(r.Name), trait, StringComparison.OrdinalIgnoreCase))
                ?? throw new Exception("no trait " + trait + " (by id or by the name the game shows)");
            Klei.AI.Traits traits = ScenarioContext.Get("the Duplicant").GetComponent<Klei.AI.Traits>();
            if (!traits.HasTrait(t.Id)) traits.Add(t);
        }

        [Given("one of the colony's Duplicants in the lab")]
        public static IEnumerator AColonyDuplicantInTheLab() => LabDupes.Borrow("the Duplicant", Lab.W - 2);

        [Given("a block of {element} in the lab")]
        public static IEnumerator ABlock(Element element)
        {
            ScenarioContext.SetupOnly("placing a block of " + element.name);
            int cell = Lab.NextFloorCell(1);
            SimMessages.ReplaceAndDisplaceElement(cell, element.id, CellEventLogger.Instance.SandBoxTool, 1000f, 293f);
            ScenarioContext.Values["the block"] = cell;
            yield return Wait.Until(() => Grid.Element[cell].id == element.id, 10f, "the block of " + Names.Plain(element.name));
        }

        [Given("{float} kg of {element} inside the block")]
        public static IEnumerator OreInsideTheBlock(float kg, Element element)
        {
            ScenarioContext.SetupOnly("burying " + element.name);
            int cell = Block();
            GameObject go = element.substance.SpawnResource(Grid.CellToPosCCC(cell, Grid.SceneLayer.Ore), kg, 293f, byte.MaxValue, 0, prevent_merge: true);
            ScenarioContext.Objects["the " + Names.Plain(element.name)] = go;
            yield return Kit.Frames(3);
        }

        [Given("the colony has discovered {item}")]
        public static void Discovered(Tag item)
        {
            ScenarioContext.SetupOnly("discovering an item");
            DiscoveredResources.Instance.Discover(item);
            ScenarioContext.Note("discovered " + item.Name + " in " + DiscoveredResources.GetCategoryForEntity(Assets.GetPrefab(item).GetComponent<KPrefabID>()).Name);
        }

        [Given("sandbox mode is on with Instant Build")]
        public static void SandboxInstantBuild()
        {
            ScenarioContext.SetupOnly("turning sandbox mode on");
            bool enabled = SaveGame.Instance.sandboxEnabled, active = Game.Instance.SandboxModeActive;
            SandboxSettings settings = Expect.NotNull(SandboxToolParameterMenu.instance, "the sandbox tool menu").settings;
            bool instant = settings.InstantBuild;
            SaveGame.Instance.sandboxEnabled = true;
            Game.Instance.SandboxModeActive = true;
            settings.InstantBuild = true;
            ScenarioContext.OnCleanup(() =>
            {
                settings.InstantBuild = instant;
                Game.Instance.SandboxModeActive = active;
                SaveGame.Instance.sandboxEnabled = enabled;
            });
        }

        /// <summary>What the sandbox's Instant Build does when the player places a building: it is finished at once.</summary>
        [When("the player builds a {building} in the lab")]
        public static IEnumerator PlayerBuilds(BuildingDef def)
        {
            Expect.That(Game.Instance.SandboxModeActive && SandboxToolParameterMenu.instance != null && SandboxToolParameterMenu.instance.settings.InstantBuild,
                "sandbox mode with Instant Build is off: a player builds at once only there");
            int cell = Lab.NextFloorCell(def.WidthInCells);
            var log = new System.Text.StringBuilder();
            GameObject go = TestLab.Build(def.PrefabID, cell, log, "lab floor");
            Expect.That(go != null, "could not build " + Names.Plain(def.Name) + ": " + log.ToString().Trim());
            ScenarioContext.Add("the " + Names.Plain(def.Name), go);
            yield return Kit.Frames(5);
        }

        [When("the player digs the block")]
        public static IEnumerator PlayerDigs()
        {
            DigTool.Instance.OnDragTool(Block(), 0);
            yield return Kit.Frames(10);
        }

        [Then("the block is gone")]
        public static void BlockGone()
        {
            int cell = Block();
            Expect.That(!Grid.Solid[cell], "the block is still there: its cell holds " + Names.Plain(Grid.Element[cell].name));
        }

        [Then("the {element} lies in an open cell")]
        public static void LiesInOpenCell(Element element)
        {
            GameObject go = ScenarioContext.Get("the " + Names.Plain(element.name));
            int cell = Grid.PosToCell(go);
            Expect.That(!Grid.Solid[cell], "the " + Names.Plain(element.name) + " is inside " + Names.Plain(Grid.Element[cell].name));
        }

        [Then("the {building} accepts {item}")]
        public static void Accepts(BuildingDef def, Tag item)
        {
            TreeFilterable f = Filter(def);
            Expect.That(f.AcceptedTags.Contains(item), "the " + Names.Plain(def.Name) + " does not accept " + item.ProperNameStripLink() + "; it accepts " + Accepted(f));
        }

        [Then("the {building} does not accept {item}")]
        public static void DoesNotAccept(BuildingDef def, Tag item)
        {
            TreeFilterable f = Filter(def);
            Expect.That(!f.AcceptedTags.Contains(item), "the " + Names.Plain(def.Name) + " accepts " + item.ProperNameStripLink() + "; it accepts " + Accepted(f));
        }

        private static string Accepted(TreeFilterable f) =>
            f.AcceptedTags.Count == 0 ? "nothing" : string.Join(", ", f.AcceptedTags.Select(t => t.ProperNameStripLink() + " (" + t.Name + ")").ToArray());

        private static TreeFilterable Filter(BuildingDef def) =>
            Expect.NotNull(ScenarioContext.Get("the " + Names.Plain(def.Name)).GetComponent<TreeFilterable>(), "a filter on the " + Names.Plain(def.Name));

        private static int Block() =>
            ScenarioContext.Values.TryGetValue("the block", out object c) ? (int)c : throw new Exception("no block: \"Given a block of <element> in the lab\" first");

        // ---------------------------------------------------------------- the mod's options

        [Given("every option is on")]
        public static void EveryOptionOn()
        {
            AcceptanceMod mod = ScenarioContext.Mod ?? throw new Exception("the mod has no AcceptanceMod class");
            var before = mod.OptionIds().ToDictionary(id => id, mod.GetOption);
            ScenarioContext.OnCleanup(() => { foreach (var kv in before) mod.SetOption(kv.Key, kv.Value); });
            foreach (string id in before.Keys) mod.SetOption(id, true);
            ScenarioContext.Note(before.Count + " options on");
        }

        [When("every option is turned off and on again")]
        public static IEnumerator EveryOptionOffAndOn()
        {
            AcceptanceMod mod = ScenarioContext.Mod ?? throw new Exception("the mod has no AcceptanceMod class");
            var before = mod.OptionIds().ToDictionary(id => id, mod.GetOption);
            ScenarioContext.OnCleanup(() => { foreach (var kv in before) mod.SetOption(kv.Key, kv.Value); });
            var bad = new List<string>();
            int n = 0;
            foreach (string id in before.Keys.Where(k => before[k] && !mod.NeedsRestart(k)).ToList())
            {
                long start = LogSignatures.Length();
                string err = null;
                Progress("turning " + id + " off and on again");
                try { mod.SetOption(id, false); } catch (Exception e) { err = "turning it off: " + e.Message; }
                yield return Wait.GameTime(2f);
                try { mod.SetOption(id, true); } catch (Exception e) { err = (err == null ? "" : err + "; ") + "turning it on: " + e.Message; }
                yield return Wait.GameTime(2f);
                List<string> fresh = LogSignatures.NewSince(start);
                if (err != null || fresh.Count > 0) bad.Add(id + ": " + (err ?? fresh[0]));
                n++;
            }
            ScenarioContext.Values["options that logged an error"] = bad;
            ScenarioContext.Note(n + " options turned off and on again");
        }

        /// <summary>
        /// The step's progress in acceptance-progress.txt beside Player.log, written through at once: a native crash loses
        /// the log's last lines, not this file.
        /// </summary>
        private static void Progress(string line)
        {
            try { File.WriteAllText(Path.Combine(Path.GetDirectoryName(LogSignatures.LogPath), "acceptance-progress.txt"), line + "\n"); }
            catch (Exception) { }
        }

        [Then("no option logged an error doing so")]
        public static void NoOptionLoggedAnError()
        {
            var bad = ScenarioContext.Values.TryGetValue("options that logged an error", out object v) ? (List<string>)v
                : throw new Exception("no option was turned off and on: \"When every option is turned off and on again\" first");
            Expect.That(bad.Count == 0, bad.Count + " option(s) logged an error: " + string.Join(" | ", bad.ToArray()));
        }

        [Given("the option {string} is on/off")]
        public static void TheOption(string id) =>
            throw new Exception("use the tag @option:" + id + " on the scenario or feature: the control run turns it off");

        // ---------------------------------------------------------------- time

        [When("{float} second(s) of game time pass(es)")]
        public static IEnumerator GameSeconds(float s) => Wait.GameTime(s);

        [When("{int} cycle(s) pass(es)")]
        public static IEnumerator Cycles(int n) => Wait.GameTime(n * 600f);

        // ---------------------------------------------------------------- saving and loading

        [When("the colony is saved and loaded again")]
        public static IEnumerator SaveAndLoad() => SaveAndLoadAs("Acceptance");

        /// <summary>Saves as &lt;name&gt;.sav in the test saves, which a later launch may load (@save:&lt;name&gt;.sav).</summary>
        [When("the colony is saved as {string} and loaded again")]
        public static IEnumerator SaveAndLoadAs(string name)
        {
            Kit.Pause();
            // New objects join the save list in their OnSpawn, a few frames after they appear: saved at once, they are lost.
            yield return Kit.Frames(10);
            string path = Path.Combine(Kit.SaveDir, name + ".sav");
            string saved = SaveLoader.Instance.Save(path, false, false);
            // Loading while the file (or its preview) is still being written crashed the game: wait until neither grows.
            yield return Wait.Stable(() => Len(saved) + "/" + Len(Path.ChangeExtension(saved, ".png")), 30, 60f, "the save on disk");
            Expect.That(Len(saved) > 0, "the colony was not saved (" + saved + " is missing or empty)");
            // What the scenario named, to find again in the loaded colony: Duplicants by name, the rest by kind and cell.
            var named = ScenarioContext.Objects.Where(kv => kv.Value != null).Select(kv => new KeyValuePair<string, Again>(kv.Key, new Again(kv.Value))).ToList();
            Game old = Game.Instance;
            LoadScreen.DoLoad(saved);
            yield return Wait.Until(() => Game.Instance != null && Game.Instance != old && !Game.Instance.IsLoading()
                && SpeedControlScreen.Instance != null && GameClock.Instance != null && Kit.Dupes().Count > 0, 240f, "the colony to load again");
            yield return Kit.Frames(30);
            OniProbe.Ui.CloseDialogs();
            Kit.Pause();
            Runner.CompactMemory();
            ScenarioContext.Objects.Clear();
            var lost = new List<string>();
            foreach (KeyValuePair<string, Again> kv in named)
            {
                GameObject found = kv.Value.Find();
                if (found != null) ScenarioContext.Objects[kv.Key] = found;
                else lost.Add(kv.Key);
            }
            ScenarioContext.Note("saved and loaded " + Path.GetFileName(saved) + (lost.Count > 0 ? "; not found again: " + string.Join(", ", lost.ToArray()) : ""));
        }

        /// <summary>An object noted before a save, to find its copy after the load.</summary>
        private sealed class Again
        {
            private readonly Tag prefab;
            private readonly int cell;
            private readonly string dupeName;

            public Again(GameObject go)
            {
                KPrefabID id = go.GetComponent<KPrefabID>();
                prefab = id != null ? id.PrefabTag : Tag.Invalid;
                cell = Grid.PosToCell(go);
                MinionIdentity m = go.GetComponent<MinionIdentity>();
                dupeName = m != null ? m.GetProperName() : null;
            }

            public GameObject Find()
            {
                if (dupeName != null)
                {
                    // A new Duplicant may share its name with one of the colony's: the one nearest to where it was.
                    Vector3 at = Grid.CellToPos(cell);
                    MinionIdentity m = Components.LiveMinionIdentities.Items.Where(d => d != null && d.GetProperName() == dupeName)
                        .OrderBy(d => (d.transform.position - at).sqrMagnitude).FirstOrDefault();
                    return m != null ? m.gameObject : null;
                }
                foreach (KPrefabID k in UnityEngine.Object.FindObjectsOfType<KPrefabID>())
                    if (k.PrefabTag == prefab && Grid.PosToCell(k.gameObject) == cell) return k.gameObject;
                return null;
            }
        }

        private static long Len(string p)
        {
            try { return File.Exists(p) ? new FileInfo(p).Length : 0; } catch (Exception) { return 0; }
        }

        // ---------------------------------------------------------------- health

        [Then("no feature is broken")]
        public static void NoFeatureBroken()
        {
            string list = OniProbe.Driver.Features();
            Expect.That(!list.StartsWith("ERR"), list);
            var broken = list.Split('\n').Where(l => l.Contains("broken=True")).Select(l => l.Split(' ')[0]).ToList();
            ScenarioContext.Note(list.Split('\n')[0]);
            Expect.That(broken.Count == 0, "broken: " + string.Join(", ", broken.ToArray()));
        }

        [Then("the log has no errors")]
        public static void LogHasNoErrors()
        {
            List<string> all = LogSignatures.All();
            Expect.That(all.Count == 0, all.Count + " error signature(s) in the log since the game started: " + string.Join(" | ", all.Take(5).ToArray()));
        }

        [Then("every Duplicant is alive")]
        public static void DuplicantsAlive()
        {
            int dead = Components.LiveMinionIdentities.Items.Count(m => m == null || m.HasTag(GameTags.Dead));
            Expect.Equal(0, dead, "dead Duplicants");
            Expect.That(Kit.Dupes().Count > 0, "the colony has no Duplicants");
        }
    }
}
