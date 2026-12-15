using System.Runtime.InteropServices;
using Steamworks;

namespace OniPublish.Steam;

/// <summary>
/// Points Steamworks.NET at the game's native Steam library copied beside this program. The game's Windows build of
/// Steamworks.NET imports "steam_api64", its Linux build "steam_api" (or "libsteam_api"); each loads the one library
/// there is.
/// </summary>
internal static class NativeSteamLibrary
{
    private static readonly string FileName = OperatingSystem.IsWindows() ? "steam_api64.dll" : "libsteam_api.so";

    /// <summary>Once per process, before the first Steam call.</summary>
    public static void UseTheGamesLibrary()
    {
        string path = Path.Combine(AppContext.BaseDirectory, FileName);
        if (!File.Exists(path))
        {
            throw new PublishException($"{FileName} is not beside the program ({AppContext.BaseDirectory}): build it against the installed game.");
        }
        NativeLibrary.SetDllImportResolver(typeof(SteamAPI).Assembly, (name, _, _) =>
            name is "steam_api64" or "steam_api" or "libsteam_api" ? NativeLibrary.Load(path) : IntPtr.Zero);
    }
}
