using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OniArt;

/// <summary>
/// Job, layout, context and parts files. Read leniently: the outermost object of the file (so a "window.X = {...};"
/// script reads too), comments and trailing commas allowed. Written compact.
/// </summary>
static class Json
{
    static readonly JsonDocumentOptions ReadOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    static readonly JsonSerializerOptions WriteOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static JsonObject Load(string path)
    {
        string text = File.ReadAllText(path);
        int start = text.IndexOf('{', StringComparison.Ordinal), end = text.LastIndexOf('}');
        if (start < 0 || end < start) throw new ArtException($"no JSON object in {path}");
        try
        {
            return JsonNode.Parse(text[start..(end + 1)], documentOptions: ReadOptions)!.AsObject();
        }
        catch (JsonException e)
        {
            throw new ArtException($"{path}: {e.Message}");
        }
    }

    public static string Text(JsonNode node) => node.ToJsonString(WriteOptions);

    public static void Write(string path, JsonNode node) => File.WriteAllText(path, Text(node));

    public static string? Str(this JsonObject o, string key, string? fallback) => o[key] is JsonNode v ? AsString(v) : fallback;

    public static string AsString(JsonNode v) => v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : v.ToJsonString();

    public static double Num(this JsonObject o, string key, double fallback) => o[key] is JsonNode v ? Number(v) : fallback;

    public static double Number(JsonNode? v) => v?.GetValueKind() switch
    {
        JsonValueKind.Number => v.GetValue<double>(),
        JsonValueKind.String => double.Parse(v.GetValue<string>(), CultureInfo.InvariantCulture),
        _ => throw new ArtException($"not a number: {v?.ToJsonString() ?? "null"}"),
    };

    public static double[] Nums(JsonNode? v) => v is JsonArray a ? [.. a.Select(Number)] : throw new ArtException($"not a list of numbers: {v?.ToJsonString() ?? "null"}");

    /// <summary>The list under key, or an empty one.</summary>
    public static JsonArray List(this JsonObject o, string key) => o[key] as JsonArray ?? [];

    public static JsonObject Obj(JsonNode? v) => v as JsonObject ?? throw new ArtException($"not an object: {v?.ToJsonString() ?? "null"}");

    /// <summary>A coordinate as written in parts and layouts: three decimals.</summary>
    public static double Round(double v) => Math.Round(v, 3);
}
