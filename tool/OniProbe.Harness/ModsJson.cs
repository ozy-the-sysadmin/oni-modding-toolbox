using System.Text.Json;
using System.Text.Json.Nodes;

namespace OniProbe.Harness;

/// <summary>
/// The game's mods\mods.json: which mods are installed and enabled. Dev mods (distribution_platform 4) are folders
/// under mods\Dev. The game resets a Dev mod's enabledForDlc to [] when its files changed; the harness puts it back.
/// </summary>
public sealed class ModsJson
{
    /// <summary>The DLC key of Spaced Out: a mod enabled for it loads in Spaced Out games; "" is the base game.</summary>
    public const string SpacedOut = "EXPANSION1_ID";
    private const int DevPlatform = 4;
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly string file;

    public ModsJson(string file) => this.file = file;

    public sealed record DevMod(string Id, string Title, bool Enabled);

    /// <summary>
    /// Writes a mods.json holding exactly these Dev mods, in this order (the first loads first). An enabled mod is
    /// enabled for both the base game and Spaced Out.
    /// </summary>
    public void WriteExactly(IEnumerable<DevMod> mods)
    {
        JsonArray list = [.. mods.Select(m => (JsonNode)Entry(m.Id, m.Title, m.Enabled ? ["", SpacedOut] : []))];
        Save(new JsonObject { ["version"] = 1, ["mods"] = list });
    }

    /// <summary>The DLC keys a Dev mod is enabled for, or null when mods.json has no entry for it.</summary>
    public IReadOnlyList<string>? EnabledFor(string id) =>
        FindDev(Load(), id) is JsonObject e && e["enabledForDlc"] is JsonArray a ? [.. a.Select(x => x?.GetValue<string>() ?? "")] : null;

    /// <summary>Adds a Dev entry first in the list (so it loads before the others), disabled; nothing when present.</summary>
    public bool AddDev(string id, string title)
    {
        JsonObject root = Load();
        if (FindDev(root, id) != null)
        {
            return false;
        }
        Mods(root).Insert(0, Entry(id, title, []));
        Save(root);
        return true;
    }

    /// <summary>Sets a Dev entry's enabledForDlc; returns false when it already was.</summary>
    public bool SetEnabledFor(string id, params string[] dlcs)
    {
        JsonObject root = Load();
        JsonObject e = FindDev(root, id) ?? throw new HarnessException($"mods.json has no Dev entry for {id}");
        string[] now = e["enabledForDlc"] is JsonArray a ? [.. a.Select(x => x?.GetValue<string>() ?? "")] : [];
        if (now.SequenceEqual(dlcs))
        {
            return false;
        }
        e["enabledForDlc"] = new JsonArray([.. dlcs.Select(d => (JsonNode)JsonValue.Create(d))]);
        Save(root);
        return true;
    }

    public bool RemoveDev(string id)
    {
        JsonObject root = Load();
        JsonObject? e = FindDev(root, id);
        if (e == null)
        {
            return false;
        }
        Mods(root).Remove(e);
        Save(root);
        return true;
    }

    private static JsonObject Entry(string id, string title, string[] dlcs) => new()
    {
        ["label"] = new JsonObject { ["distribution_platform"] = DevPlatform, ["id"] = id, ["title"] = title, ["version"] = 1 },
        ["status"] = 1,
        ["enabled"] = false,
        ["enabledForDlc"] = new JsonArray([.. dlcs.Select(d => (JsonNode)JsonValue.Create(d))]),
        ["crash_count"] = 0,
        ["reinstall_path"] = null,
        ["staticID"] = id,
    };

    private static JsonObject? FindDev(JsonObject root, string id) =>
        Mods(root).OfType<JsonObject>().FirstOrDefault(m => m["label"] is JsonObject l
            && l["distribution_platform"]?.GetValue<int>() == DevPlatform && l["id"]?.GetValue<string>() == id);

    private static JsonArray Mods(JsonObject root) =>
        root["mods"] as JsonArray ?? throw new HarnessException("unexpected mods.json layout (no \"mods\" list)");

    private JsonObject Load() =>
        JsonNode.Parse(File.ReadAllText(file)) as JsonObject ?? throw new HarnessException($"{file} is not a JSON object");

    private void Save(JsonObject root)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, root.ToJsonString(Indented));
    }
}
