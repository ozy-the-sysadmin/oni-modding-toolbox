// Lab helpers compiled into every test (TestBuild.csproj), beside TestKit.cs. Call them through
// `using static OniTests.TestLab;`; a test keeps only what depends on its own lab (origin, layout, object keys).
// TestLab is partial: a mod adds its own helpers (setting one of its options, for instance) in a testKit file.
//   OniTests.TestLab.Load <name>   in-session load of a save from the test save folder (pause first)
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Klei.AI;
using UnityEngine;

namespace OniTests
{
    public static partial class TestLab
    {
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static float F(string s) => float.Parse(s, Inv);

        public static string K(float v) => v.ToString("0.###", Inv);

        /// <summary>"x,y" of a cell relative to a lab origin.</summary>
        public static string XY(int cell, int originX, int originY)
        {
            if (!Grid.IsValidCell(cell)) return "-";
            Grid.CellToXY(cell, out int x, out int y);
            return (x - originX) + "," + (y - originY);
        }

        /// <summary>Entry point: loads &lt;test saves&gt;\&lt;arg&gt;.sav in this session (LoadScreen.DoLoad). The game must be paused.</summary>
        public static string Load(string arg)
        {
            string path = Kit.SaveDir + arg + ".sav";
            if (!File.Exists(path)) return "ERR no " + path + "\nRESULT FAIL";
            if (!SpeedControlScreen.Instance.IsPaused) return "ERR pause first\nRESULT FAIL";
            LoadScreen.DoLoad(path);
            return "loading " + path + "\nRESULT PASS 1/1";
        }

        /// <summary>Runs the game for <paramref name="gameSec"/> game seconds (at most 280 s real), then pauses.</summary>
        public static IEnumerator RunFor(float gameSec, int speed = 2, System.Action each = null)
        {
            SpeedControlScreen.Instance.SetSpeed(speed);
            Kit.Unpause();
            float t0 = GameClock.Instance.GetTime(), deadline = Time.realtimeSinceStartup + 280f;
            while (GameClock.Instance.GetTime() - t0 < gameSec && Time.realtimeSinceStartup < deadline) { each?.Invoke(); yield return null; }
            Kit.Pause();
        }

        /// <summary>Runs the game until <paramref name="cond"/> holds (ok[0] = true) or <paramref name="maxGame"/> game seconds pass, then pauses.</summary>
        public static IEnumerator RunUntil(Func<bool> cond, float maxGame, bool[] ok, System.Action each = null, int speed = 2)
        {
            SpeedControlScreen.Instance.SetSpeed(speed);
            Kit.Unpause();
            float t0 = GameClock.Instance.GetTime(), deadline = Time.realtimeSinceStartup + 280f;
            ok[0] = false;
            while (true)
            {
                each?.Invoke();
                if (cond()) { ok[0] = true; break; }
                if (GameClock.Instance.GetTime() - t0 > maxGame || Time.realtimeSinceStartup > deadline) break;
                yield return null;
            }
            Kit.Pause();
        }

        public static void Fill(AmountInstance a, bool max) { if (a != null) a.SetValue(max ? a.GetMax() : 0f); }

        /// <summary>Full calories, stamina and oil; empty bladder, stress and gunk.</summary>
        public static void FillDupe(MinionIdentity m)
        {
            if (m == null) return;
            Fill(Db.Get().Amounts.Calories.Lookup(m), true);
            Fill(Db.Get().Amounts.Stamina.Lookup(m), true);
            Fill(Db.Get().Amounts.Bladder.Lookup(m), false);
            Fill(Db.Get().Amounts.Stress.Lookup(m), false);
            Fill(Db.Get().Amounts.BionicOil.Lookup(m), true);
            Fill(Db.Get().Amounts.BionicGunk.Lookup(m), false);
        }

        /// <summary>
        /// A finished building with its def's default materials, Polypropylene instead of Visco-Gel (solid only below
        /// -30 C). Appends "built id at where" to <paramref name="o"/>, and the reason when the place is not valid.
        /// </summary>
        public static GameObject Build(string id, int cell, StringBuilder o, string where, Orientation orient = Orientation.Neutral)
        {
            BuildingDef def = Assets.GetBuildingDef(id);
            if (!def.IsValidPlaceLocation(null, cell, orient, out string why) && o != null)
                o.Append("  (placement check for ").Append(id).Append(" at ").Append(where).Append(": ").Append(why).Append(")\n");
            Tag[] mats = def.DefaultElements().ToArray();
            for (int i = 0; i < mats.Length; i++) if (mats[i] == SimHashes.SolidViscoGel.CreateTag()) mats[i] = SimHashes.Polypropylene.CreateTag();
            GameObject go = def.Build(cell, orient, null, mats, 293.15f, playsound: false, timeBuilt: GameClock.Instance.GetTime());
            if (o != null) o.Append("  built ").Append(id).Append(go == null ? " FAILED" : " at " + where).Append('\n');
            return go;
        }

