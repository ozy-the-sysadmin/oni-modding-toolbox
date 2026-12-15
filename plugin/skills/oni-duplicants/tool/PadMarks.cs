using System.Text.Json.Nodes;
using OniArt;

namespace OniDuplicants;

/// <summary>
/// padded.json in a parts folder: the front parts pad-fronts already padded. Padding a padded part again would lay the
/// behind-body hair over it a second time, so pad-fronts skips them; whatever writes a new front clears its mark.
/// </summary>
static class PadMarks
{
    static string PathIn(string dir) => Path.Combine(dir, "padded.json");

    public static HashSet<string> Read(string dir)
    {
        string path = PathIn(dir);
        return File.Exists(path) ? [.. Json.Load(path).Select(p => p.Key)] : [];
    }

    public static void Write(string dir, HashSet<string> keys)
    {
        string path = PathIn(dir);
        if (keys.Count == 0)
        {
            File.Delete(path);
            return;
        }
        JsonObject o = [];
        foreach (string k in keys.Order(StringComparer.Ordinal)) o[k] = true;
        Json.Write(path, o);
    }

    /// <summary>A new front was written for these keys: they may be padded again.</summary>
    public static void Clear(string dir, IEnumerable<string> keys)
    {
        HashSet<string> marks = Read(dir);
        int before = marks.Count;
        marks.ExceptWith(keys);
        if (marks.Count != before) Write(dir, marks);
    }
}
