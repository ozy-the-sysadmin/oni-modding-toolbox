using System.Text;
using System.Text.RegularExpressions;

namespace OniPublish.Mod;

/// <summary>
/// Builds the mod with its own deploy step into a staging user folder, so the upload holds exactly the files a local
/// install gets, and checks the result before anything leaves the machine.
/// </summary>
internal static partial class ModBuild
{
    /// <summary>The staging folder of <paramref name="modName"/>, under the toolbox's cache.</summary>
    public static string WorkFolder(string modName) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "oni-modding-toolbox", "workshop", modName);

    /// <summary>
    /// Builds and deploys into a fresh <paramref name="work"/> folder; returns the installed mod's folder. With
    /// <paramref name="forceVersion"/> the build gets <paramref name="expectedVersion"/> instead of the one git tags give
    /// (a dry run has no tag). <paramref name="gameManaged"/>: the game's Managed folder; null: the mod's own choice.
    /// </summary>
    public static string Deploy(ModRepository mod, string work, string expectedVersion, bool forceVersion, string? gameManaged)
    {
        if (Directory.Exists(work))
        {
            Directory.Delete(work, recursive: true);
        }
        string home = Path.Combine(work, "home");
        Directory.CreateDirectory(home);

        List<string> arguments = ["build", mod.Project, "-c", "Release", "-p:Deploy=true", $"-p:OniUserDir={home}"];
        if (forceVersion)
        {
            arguments.Add($"-p:OniModVersion={expectedVersion}");
        }
        if (!string.IsNullOrEmpty(gameManaged))
        {
            arguments.Add($"-p:GameManaged={gameManaged}");
        }
        if (ExternalProgram.Show("dotnet", arguments) != 0)
        {
            throw new PublishException("Build failed.");
        }

        string content = Path.Combine(home, "mods", "Dev", mod.ModName);
        string dll = Path.Combine(content, mod.ModName + ".dll");
        if (!File.Exists(dll))
        {
            throw new PublishException($"The build did not deploy into {content}.");
        }
        string modInfo = Path.Combine(content, "mod_info.yaml");
        Match version = File.Exists(modInfo) ? VersionLine().Match(File.ReadAllText(modInfo)) : Match.Empty;
        string built = version.Success ? version.Groups[1].Value : "";
        if (built != expectedVersion)
        {
            throw new PublishException($"The build is version '{built}', not {expectedVersion}: does the mod's toolbox version have kit/OniModVersion.props?");
        }
        if (HasLocalPath(dll))
        {
            throw new PublishException("The DLL contains a local path (Users\\... or /home/...): check PathMap before uploading.");
        }
        return content;
    }

    /// <summary>A path of the machine that built the DLL, in its UTF-16 or single-byte strings (the build maps source paths away).</summary>
    private static bool HasLocalPath(string dll)
    {
        byte[] bytes = File.ReadAllBytes(dll);
        string text = Encoding.Unicode.GetString(bytes) + Encoding.Latin1.GetString(bytes);
        return text.Contains("Users\\", StringComparison.OrdinalIgnoreCase) || text.Contains("/home/", StringComparison.Ordinal);
    }

    [GeneratedRegex("^version:\\s*\"?([^\"\\s]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex VersionLine();
}
