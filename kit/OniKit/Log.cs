using System;
using System.Collections.Generic;

namespace OniKit
{
    /// <summary>
    /// Logging for the mod, under the mod's own tag. Never uses Debug.LogError: the game treats an error log as a crash
    /// and opens its crash screen.
    /// </summary>
    internal static class Log
    {
        private static string prefix = "[Mod] ";
        private static readonly HashSet<string> reportedOnce = new HashSet<string>();

        /// <summary>The tag every line starts with: "MyMod" gives "[MyMod] ". Set once, first thing in the mod's OnLoad.</summary>
        public static string Tag
        {
            set => prefix = "[" + value + "] ";
        }

        public static void Info(string message)
        {
            Debug.Log(prefix + message);
        }

        public static void Warn(string message)
        {
            Debug.LogWarning(prefix + message);
        }

        /// <summary>Logs a failure once per key, so a patch that throws every frame cannot flood the log.</summary>
        public static void WarnOnce(string key, Exception e)
        {
            if (reportedOnce.Add(key))
            {
                Debug.LogWarning(prefix + key + " failed (reported once): " + e);
            }
        }
    }
}
