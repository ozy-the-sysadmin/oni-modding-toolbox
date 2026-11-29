using System;
using System.Collections.Generic;
using PeterHan.PLib.UI;
using UnityEngine;

namespace OniKit.Ui
{
    /// <summary>The game's sprites by name, looked up once (a miss is remembered too).</summary>
    internal static class UiArt
    {
        private static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
        private static readonly HashSet<string> missing = new HashSet<string>();
        private static readonly HashSet<string> reported = new HashSet<string>();

        /// <summary>
        /// The first of <paramref name="names"/> ('|'-separated) that the game has (Assets' sprites, then the loaded sprite
        /// assets), else <paramref name="fallback"/>. A chain that finds nothing is reported by <see cref="ReportMissing"/>.
        /// </summary>
        public static Sprite Named(string names, Sprite fallback = null)
        {
            if (string.IsNullOrEmpty(names))
            {
                return fallback;
            }
            if (!cache.TryGetValue(names, out Sprite found))
            {
                foreach (string raw in names.Split('|'))
                {
                    found = Find(raw.Trim());
                    if (found != null)
                    {
                        break;
                    }
                }
                if (found == null)
                {
                    missing.Add(names);
                }
                cache[names] = found;
            }
            return found != null ? found : fallback;
        }

        private static Sprite Find(string name)
        {
            try
            {
                return Assets.GetSprite(name) ?? PUITuning.Images.GetSpriteByName(name);
            }
            catch (Exception)
            {
                // Lookups throw for names some builds lack: treated as missing.
                return null;
            }
        }

        /// <summary>Logs, once each, the names asked for since the last report that the game did not have.</summary>
        public static void ReportMissing()
        {
            List<string> fresh = null;
            foreach (string name in missing)
            {
                if (reported.Add(name))
                {
                    (fresh ?? (fresh = new List<string>())).Add(name);
                }
            }
            missing.Clear();
            if (fresh != null)
            {
                Log.Warn("UI: sprites not found, a fallback was used: " + string.Join(", ", fresh.ToArray()));
            }
        }

        /// <summary>The "ui" symbol of an anim (landmarks).</summary>
        public static Sprite Anim(string anim)
        {
            if (string.IsNullOrEmpty(anim))
            {
                return null;
            }
            string key = "anim:" + anim;
            if (cache.TryGetValue(key, out Sprite s))
            {
                return s;
            }
            try
            {
                s = Assets.TryGetAnim(anim, out KAnimFile file) && file != null ? Def.GetUISpriteFromMultiObjectAnim(file) : null;
            }
            catch (Exception)
            {
                // A modded anim without a "ui" symbol: no picture.
                s = null;
            }
            cache[key] = s;
            return s;
        }
    }
}
