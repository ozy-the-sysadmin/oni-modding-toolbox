using System.IO.Compression;

namespace OniPublish.Steam;

internal static class ModZip
{
    /// <summary>The mod folder's files at the zip's root, as Klei's uploader packs them.</summary>
    public static void Write(string modFolder, string zip)
    {
        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(modFolder));
        if (!File.Exists(Path.Combine(folder, "mod.yaml")))
        {
            throw new PublishException($"no mod.yaml in {folder}");
        }
        File.Delete(zip);
        using ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create);
        foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
        {
            string entry = Path.GetRelativePath(folder, file).Replace('\\', '/');
            archive.CreateEntryFromFile(file, entry, CompressionLevel.Optimal);
        }
    }
}
