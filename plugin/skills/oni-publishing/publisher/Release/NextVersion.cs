namespace OniPublish.Release;

internal static class NextVersion
{
    public static readonly string[] Bumps = ["major", "minor", "patch"];

    /// <summary>
    /// The version after <paramref name="lastTag"/> (none: 0.1.0). <paramref name="bump"/> major, minor or patch; none: a
    /// minor step when a note is "new", a patch step otherwise.
    /// </summary>
    public static string After(string? lastTag, IEnumerable<ChangeNote> notes, string? bump)
    {
        if (lastTag is null)
        {
            return "0.1.0";
        }
        Version v = ReleaseTags.VersionOf(lastTag);
        bump ??= notes.Any(n => n.Kind == "new") ? "minor" : "patch";
        return bump switch
        {
            "major" => $"{v.Major + 1}.0.0",
            "minor" => $"{v.Major}.{v.Minor + 1}.0",
            "patch" => $"{v.Major}.{v.Minor}.{v.Build + 1}",
            _ => throw new PublishException($"Unknown bump '{bump}'."),
        };
    }
}
