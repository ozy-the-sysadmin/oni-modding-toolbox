namespace OniPublish.Release;

/// <summary>The kinds a change note may have, in the order the notes are listed, with their headings.</summary>
internal static class ChangeKinds
{
    public static readonly IReadOnlyList<(string Kind, string Heading)> All =
    [
        ("new", "New"),
        ("changed", "Changed"),
        ("fixed", "Fixed"),
    ];

    public static bool IsKnown(string kind) => All.Any(k => k.Kind == kind);

    public static string Names => string.Join(", ", All.Select(k => k.Kind));
}
