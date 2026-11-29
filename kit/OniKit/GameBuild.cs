using System;
using System.Globalization;
using System.Reflection;

namespace OniKit
{
    /// <summary>The running game's build number.</summary>
    internal static class GameBuild
    {
        private static bool read;
        private static string changeList;

        /// <summary>
        /// "763796", read at run time by reflection: KleiVersion.ChangeList is a const, so direct access would compile in
        /// the reference build's number. Null when it cannot be read.
        /// </summary>
        public static string ChangeList
        {
            get
            {
                if (!read)
                {
                    read = true;
                    try
                    {
                        FieldInfo info = typeof(KleiVersion).GetField(nameof(KleiVersion.ChangeList), BindingFlags.Public | BindingFlags.Static);
                        changeList = info != null ? Convert.ToString(info.GetValue(null), CultureInfo.InvariantCulture) : null;
                    }
                    catch (Exception e)
                    {
                        Log.WarnOnce("GameBuild.ChangeList", e);
                    }
                }
                return changeList;
            }
        }
    }
}
