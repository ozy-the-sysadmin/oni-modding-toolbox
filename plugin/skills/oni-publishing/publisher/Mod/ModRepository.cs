using System.Text.RegularExpressions;

namespace OniPublish.Mod;

/// <summary>
/// A mod repository as the release sees it: the mod's project, and its Workshop files in workshop/ (or
/// tools/workshop/): description.bbcode (Steam markup, at most 8000 characters), preview.png (square thumbnail) and
/// item-id.txt (written by the first upload; the release commits it), and optionally gallery/ (the pictures above the
/// page's text, <see cref="Steam.WorkshopGallery"/>).
/// </summary>
internal sealed partial class ModRepository
{
    public const int MaxDescriptionLength = 8000;

    private ModRepository(string root, string workshopFolder, string project)
    {
        Root = root;
        WorkshopFolder = workshopFolder;
        Project = project;
    }

    public string Root { get; }

    public string WorkshopFolder { get; }

    /// <summary>The mod's .csproj; its file name is the mod's.</summary>
    public string Project { get; }

    public string ModName => Path.GetFileNameWithoutExtension(Project);

    public string PreviewFile => Path.Combine(WorkshopFolder, "preview.png");

    public string DescriptionFile => Path.Combine(WorkshopFolder, "description.bbcode");

    public string ItemIdFile => Path.Combine(WorkshopFolder, "item-id.txt");

    /// <summary>The repository at <paramref name="root"/>; <paramref name="project"/> null: the only .csproj in src/ or a folder of src/.</summary>
    public static ModRepository Open(string root, string? project)
    {
        string workshop = new[] { Path.Combine(root, "workshop"), Path.Combine(root, "tools", "workshop") }
            .FirstOrDefault(folder => File.Exists(Path.Combine(folder, "description.bbcode")))
            ?? throw new PublishException($"No workshop/description.bbcode (or tools/workshop/description.bbcode) in {root}.");
        if (project is null)
        {
            string src = Path.Combine(root, "src");
            List<string> found = Directory.Exists(src)
                ? [.. Directory.EnumerateFiles(src, "*.csproj", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1 })]
                : [];
            if (found.Count != 1)
            {
                throw new PublishException($"Give --project <path to the mod's .csproj> ({found.Count} projects under {src}).");
            }
            project = found[0];
        }
        return new ModRepository(root, workshop, Path.GetFullPath(project));
    }

    /// <summary>The item named by item-id.txt, or null when there is none yet.</summary>
    public ulong? ItemId()
    {
        if (!File.Exists(ItemIdFile))
        {
            return null;
        }
        string text = File.ReadAllText(ItemIdFile).Trim();
        if (!ulong.TryParse(text, out ulong id))
        {
            throw new PublishException($"{ItemIdFile} holds '{text}', not a Workshop item id.");
        }
        return id == 0 ? null : id;
    }

    /// <summary>The title in the mod.yaml beside the project.</summary>
    public string Title()
    {
        string modYaml = Path.Combine(Path.GetDirectoryName(Project)!, "mod.yaml");
        Match title = File.Exists(modYaml) ? TitleLine().Match(File.ReadAllText(modYaml)) : Match.Empty;
        return title.Success ? title.Groups[1].Value : throw new PublishException($"No title line in {modYaml}.");
    }

    /// <summary>The page text, refused when the Workshop would not take it.</summary>
    public string Description()
    {
        string text = File.ReadAllText(DescriptionFile);
        if (text.Length > MaxDescriptionLength)
        {
            throw new PublishException($"description.bbcode has {text.Length} characters; the Workshop allows {MaxDescriptionLength}.");
        }
        return text;
    }

    [GeneratedRegex("^title:\\s*\"?([^\"\\r\\n]+)\"?[ \\t]*\\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex TitleLine();
}
