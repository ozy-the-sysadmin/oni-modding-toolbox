using System.Text.Json.Nodes;

namespace OniArt;

/// <summary>
/// parts.json and parts.js of a cut folder: each part's box in anim units around its pivot, in the export's sprite
/// format [x0, y0, x1, y1, flipped, w, h]. A cut merges into what is there, so a redo keeps the other parts.
/// </summary>
sealed class PartsFile
{
    readonly string dir;
    readonly JsonObject parts;

    PartsFile(string dir, JsonObject parts)
    {
        this.dir = dir;
        this.parts = parts;
    }

    public static PartsFile Open(string dir)
    {
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "parts.json");
        return new(dir, File.Exists(path) ? Json.Load(path) : []);
    }

    public void Set(string id, double x0, double y0, double x1, double y1, int w, int h) =>
        parts[id] = new JsonArray(Json.Round(x0), Json.Round(y0), Json.Round(x1), Json.Round(y1), 0, w, h);

    /// <summary>Forgets a part and deletes its picture, so an earlier cut of it cannot pass for a new one.</summary>
    public void Remove(string id)
    {
        parts.Remove(id);
        File.Delete(Path.Combine(dir, id + ".png"));
    }

    public void Save()
    {
        string text = Json.Text(parts);
        File.WriteAllText(Path.Combine(dir, "parts.json"), text);
        File.WriteAllText(Path.Combine(dir, "parts.js"), "window.ART_PARTS=" + text + ";\n");
    }
}
