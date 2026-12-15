using System.Text;
using System.Text.RegularExpressions;

namespace OniPublish.Release;

/// <summary>The mod's CHANGELOG.md, newest release first.</summary>
internal static partial class Changelog
{
    public const string FileName = "CHANGELOG.md";

    private const string NewFile = "# Changelog\n\nWhat each Workshop release brought. Written by the release script from the notes in changes\\.\n";

    /// <summary>Puts <paramref name="section"/> above the newest entry, creating the file if needed.</summary>
    public static void AddSection(string repo, string section)
    {
        string path = Path.Combine(repo, FileName);
        string text = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n", StringComparison.Ordinal) : NewFile;
        Match newest = EntryHeading().Match(text);
        text = newest.Success ? text.Insert(newest.Index, section + "\n") : text.TrimEnd() + "\n\n" + section;
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    [GeneratedRegex("^## ", RegexOptions.Multiline)]
    private static partial Regex EntryHeading();
}