        public static GameObject Spawn(string id, int cell, Grid.SceneLayer layer = Grid.SceneLayer.Ore)
        {
            GameObject go = GameUtil.KInstantiate(Assets.GetPrefab(new Tag(id)), Grid.CellToPosCBC(cell, layer), layer);
            go.SetActive(true);
            return go;
        }

        public static GameObject SpawnKg(SimHashes el, int cell, float kg) =>
            ElementLoader.FindElementByHash(el).substance.SpawnResource(Grid.CellToPosCCC(cell, Grid.SceneLayer.Ore), kg, 293f, byte.MaxValue, 0, prevent_merge: true);

        /// <summary>
        /// Carves a sealed lab of <paramref name="w"/> x <paramref name="h"/> cells at <paramref name="x0"/>,<paramref name="y0"/>:
        /// solid <paramref name="wall"/> (<paramref name="ring"/> on the outer ring when given), 1.2 kg of oxygen in each
        /// interior (lab-relative x0, y0, x1, y1, inclusive), revealed with a 3-cell margin, loose items inside deleted
        /// (count in deleted[0]). With <paramref name="backwalls"/>, then a backwall behind every interior cell, unless
        /// <paramref name="skipBackwall"/> says so, and fresh air (<paramref name="airKg"/>): a lab in a Space zone vents its
        /// air otherwise. Runs the game a moment after each phase.
        /// </summary>
        public static IEnumerator Carve(int x0, int y0, int w, int h, int[][] interiors, int[] deleted, SimHashes wall = SimHashes.Granite,
            SimHashes? ring = null, bool backwalls = true, float airKg = 1.2f, Func<int, int, bool> skipBackwall = null)
        {
            Func<int, int, int> at = (x, y) => Grid.XYToCell(x0 + x, y0 + y);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                    SimMessages.ReplaceAndDisplaceElement(at(x, y), edge && ring.HasValue ? ring.Value : wall, CellEventLogger.Instance.SandBoxTool, 1000f, 293f);
                }
            foreach (int[] a in interiors)
                for (int y = a[1]; y <= a[3]; y++)
                    for (int x = a[0]; x <= a[2]; x++)
                        SimMessages.ReplaceAndDisplaceElement(at(x, y), SimHashes.Oxygen, CellEventLogger.Instance.SandBoxTool, 1.2f, 293f);
            for (int y = -3; y < h + 3; y++)
                for (int x = -3; x < w + 3; x++)
                    if (Grid.IsValidCell(at(x, y))) Grid.Reveal(at(x, y));
            deleted[0] = 0;
            foreach (Pickupable pk in Components.Pickupables.Items.ToList())
            {
                if (pk == null || pk.storage != null || pk.GetComponent<MinionIdentity>() != null) continue;
                Grid.CellToXY(Grid.PosToCell(pk), out int px, out int py);
                if (px >= x0 && px < x0 + w && py >= y0 && py < y0 + h) { Util.KDestroyGameObject(pk.gameObject); deleted[0]++; }
            }
            yield return RunFor(1.5f);
            if (!backwalls) yield break;
            BuildingDef backwall = Assets.GetBuildingDef("ExteriorWall");
            Tag[] mats = backwall.DefaultElements().ToArray();
            foreach (int[] a in interiors)
                for (int y = a[1]; y <= a[3]; y++)
                    for (int x = a[0]; x <= a[2]; x++)
                    {
                        int c = at(x, y);
                        if ((skipBackwall == null || !skipBackwall(x, y)) && Grid.Objects[c, (int)ObjectLayer.Backwall] == null)
                            backwall.Build(c, Orientation.Neutral, null, mats, 293.15f, playsound: false, timeBuilt: GameClock.Instance.GetTime());
                        if (!Grid.Solid[c]) SimMessages.ReplaceElement(c, SimHashes.Oxygen, CellEventLogger.Instance.SandBoxTool, airKg, 293f);
                    }
            yield return RunFor(1f);
        }
    }
}
