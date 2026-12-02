using System.Reflection;

namespace OniKit
{
    /// <summary>
    /// The mod's version as the build set it from git tags (kit/OniModVersion.props): "0.3.0" for a release,
    /// "0.3.1-dev.7+2d76b2d" between releases. The kit is compiled into the mod, so this is the mod's own assembly.
    /// </summary>
    internal static class ModVersion
    {
        public static readonly string Current =
            typeof(ModVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
    }
}
