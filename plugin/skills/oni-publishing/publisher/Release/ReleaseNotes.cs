namespace OniPublish.Release;

/// <summary>A release's notes, as CHANGELOG.md and the Workshop page show them.</summary>
internal static class ReleaseNotes
{
    /// <summary>Markdown for CHANGELOG.md, ending with a blank line. <paramref name="extra"/> is a line of its own after the notes.</summary>
    public static string ChangelogSection(string version, DateTime day, IReadOnlyList<ChangeNote> notes, string? extra)
    {
        List<string> lines = [$"## v{version} - {day:yyyy-MM-dd}", ""];
        foreach ((string kind, string heading) in ChangeKinds.All)
        {
            List<string> items = [.. ChangeNote.LinesOfKind(notes, kind)];
            if (items.Count > 0)
            {
                lines.Add($"### {heading}");
                lines.AddRange(items.Select(item => $"- {item}"));
                lines.Add("");
            }
        }
        if (!string.IsNullOrEmpty(extra))
        {
            lines.Add(extra);
            lines.Add("");
        }
        return string.Join('\n', lines);
    }

    /// <summary>Steam markup for the Workshop change note.</summary>
    public static string WorkshopNote(string version, IReadOnlyList<ChangeNote> notes, string? extra)
    {
        List<string> lines = [$"[b]v{version}[/b]"];
        foreach ((string kind, string heading) in ChangeKinds.All)
        {
            List<string> items = [.. ChangeNote.LinesOfKind(notes, kind)];
            if (items.Count > 0)
            {
                lines.Add($"{heading}:");
                lines.Add("[list]");
                lines.AddRange(items.Select(item => $"[*]{item}"));
                lines.Add("[/list]");
            }
        }
        if (!string.IsNullOrEmpty(extra))
        {
            lines.Add(extra);
        }
        return string.Join('\n', lines);
    }
}
