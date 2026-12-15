using System.Text.RegularExpressions;

namespace OniPublish.Release;

/// <summary>Releases are annotated tags v&lt;major&gt;.&lt;minor&gt;.&lt;patch&gt;.</summary>
internal static partial class ReleaseTags
{
    /// <summary>Every release tag, highest version first.</summary>
    public static IReadOnlyList<string> HighestFirst(Git git) =>
        [.. git.Run("tag", "-l", "v*")
            .Where(tag => ReleaseTag().IsMatch(tag))
            .OrderByDescending(VersionOf)];

    public static Version VersionOf(string tag) => Version.Parse(tag[1..]);

    [GeneratedRegex(@"^v\d+\.\d+\.\d+$")]
    private static partial Regex ReleaseTag();
}
