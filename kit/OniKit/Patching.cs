using System;
using System.Reflection;
using HarmonyLib;

namespace OniKit
{
    /// <summary>Applies one Harmony patch without throwing: a game build may lack the target.</summary>
    internal static class Patching
    {
        /// <summary>
        /// Patches <paramref name="target"/> with the named static methods of <paramref name="owner"/> (a null name is
        /// skipped). When the target or a patch method is missing or Harmony throws, logs "<paramref name="onFailure"/>:
        /// reason" and returns false.
        /// </summary>
        internal static bool TryPatch(Harmony harmony, MethodBase target, string targetName, Type owner, string onFailure,
            string prefix = null, string postfix = null, string finalizer = null, string transpiler = null)
        {
            if (target == null)
            {
                Log.Warn(onFailure + ": patch target not found: " + targetName);
                return false;
            }
            try
            {
                harmony.Patch(target, prefix: Method(owner, prefix), postfix: Method(owner, postfix),
                    transpiler: Method(owner, transpiler), finalizer: Method(owner, finalizer));
                return true;
            }
            catch (Exception e)
            {
                Log.Warn(onFailure + ": patching " + targetName + " threw: " + e);
                return false;
            }
        }

        private static HarmonyMethod Method(Type owner, string name)
        {
            if (name == null)
            {
                return null;
            }
            MethodInfo method = AccessTools.Method(owner, name);
            if (method == null)
            {
                throw new MissingMethodException(owner.FullName, name);
            }
            return new HarmonyMethod(method);
        }
    }
}
