using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace OniKit
{
    /// <summary>
    /// Makes PLib finish its start-up on this game build, so the Mods screen gets its Options buttons.
    ///
    /// PLib's shared registry (owned by whichever PLib mod loads first) instantiates its shared components
    /// (POptions, which adds the Options buttons, and the others) from a Harmony prefix on KMod.Mod.PostLoad.
    /// On U60 that prefix never runs when the game calls Mod.PostLoad from Manager.Load: Manager.Load is
    /// already compiled when the patch is applied and the small PostLoad is most likely inlined into it
    /// (a direct call to Mod.PostLoad does run the prefix). Result: no PLib mod gets an Options button.
    /// Here the registry's own ApplyLatest is run from the first DLLLoader.PostLoadDLLs call instead, which
    /// is the same moment (before any mod's OnAllModsLoaded). ApplyLatest runs only once whoever calls it,
    /// so this is harmless where PLib's own prefix works.
    /// </summary>
    internal static class PLibBootstrapFix
    {
        private const string RegistryName = "PRegistryComponent";
        private static bool done;

        internal static void Install(Harmony harmony)
        {
            Patching.TryPatch(harmony, AccessTools.Method(typeof(KMod.DLLLoader), nameof(KMod.DLLLoader.PostLoadDLLs)), "DLLLoader.PostLoadDLLs",
                typeof(PLibBootstrapFix), "PLib start-up fix", prefix: nameof(PostLoadDLLs_Prefix));
        }

        private static void PostLoadDLLs_Prefix()
        {
            if (done)
            {
                return;
            }
            done = true;
            try
            {
                Run();
            }
            catch (Exception e)
            {
                Log.WarnOnce("PLibBootstrapFix", e);
            }
        }

        /// <summary>Calls the registry owner's ApplyLatest (private static, in whichever assembly created the registry).</summary>
        internal static void Run()
        {
            GameObject global = Global.Instance != null ? Global.Instance.gameObject : null;
            Component registry = global != null ? global.GetComponent(RegistryName) : null;
            if (registry == null)
            {
                return;
            }
            Type type = registry.GetType();
            MethodInfo apply = type.GetMethod("ApplyLatest", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            FieldInfo instantiated = type.GetField("instantiated", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (apply == null)
            {
                Log.Warn("PLib start-up fix: " + type.FullName + " has no ApplyLatest; Options buttons may be missing");
                return;
            }
            bool already = instantiated != null && instantiated.GetValue(null) is bool b && b;
            if (!already)
            {
                apply.Invoke(null, null);
                Log.Info("PLib start-up completed for all PLib mods (registry from " + type.Assembly.GetName().Name + ")");
            }
        }
    }
}
