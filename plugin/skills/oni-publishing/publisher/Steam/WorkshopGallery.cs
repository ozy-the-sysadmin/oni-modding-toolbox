using Steamworks;

namespace OniPublish.Steam;

/// <param name="Path">The image file.</param>
/// <param name="Size">Its size in bytes.</param>
internal sealed record GalleryImage(string Path, long Size)
{
    public string Name => System.IO.Path.GetFileName(Path);
}

/// <summary>
/// The pictures shown above the Workshop page's text (Steam's additional previews), from the gallery/ folder beside
/// description.bbcode, in file-name order. Sending a gallery replaces the item's image previews; video previews stay.
/// </summary>
internal static class WorkshopGallery
{
    public const string FolderName = "gallery";

    /// <summary>
    /// Steam refuses an additional preview of 1 MB or more (ISteamUGC AddItemPreviewFile: "must be under 1MB";
    /// SubmitItemUpdateResult_t LimitExceeded: "must be less than 1 Megabyte"). Which megabyte is not said, so the
    /// smaller one: a refusal here costs a resave, one from Steam would come after the release is uploaded.
    /// </summary>
    public const long MaxBytes = 1_000_000;

    /// <summary>Steam refuses a preview file smaller than this (SubmitItemUpdateResult_t InvalidParam).</summary>
    private const long MinBytes = 16;

    /// <summary>The formats Steam suggests, which the page and the game both render, by extension and first bytes.</summary>
    private static readonly (string[] Extensions, byte[] Signature, string Format)[] Formats =
    [
        ([".png"], [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], "PNG"),
        ([".jpg", ".jpeg"], [0xFF, 0xD8, 0xFF], "JPEG"),
        ([".gif"], [0x47, 0x49, 0x46, 0x38], "GIF"),
    ];

    /// <summary>Files a file manager leaves behind, never sent nor refused.</summary>
    private static readonly string[] Ignored = ["desktop.ini", "Thumbs.db"];

    /// <summary>The gallery in <paramref name="workshopFolder"/>, in file-name order; null when it has no gallery/ folder. Refuses a file Steam would not take.</summary>
    public static IReadOnlyList<GalleryImage>? Read(string workshopFolder)
    {
        string folder = Path.Combine(workshopFolder, FolderName);
        if (!Directory.Exists(folder))
        {
            return null;
        }
        List<GalleryImage> images = [];
        List<string> problems = [];
        foreach (string file in Directory.EnumerateFiles(folder).Order(StringComparer.OrdinalIgnoreCase))
        {
            string name = Path.GetFileName(file);
            if (name.StartsWith('.') || Ignored.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }
            string? problem = Problem(file);
            if (problem is null)
            {
                images.Add(new GalleryImage(file, new FileInfo(file).Length));
            }
            else
            {
                problems.Add($"  {name}: {problem}");
            }
        }
        if (problems.Count > 0)
        {
            throw new PublishException($"The Workshop would not take these files in {folder}:\n{string.Join('\n', problems)}");
        }
        return images;
    }

    private static string? Problem(string file)
    {
        string extension = Path.GetExtension(file);
        (string[] Extensions, byte[] Signature, string Format) format = Formats.FirstOrDefault(f => f.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase));
        if (format.Extensions is null)
        {
            return "not a picture the Workshop shows (.png, .jpg or .gif)";
        }
        long size = new FileInfo(file).Length;
        if (size >= MaxBytes)
        {
            string jpeg = format.Format == "JPEG" ? "" : " or save it as JPEG";
            return $"{size:N0} B; Steam takes a preview under 1 MB ({MaxBytes:N0} B): scale it down{jpeg}";
        }
        if (size < MinBytes)
        {
            return $"{size} B, too small to be a picture";
        }
        byte[] start = new byte[format.Signature.Length];
        using (FileStream stream = File.OpenRead(file))
        {
            stream.ReadExactly(start);
        }
        return start.AsSpan().SequenceEqual(format.Signature) ? null : $"its contents are not {format.Format}";
    }

    /// <summary>Writes the gallery, one line per picture.</summary>
    public static void Describe(IReadOnlyList<GalleryImage>? images, TextWriter output)
    {
        if (images is null)
        {
            output.WriteLine($"Gallery: no {FolderName}/ folder; the page's pictures stay as they are");
            return;
        }
        output.WriteLine(images.Count == 0
            ? $"Gallery: {FolderName}/ is empty; the page's pictures are removed (videos stay)"
            : $"Gallery: {images.Count} pictures, in this order, replace the page's (videos stay):");
        foreach (GalleryImage image in images)
        {
            output.WriteLine($"  {image.Name} ({image.Size:N0} B)");
        }
    }

    /// <summary>
    /// Within an open <see cref="SteamSession"/>, makes <paramref name="images"/> the item's image previews: one ISteamUGC
    /// update removes the image previews it has (highest index first, so the others keep theirs) and adds these.
    /// The zip itself goes through the remote-storage update, which has no additional previews; this update sets
    /// no content, so the item stays a single file.
    /// </summary>
    public static void Replace(PublishedFileId_t id, IReadOnlyList<GalleryImage> images, bool isNew, TextWriter output)
    {
        // A new item has none; for an existing one, an unanswered query must not let the pictures pile up.
        IReadOnlyList<uint> old = isNew ? [] : WorkshopItemCheck.ImagePreviewIndexes(id)
            ?? throw new PublishException($"Steam did not list item {id}'s pictures, so the gallery was not sent (it would add to them).");
        UGCUpdateHandle_t update = SteamUGC.StartItemUpdate(SteamSession.OxygenNotIncluded, id);
        if (update == UGCUpdateHandle_t.Invalid)
        {
            throw new PublishException("Steam refused to start the gallery update.");
        }
        foreach (uint index in old.OrderDescending())
        {
            if (!SteamUGC.RemoveItemPreview(update, index))
            {
                throw new PublishException($"Steam refused to remove picture {index}.");
            }
        }
        foreach (GalleryImage image in images)
        {
            if (!SteamUGC.AddItemPreviewFile(update, Path.GetFullPath(image.Path), EItemPreviewType.k_EItemPreviewType_Image))
            {
                throw new PublishException($"Steam refused {image.Name}.");
            }
        }
        // No change note: the release's is on the remote-storage update.
        SubmitItemUpdateResult_t submitted = SteamSession.Await<SubmitItemUpdateResult_t>(SteamUGC.SubmitItemUpdate(update, null), "gallery");
        if (submitted.m_eResult != EResult.k_EResultOK)
        {
            throw new PublishException($"gallery update failed: {submitted.m_eResult}" +
                (submitted.m_eResult == EResult.k_EResultLimitExceeded ? " (a picture too large, or the Steam Cloud full)" : ""));
        }
        output.WriteLine($"gallery: {old.Count} pictures removed, {images.Count} added");
    }
}
