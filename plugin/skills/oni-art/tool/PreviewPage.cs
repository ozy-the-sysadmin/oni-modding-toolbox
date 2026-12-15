namespace OniArt;

/// <summary>"preview": the generic animated preview page (preview.html, built into the tool) written next to a job's job.js.</summary>
static class PreviewPage
{
    public static string WriteTo(string dir)
    {
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "preview.html");
        using Stream page = typeof(PreviewPage).Assembly.GetManifestResourceStream("preview.html")
            ?? throw new ArtException("preview.html is missing from the tool's build");
        using FileStream file = File.Create(path);
        page.CopyTo(file);
        return path;
    }
}
