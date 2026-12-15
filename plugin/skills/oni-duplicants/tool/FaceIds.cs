using System.Text.Json;
using System.Text.Json.Nodes;
using OniArt;

namespace OniDuplicants;

/// <summary>The Duplicant ids of a face sheet, in sheet order: a JSON list file (as face-sheet writes) or "A,B,C".</summary>
static class FaceIds
{
    public static List<string> Parse(string fileOrList)
    {
        if (!File.Exists(fileOrList))
            return fileOrList.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? throw new ArtException($"no such file: {fileOrList}")
                : [.. fileOrList.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        try
        {
            return JsonNode.Parse(File.ReadAllText(fileOrList)) is JsonArray a ? [.. a.Select(v => Json.AsString(v!))]
                : throw new ArtException($"{fileOrList}: not a list of ids");
        }
        catch (JsonException e)
        {
            throw new ArtException($"{fileOrList}: {e.Message}");
        }
    }
}
