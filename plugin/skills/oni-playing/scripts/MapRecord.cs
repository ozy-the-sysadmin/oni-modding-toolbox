using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace OniTests
{
    /// <summary>
    /// The map as text grids, one character per cell, with coordinates: made to be read by an agent that plans. Reads
    /// only; what the fog hides shows as '?'. Arguments:
    ///   overview [blocks]              the active world, one character per block of cells (default 4 x 4)
    ///   area x,y,w,h [layer ...]       layers: ground temp gas pressure liquid gaspipe wire signal rail; default ground.
    ///                                  What changed since the last record of the same area and layer is listed under it
    ///   list x,y,w,h                   buildings and sites there: id, cell, state, where their pipes and wires connect
    ///   def BuildingId ...             what a plan needs to know: cells covered, ports, materials and mass, limits, research
    ///   near Element                   single cells of it that can be dug from where people walk, as lines for a plan
    ///   find text                      building ids whose name or id holds the text
    /// </summary>
    public static class MapRecord
    {
        private const string Symbols = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

        /// <summary>The letter each thing got first, kept in a file so that two maps can be compared.</summary>
        private static Dictionary<string, char> s_symbols;

        private const string Lines = "+╴╶─╵┘└┴╷┐┌┬│┤├┼";

        public static string Run(string arg)
        {
            string[] w = (arg ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            switch (w.Length == 0 ? "overview" : w[0])
            {
                case "overview": return Overview(w.Length > 1 ? int.Parse(w[1]) : 4);
                case "area":
                    return string.Join("\n", (w.Length > 2 ? w.Skip(2) : new[] { "ground" }).Select(layer => Area(Rect(w[1]), layer)));
                case "list": return List(Rect(w[1]));
                case "near": return Near(w[1]);
                case "def": return string.Join("\n", w.Skip(1).Select(Def));
                case "find":
                    return string.Join("\n", Assets.BuildingDefs.Where(d => !d.Deprecated && d.ShowInBuildMenu
                            && (d.PrefabID + " " + Plain(d.Name)).IndexOf(arg.Substring(5), StringComparison.OrdinalIgnoreCase) >= 0)
                        .Select(d => $"{d.PrefabID} ({Plain(d.Name)}) {(Unlocked(d) ? "" : "not researched")}"));
                default: return "unknown: " + w[0];
            }
        }

        /// <summary>Single cells of an element that can be dug from where people walk, leaving floors, buildings, plants and liquids alone: as lines for a plan.</summary>
        private static string Near(string element)
        {
            int width = Grid.WidthInCells;
            MinionGroupProber reach = MinionGroupProber.Get();
            bool Free(int c) => Grid.Solid[c] && !Grid.Foundation[c] && Grid.Objects[c, (int)ObjectLayer.Building] == null
                && Grid.Objects[c + width, (int)ObjectLayer.Building] == null && Grid.Objects[c + width, (int)ObjectLayer.Plants] == null;
            bool Beside(int c) => Enumerable.Range(-2, 5).SelectMany(d => new[] { Grid.OffsetCell(c, d, 0), Grid.OffsetCell(c, 0, d) }).Any(n => Grid.IsValidCell(n) && !Grid.Solid[n] && reach.IsReachable(n));
            List<int> cells = Enumerable.Range(0, Grid.CellCount).Where(c => Grid.WorldIdx[c] == ClusterManager.Instance.activeWorldId && Grid.IsVisible(c)
                && string.Equals(Grid.Element[c].id.ToString(), element, StringComparison.OrdinalIgnoreCase) && Grid.IsValidCell(c + width) && Grid.IsValidCell(c - width)
                && Free(c) && Beside(c) && !new[] { c - 1, c + 1, c + width }.Any(n => Grid.Element[n].IsLiquid)).ToList();
            return $"{cells.Count} cells, about {cells.Sum(c => Grid.Mass[c]) / 2000f:0.#} t once dug\n" + string.Join("\n", cells.Select(c => $"dig {c % width},{c / width},1,1"));
        }

        private static string Plain(string text) => STRINGS.UI.StripLinkFormatting(text);

        private static bool Unlocked(BuildingDef def) =>
            Db.Get().TechItems.TryGet(def.PrefabID) is not TechItem item || item.IsComplete();

        private static RectInt Rect(string text)
        {
            int[] n = text.Split(',').Select(int.Parse).ToArray();
            return new RectInt(n[0], n[1], Math.Min(n[2], 160), Math.Min(n[3], 120));
        }

        private static bool Seen(int x, int y, out int cell)
        {
            cell = x < 0 || y < 0 || x >= Grid.WidthInCells || y >= Grid.HeightInCells ? -1 : Grid.XYToCell(x, y);
            return cell >= 0 && Grid.IsVisible(cell) && Grid.WorldIdx[cell] != byte.MaxValue;
        }

        private static GameObject Building(int cell) =>
            Grid.Objects[cell, (int)ObjectLayer.Building] ?? Grid.Objects[cell, (int)ObjectLayer.FoundationTile] ?? Grid.Objects[cell, (int)ObjectLayer.LadderTile];

        private static string Ground(int cell)
        {
            GameObject building = Building(cell);
            if (building != null && Grid.Solid[cell] && !Grid.Foundation[cell] && building.GetComponent<Constructable>() == null)
                return "[" + Plain(building.GetProperName()) + "] BURIED in " + Plain(Grid.Element[cell].name);
            if (building != null)
                return (building.GetComponent<Constructable>() != null ? "{" : "[") + Plain(building.GetProperName()) + (building.GetComponent<Constructable>() != null ? "} ordered" : "]");
            GameObject plant = Grid.Objects[cell, (int)ObjectLayer.Plants];
            if (plant != null)
                return "plant " + Plain(plant.GetProperName());
            Element element = Grid.Element[cell];
            return element.IsGas || element.IsVacuum ? null : Plain(element.name) + (element.IsLiquid ? " (liquid)" : "");
        }

        private static string Overview(int block)
        {
            WorldContainer world = ClusterManager.Instance.activeWorld;
            Dictionary<string, char> legend = new Dictionary<string, char>();
            Dictionary<string, int> count = new Dictionary<string, int>();
            StringBuilder map = new StringBuilder();
            int x0 = (int)world.minimumBounds.x, y0 = (int)world.minimumBounds.y;
            int left = int.MaxValue, right = 0;
            for (int i = 0; i < world.Width * world.Height; i++)
                if (Seen(x0 + i % world.Width, y0 + i / world.Width, out int _))
                {
                    left = Math.Min(left, i % world.Width);
                    right = Math.Max(right, i % world.Width);
                }
            int end = x0 + right + 1;
            x0 += left / block * block;
            for (int y = y0 + (world.Height / block - 1) * block; y >= y0; y -= block)
            {
                if (!Enumerable.Range(0, (end - x0) * block).Any(i => Seen(x0 + i / block, y + i % block, out int _)))
                    continue;
                map.Append($"{y,4} ");
                for (int x = x0; x < end; x += block)
                {
                    Dictionary<string, int> here = new Dictionary<string, int>();
                    for (int i = 0; i < block * block; i++)
                        if (Seen(x + i % block, y + i / block, out int cell))
                        {
                            GameObject building = Building(cell);
                            string name = building != null ? "[buildings]" : Ground(cell) ?? ".";
                            here[name] = (here.TryGetValue(name, out int n) ? n : 0) + (building != null ? 2 : 1);
                        }
                    string most = here.Count == 0 ? "?" : here.OrderByDescending(p => p.Value).First().Key;
                    if (most.Length == 1)
                        map.Append(most);
                    else
                    {
                        count[most] = (count.TryGetValue(most, out int n) ? n : 0) + 1;
                        map.Append(Symbol(legend, most));
                    }
                }
                map.Append('\n');
            }
            map.Append($"left column x={x0}; each character is the most common thing in {block} x {block} cells; . gas or vacuum, ? not seen\n");
            foreach (KeyValuePair<string, char> entry in legend)
                map.Append($"{entry.Value} {entry.Key}\n");
            Grid.CellToXY(Grid.PosToCell(Kit.Dupes()[0]), out int dx, out int dy);
            map.Append($"first Duplicant at {dx},{dy}\n");
            return map.ToString();
        }

        private static char Symbol(Dictionary<string, char> legend, string name)
        {
            if (legend.TryGetValue(name, out char symbol))
                return symbol;
            string file = Path.Combine(Kit.StateDir, "map-symbols.txt");
            if (s_symbols == null)
                s_symbols = File.Exists(file) ? File.ReadAllLines(file).Where(l => l.Length > 2).GroupBy(l => l.Substring(2)).ToDictionary(g => g.Key, g => g.First()[0]) : new Dictionary<string, char>();
            if (!s_symbols.TryGetValue(name, out symbol) || legend.ContainsValue(symbol))
            {
                // Its own letter if free, then any free one, then one this map does not show.
                char[] wanted = name.Where(char.IsLetter).Take(1).SelectMany(c => new[] { char.ToUpperInvariant(c), char.ToLowerInvariant(c) }).Concat(Symbols).Where(c => Symbols.IndexOf(c) >= 0 && !legend.ContainsValue(c)).ToArray();
                symbol = wanted.Where(c => !s_symbols.ContainsValue(c)).Concat(wanted).DefaultIfEmpty('*').First();
                if (!s_symbols.ContainsKey(name))
                {
                    s_symbols[name] = symbol;
                    File.AppendAllText(file, symbol + " " + name + "\n");
                }
            }
            return legend[name] = symbol;
        }

        private static string Area(RectInt r, string layer)
        {
            Dictionary<string, char> legend = new Dictionary<string, char>();
            List<string> cells = new List<string>();
            StringBuilder map = new StringBuilder($"--- {layer}\n");
            char[] tens = new string(' ', r.width + 4).ToCharArray();
            for (int i = 0; i < r.width; i++)
                if ((r.x + i) % 10 == 0)
                    (r.x + i).ToString().CopyTo(0, tens, i, (r.x + i).ToString().Length);
            map.Append("     ").Append(new string(tens).TrimEnd()).Append("\n     ").Append(string.Concat(Enumerable.Range(0, r.width).Select(i => (r.x + i) % 10))).Append('\n');
            for (int y = r.yMax - 1; y >= r.y; y--)
            {
                map.Append($"{y,4} ");
                for (int x = r.x; x < r.xMax; x++)
                {
                    string what = null;
                    char symbol = '?';
                    if (Seen(x, y, out int cell))
                        symbol = Cell(cell, layer, legend, out what);
                    cells.Add(what ?? symbol.ToString());
                    map.Append(symbol);
                }
                map.Append('\n');
            }
            map.Append(Key(layer));
            foreach (KeyValuePair<string, char> entry in legend)
                map.Append($"{entry.Value} {entry.Key}\n");
            return map.Append(Changes(r, layer, cells)).ToString();
        }

        private static string Key(string layer)
        {
            switch (layer)
            {
                case "ground": return ". gas, _ vacuum, ? not seen\n";
                case "temp": return "tens of °C: 0-9 is 0 to 99, a is -1 to -10, b -11 to -20 ..., + is 100 and more, _ vacuum\n";
                case "gas": return "# solid, ~ liquid, _ vacuum\n";
                case "pressure": return "gas in the cell: 0 under 50 g (no breathing), 1 under 500 g, 2 under 1 kg, 3 under 1.8 kg, 4 under 5 kg, 5 more; # solid, ~ liquid\n";
                default: return "lines show how pieces join; o a piece only ordered; I input port, O output port, B both; . nothing\n";
            }
        }

        private static char Cell(int cell, string layer, Dictionary<string, char> legend, out string what)
        {
            what = null;
            Element element = Grid.Element[cell];
            switch (layer)
            {
                case "ground":
                    what = Ground(cell);
                    return what != null ? Symbol(legend, what) : element.IsVacuum ? '_' : '.';
                case "temp":
                    if (element.IsVacuum) return '_';
                    int t = Mathf.RoundToInt(Grid.Temperature[cell] - 273.15f);
                    return t >= 100 ? '+' : t >= 0 ? (char)('0' + t / 10) : (char)('a' + Math.Min(25, (-t - 1) / 10));
                case "gas":
                    if (element.IsSolid) return '#';
                    if (element.IsLiquid) return '~';
                    if (element.IsVacuum) return '_';
                    what = Plain(element.name);
                    return Symbol(legend, what);
                case "pressure":
                    if (element.IsSolid) return '#';
                    if (element.IsLiquid) return '~';
                    float kg = Grid.Mass[cell];
                    return kg < 0.05f ? '0' : kg < 0.5f ? '1' : kg < 1f ? '2' : kg < 1.8f ? '3' : kg < 5f ? '4' : '5';
            }
            ObjectLayer pieces = layer == "liquid" ? ObjectLayer.LiquidConduit : layer == "gaspipe" ? ObjectLayer.GasConduit
                : layer == "wire" ? ObjectLayer.Wire : layer == "signal" ? ObjectLayer.LogicWire : ObjectLayer.SolidConduit;
            GameObject piece = Grid.Objects[cell, (int)pieces];
            if (piece != null)
            {
                KAnimGraphTileVisualizer joins = piece.GetComponent<KAnimGraphTileVisualizer>();
                if (piece.GetComponent<Constructable>() != null) return 'o';
                return joins == null ? '=' : Lines[(int)joins.Connections & 15];
            }
            GameObject building = Grid.Objects[cell, (int)ObjectLayer.Building];
            if (building == null)
                return '.';
            bool input = false, output = false;
            foreach ((string kind, bool isInput, int at) in Ports(building))
                if (at == cell && kind == layer)
                {
                    input |= isInput;
                    output |= !isInput;
                }
            return input && output ? 'B' : input ? 'I' : output ? 'O' : '.';
        }

        private static IEnumerable<(string kind, bool input, int cell)> Ports(GameObject go)
        {
            Building building = go.GetComponent<Building>();
            BuildingDef def = building == null ? null : building.Def;
            if (def == null)
                yield break;
            int origin = Grid.PosToCell(go);
            int At(CellOffset o) => Grid.OffsetCell(origin, Rotatable.GetRotatedCellOffset(o, building.Orientation));
            string Pipe(ConduitType t) => t == ConduitType.Liquid ? "liquid" : t == ConduitType.Gas ? "gaspipe" : "rail";
            if (def.InputConduitType != ConduitType.None) yield return (Pipe(def.InputConduitType), true, At(def.UtilityInputOffset));
            if (def.OutputConduitType != ConduitType.None) yield return (Pipe(def.OutputConduitType), false, At(def.UtilityOutputOffset));
            if (def.RequiresPowerInput) yield return ("wire", true, At(def.PowerInputOffset));
            if (def.RequiresPowerOutput) yield return ("wire", false, At(def.PowerOutputOffset));
            foreach (LogicPorts.Port port in def.LogicInputPorts ?? new List<LogicPorts.Port>()) yield return ("signal", true, At(port.cellOffset));
            foreach (LogicPorts.Port port in def.LogicOutputPorts ?? new List<LogicPorts.Port>()) yield return ("signal", false, At(port.cellOffset));
        }

        private static string Changes(RectInt r, string layer, List<string> now)
        {
            string path = Path.Combine(Kit.StateDir, $"map-{r.x}-{r.y}-{r.width}-{r.height}-{layer}.txt");
            string[] before = File.Exists(path) ? File.ReadAllLines(path) : null;
            File.WriteAllLines(path, now);
            if (before == null || before.Length != now.Count)
                return "";
            List<string> changed = now.Select((what, i) => (what, i)).Where(c => c.what != before[c.i])
                .GroupBy(c => before[c.i] + " -> " + c.what)
                .OrderByDescending(g => g.Count())
                .Select(g => $"  {g.Count()}x {g.Key}, first at {r.x + g.First().i % r.width},{r.yMax - 1 - g.First().i / r.width}").ToList();
            return changed.Count == 0 ? "no change since the last record\n" : "since the last record:\n" + string.Join("\n", changed.Take(25)) + "\n";
        }

        private static string List(RectInt r)
        {
            HashSet<GameObject> seen = new HashSet<GameObject>();
            StringBuilder list = new StringBuilder();
            for (int y = r.yMax - 1; y >= r.y; y--)
                for (int x = r.x; x < r.xMax; x++)
                {
                    if (!Seen(x, y, out int cell) || !(Grid.Objects[cell, (int)ObjectLayer.Building] is GameObject go) || go == null || !seen.Add(go))
                        continue;
                    Grid.CellToXY(Grid.PosToCell(go), out int gx, out int gy);
                    Operational operational = go.GetComponent<Operational>();
                    bool ordered = go.GetComponent<Constructable>() != null;
                    list.Append($"{go.PrefabID()} at {gx},{gy}: {(ordered ? "ordered" : operational == null ? "built" : operational.IsActive ? "working" : operational.IsOperational ? "ready" : "NOT operational")}");
                    foreach ((string kind, bool input, int at) in Ports(go))
                    {
                        Grid.CellToXY(at, out int px, out int py);
                        list.Append($"; {kind} {(input ? "in" : "out")} {px},{py}");
                    }
                    string status = string.Join(", ", Kit.StatusItems(go).Select(s => Plain(s).Replace("\n", " ")));
                    list.Append(status.Length > 0 ? "; " + status + "\n" : "\n");
                }
            return list.ToString();
        }

        private static string Def(string id)
        {
            BuildingDef def = Assets.GetBuildingDef(id);
            if (def == null)
                return id + ": no such building (use find)";
            StringBuilder text = new StringBuilder($"{id} ({Plain(def.Name)}): {def.WidthInCells} x {def.HeightInCells}");
            text.Append($", from the cell it is placed at it covers x {def.PlacementOffsets.Min(o => o.x):+0;-0;0} to {def.PlacementOffsets.Max(o => o.x):+0;-0;0}, y {def.PlacementOffsets.Min(o => o.y):+0;-0;0} to {def.PlacementOffsets.Max(o => o.y):+0;-0;0}; {def.BuildLocationRule}; rotation {def.PermittedRotations}");
            text.Append("\n  materials: " + string.Join(" and ", def.MaterialCategory.Select((m, i) => $"{def.Mass[i]:0} kg {m}")));
            string Off(CellOffset o) => $"{o.x:+0;-0;0},{o.y:+0;-0;0}";
            if (def.InputConduitType != ConduitType.None) text.Append($"\n  {def.InputConduitType} in at {Off(def.UtilityInputOffset)}");
            if (def.OutputConduitType != ConduitType.None) text.Append($"\n  {def.OutputConduitType} out at {Off(def.UtilityOutputOffset)}");
            if (def.RequiresPowerInput) text.Append($"\n  power {def.EnergyConsumptionWhenActive:0} W at {Off(def.PowerInputOffset)}");
            if (def.RequiresPowerOutput) text.Append($"\n  gives up to {def.GeneratorWattageRating:0} W at {Off(def.PowerOutputOffset)}");
            float heat = def.SelfHeatKilowattsWhenActive + def.ExhaustKilowattsWhenActive;
            if (heat != 0f) text.Append($"\n  heat {heat:0.##} kDTU/s");
            if (def.Overheatable) text.Append($"\n  overheats at {def.OverheatTemperature - 273.15f:0} °C before the metal's bonus");
            List<string> perks = def.BuildingComplete.GetComponents<Workable>().Where(k => !(k is Deconstructable) && !(k is Tinkerable)).Select(k => k.requiredSkillPerk)
                .Concat(Components.BuildingCompletes.Items.Where(b => b != null && b.Def == def).Take(1).SelectMany(b => b.GetComponents<Workable>()).Where(k => !(k is Deconstructable) && !(k is Tinkerable)).Select(k => k.requiredSkillPerk))
                .Append(def.RequiredSkillPerkID).Append(def.BuildingUnderConstruction?.GetComponent<Constructable>()?.requiredSkillPerk).Where(k => !string.IsNullOrEmpty(k)).Distinct().ToList();
            foreach (string perk in perks)
                text.Append($"\n  needs the skill {string.Join(" or ", Db.Get().Skills.GetSkillsWithPerk(perk).Select(k => k.Id))}: {(Kit.Dupes().Any(d => d.GetComponent<MinionResume>()?.HasPerk(perk) == true) ? "someone has it" : "NOBODY has it")}");
            text.Append(Unlocked(def) ? "\n  available" : $"\n  needs research {Db.Get().Techs.TryGetTechForTechItem(id).Id}");
            return text.ToString();
        }
    }
}
