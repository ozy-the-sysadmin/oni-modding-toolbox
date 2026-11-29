using System.Globalization;
using UnityEngine;

namespace OniProbe
{
    /// <summary>
    /// Coordinate conventions. Every screen coordinate the harness accepts or prints is in pixels of the full-resolution
    /// game view with the origin at the TOP-LEFT (the same as a full-size screenshot). Unity's own screen space has the
    /// origin at the bottom-left; conversions happen here.
    /// </summary>
    internal static class Coords
    {
        public static Vector3 FromTopLeft(float x, float y) => new Vector3(x, Screen.height - y, 0f);

        public static Vector2 ToTopLeft(Vector3 unity) => new Vector2(unity.x, Screen.height - unity.y);

        public static Vector3 WorldToScreen(Vector3 world)
        {
            Vector3 s = Camera.main.WorldToScreenPoint(world);
            return new Vector3(s.x, s.y, 0f);
        }

        public static Vector3 CellToScreen(int cell) => WorldToScreen(Grid.CellToPosCCC(cell, Grid.SceneLayer.Move));

        public static string Describe(Vector3 unity)
        {
            Vector2 t = ToTopLeft(unity);
            return string.Format(CultureInfo.InvariantCulture, "{0:F0},{1:F0}", t.x, t.y);
        }

        public static bool OnScreen(Vector3 unity) => unity.x >= 0 && unity.y >= 0 && unity.x < Screen.width && unity.y < Screen.height;

        /// <summary>Cell under a screen point (top-left convention), via the game's own cursor-to-world mapping.</summary>
        public static int CellAt(Vector3 unity) => Grid.PosToCell(PlayerController.GetCursorPos(unity));
    }
}
