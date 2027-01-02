using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace OniTests
{
    /// <summary>
    /// A rectangle of the map as text, one character per cell, for fitting a design to the ground. Reads only; fog shows as '?'.
    /// Argument: x,y,w,h (bottom-left cell), or nothing for the 60 x 40 cells around the first Duplicant.
    /// </summary>
    public static class AreaMap
    {
        private const string Symbols = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";

        public static string Run(string arg)
        {
            int x0, y0, w = 60, h = 40;
            if (string.IsNullOrEmpty(arg))
            {
                Grid.CellToXY(Grid.PosToCell(Kit.Dupes()[0]), out x0, out y0);
                x0 -= w / 2;
                y0 -= h / 2;
            }
            else
            {
                int[] n = arg.Split(',').Select(int.Parse).ToArray();
                x0 = n[0]; y0 = n[1]; w = Math.Min(n[2], 150); h = Math.Min(n[3], 100);
            }
            Dictionary<string, char> legend = new Dictionary<string, char>();
            Dictionary<string, Vector2> range = new Dictionary<string, Vector2>();
            StringBuilder map = new StringBuilder();
            for (int y = y0 + h - 1; y >= y0; y--)
            {
                map.Append($"{y,4} ");
                for (int x = x0; x < x0 + w; x++)
                {
                    int cell = Grid.XYToCell(x, y);
                    if (x < 0 || y < 0 || x >= Grid.WidthInCells || !Grid.IsValidCell(cell) || !Grid.IsVisible(cell))
                    {
                        map.Append('?');
                        continue;
                    }
                    GameObject building = Grid.Objects[cell, (int)ObjectLayer.Building] ?? Grid.Objects[cell, (int)ObjectLayer.FoundationTile];
                    Element element = Grid.Element[cell];
                    if (building == null && (element.IsGas || element.IsVacuum))
                    {
                        map.Append(element.IsVacuum ? '_' : '.');
                        continue;
                    }
                    string name = building != null ? "[" + STRINGS.UI.StripLinkFormatting(building.GetProperName()) + "]" : STRINGS.UI.StripLinkFormatting(element.name) + (element.IsLiquid ? " (liquid)" : "");
                    if (!legend.TryGetValue(name, out char symbol))
                        legend[name] = symbol = legend.Count < Symbols.Length ? Symbols[legend.Count] : '*';
                    float t = Grid.Temperature[cell] - 273.15f;
                    range[name] = range.TryGetValue(name, out Vector2 r) ? new Vector2(Mathf.Min(r.x, t), Mathf.Max(r.y, t)) : new Vector2(t, t);
                    map.Append(symbol);
                }
                map.Append('\n');
            }
            map.Append($"left column x={x0}, one character per cell; . gas, _ vacuum, ? not seen\n");
            foreach (KeyValuePair<string, char> entry in legend)
                map.Append($"{entry.Value} {entry.Key}, {range[entry.Key].x:0} to {range[entry.Key].y:0} °C\n");
            return map.ToString();
        }
    }
}
