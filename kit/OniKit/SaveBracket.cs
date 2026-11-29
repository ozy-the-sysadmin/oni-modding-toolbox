using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;

namespace OniKit
{
    /// <summary>
    /// Runs features' "before" actions while the save body is being written and their "after" actions once it is,
    /// to keep mod data out of the save body (a save must load without the mod). The bracket is the first and last
    /// call of SaveLoader.Save(BinaryWriter), not that method itself: McCore's held and compiled autosaves write the
    /// body with their own copy of it, which calls these two but not the original, and stand down for any other mod's
    /// patch on the original. Patched only once a feature registers.
    /// </summary>
    internal static class SaveBracket
    {
        private static readonly List<System.Action> befores = new List<System.Action>();
        private static readonly List<System.Action> afters = new List<System.Action>();
        private static bool tried;
        private static bool installed;

        /// <summary>
        /// Adds a pair; <paramref name="after"/> must undo <paramref name="before"/> and do nothing when there is nothing
        /// to undo. Returns false when the game's methods could not be patched.
        /// </summary>
        internal static bool Register(Harmony harmony, System.Action before, System.Action after)
        {
            if (!tried)
            {
                tried = true;
                const string onFailure = "save bracket";
                installed = Patching.TryPatch(harmony, AccessTools.Method(typeof(SaveLoader), nameof(SaveLoader.PrepSaveFile), Type.EmptyTypes),
                        "SaveLoader.PrepSaveFile", typeof(SaveBracket), onFailure, prefix: nameof(PrepSaveFile_Prefix))
                    && Patching.TryPatch(harmony, AccessTools.Method(typeof(Game), nameof(Game.Save), new[] { typeof(BinaryWriter) }),
                        "Game.Save(BinaryWriter)", typeof(SaveBracket), onFailure, finalizer: nameof(Save_Finalizer));
            }
            if (!installed)
            {
                return false;
            }
            befores.Add(before);
            afters.Add(after);
            return true;
        }

        private static void PrepSaveFile_Prefix()
        {
            // A save that ended before Game.Save (it threw, or McCore fell back to the game's path) left its changes in place.
            Save_Finalizer();
            RunAll(befores, "SaveBracket.Before");
        }

        private static void Save_Finalizer()
        {
            RunAll(afters, "SaveBracket.After");
        }

        private static void RunAll(List<System.Action> actions, string key)
        {
            for (int i = 0; i < actions.Count; i++)
            {
                try
                {
                    actions[i]();
                }
                catch (Exception e)
                {
                    Log.WarnOnce(key + i, e);
                }
            }
        }
    }
}
