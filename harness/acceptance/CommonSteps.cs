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
            if (Game.Instance != null && !ReferenceEquals(AppDomain.CurrentDomain.GetData(UsedKey + ".game"), Game.Instance))
            {
                list.Clear();   // another colony (or the same one loaded again): its labs are in the save or gone
                AppDomain.CurrentDomain.SetData(UsedKey + ".game", Game.Instance);
            }
            return list;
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

        internal static void Forget() => World = -1;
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
            ScenarioContext.Objects["the " + Names.Plain(def.Name)] = go;
            ScenarioContext.OnCleanup(() => { if (go != null) Util.KDestroyGameObject(go); });
            yield return Kit.Frames(5);
        }

        [Given("a Duplicant in the lab")]
        public static IEnumerator ADuplicantInTheLab()
        {
            ScenarioContext.SetupOnly("moving a Duplicant");
            if (!Lab.Exists) throw new Exception("no lab: start the scenario with \"Given a lab\"");
            Vector3 centre = Grid.CellToPosCBC(Lab.Cell(Lab.W / 2, 1), Grid.SceneLayer.Move);
            MinionIdentity dupe = Kit.Dupes().Where(d => d.GetMyWorldId() == Lab.World)
                .OrderBy(d => (d.transform.position - centre).sqrMagnitude).FirstOrDefault();
            if (dupe == null) throw new Exception("no Duplicant on the lab's world");
            Vector3 home = dupe.transform.position;
            TestLab.FillDupe(dupe);
            dupe.transform.SetPosition(Grid.CellToPosCBC(Lab.Cell(Lab.W - 2, 1), Grid.SceneLayer.Move));
            ScenarioContext.Objects["the Duplicant"] = dupe.gameObject;
            ScenarioContext.OnCleanup(() => { if (dupe != null) dupe.transform.SetPosition(home); });
            yield return Kit.Frames(5);
        }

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
            ScenarioContext.Objects["the " + Names.Plain(def.Name)] = go;
            ScenarioContext.OnCleanup(() => { if (go != null) Util.KDestroyGameObject(go); });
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
        public static IEnumerator SaveAndLoad()
        {
            Kit.Pause();
            // New objects join the save list in their OnSpawn, a few frames after they appear: saved at once, they are lost.
            yield return Kit.Frames(10);
            string path = Path.Combine(Kit.SaveDir, "Acceptance.sav");
            string saved = SaveLoader.Instance.Save(path, false, false);
            // Loading while the file (or its preview) is still being written crashed the game: wait until neither grows.
            yield return Wait.Stable(() => Len(saved) + "/" + Len(Path.ChangeExtension(saved, ".png")), 30, 60f, "the save on disk");
            Expect.That(Len(saved) > 0, "the colony was not saved (" + saved + " is missing or empty)");
            Game old = Game.Instance;
            LoadScreen.DoLoad(saved);
            yield return Wait.Until(() => Game.Instance != null && Game.Instance != old && !Game.Instance.IsLoading()
                && SpeedControlScreen.Instance != null && GameClock.Instance != null && Kit.Dupes().Count > 0, 240f, "the colony to load again");
            yield return Kit.Frames(30);
            OniProbe.Ui.CloseDialogs();
            Kit.Pause();
            ScenarioContext.Objects.Clear();
            Lab.Forget();
            ScenarioContext.Note("saved and loaded " + Path.GetFileName(saved));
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
