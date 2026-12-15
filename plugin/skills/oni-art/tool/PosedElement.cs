using System.Text.Json.Nodes;

namespace OniArt;

/// <summary>
/// One element of a posed frame, as preview.html #pose writes them (front to back): symbol S, its occurrence N in the
/// frame, the sprite Key drawn, the job.js Part it stands for, its matrix, alpha and tint.
/// </summary>
sealed class PosedElement
{
    public required string S { get; init; }
    public required int N { get; init; }
    public string? Key { get; init; }
    public string? Part { get; init; }
    public required Affine M { get; init; }
    public double A { get; init; } = 1;
    public double[]? Tint { get; init; }

    public static List<PosedElement> ListOf(JsonArray list)
    {
        List<PosedElement> r = [];
        Dictionary<string, int> seen = [];
        foreach (JsonNode? o in list)
        {
            JsonObject d = Json.Obj(o);
            string s = d.Str("s", "")!;
            int n = seen.GetValueOrDefault(s);
            seen[s] = n + 1;
            r.Add(new()
            {
                S = s,
                N = n,
                Key = d.Str("key", null),
                Part = d.Str("part", null),
                M = Affine.From(Json.Nums(d["m"])),
                A = d.Num("a", 1),
                Tint = d["tint"] is JsonNode t ? Json.Nums(t) : null,
            });
        }
        return r;
    }
}
