using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using OniArt;

namespace OniDuplicants;

/// <summary>
/// "generate": one image call to Gemini: the prompt, then the images in the order given. The key comes from the
/// GEMINI_API_KEY environment variable or the "api_key" field of ~/.config/gemini-api.json, and is never printed or
/// written. Each call costs the owner's quota, so it runs only with --confirmed, given once the owner approved it.
/// </summary>
static class Gemini
{
    public const string DefaultModel = "gemini-3.1-flash-image";

    public static string Generate(string promptFile, IReadOnlyList<string> images, string outPath, string model, string aspect, string size, bool confirmed)
    {
        if (!File.Exists(promptFile)) throw new ArtException($"no such file: {promptFile}");
        foreach (string image in images)
            if (!File.Exists(image)) throw new ArtException($"no such image: {image}");
        if (!confirmed)
            throw new ArtException("not sent: each Gemini call needs the owner's approval of this prompt and these images; run again with --confirmed once given");
        string key = Key();
        JsonArray parts = [new JsonObject { ["text"] = File.ReadAllText(promptFile) }];
        foreach (string image in images)
            parts.Add(new JsonObject { ["inline_data"] = new JsonObject { ["mime_type"] = Mime(image), ["data"] = Convert.ToBase64String(File.ReadAllBytes(image)) } });
        JsonObject body = new()
        {
            ["contents"] = new JsonArray(new JsonObject { ["parts"] = parts }),
            ["generationConfig"] = new JsonObject
            {
                ["responseModalities"] = new JsonArray("IMAGE"),
                ["imageConfig"] = new JsonObject { ["aspectRatio"] = aspect, ["imageSize"] = size },
            },
        };
        using HttpClient http = new() { Timeout = TimeSpan.FromMinutes(5) };
        using HttpRequestMessage request = new(HttpMethod.Post, $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent")
        {
            Content = new StringContent(Json.Text(body), Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };
        request.Headers.Add("x-goog-api-key", key);
        using HttpResponseMessage response = http.Send(request);
        string text = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        if (!response.IsSuccessStatusCode) throw new ArtException($"Gemini answered {(int)response.StatusCode}: {Shorten(text)}");
        JsonObject result = JsonNode.Parse(text)!.AsObject();
        foreach (JsonNode? part in (result["candidates"]?[0]?["content"]?["parts"] as JsonArray) ?? [])
            if (part?["inlineData"] is JsonObject data)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
                File.WriteAllBytes(outPath, Convert.FromBase64String(data.Str("data", "")!));
                return $"wrote {outPath} ({data.Str("mimeType", "?")}), usage {result["usageMetadata"]?.ToJsonString() ?? "?"}";
            }
        throw new ArtException($"no image in the answer: {Shorten(text)}");
    }

    static string Key()
    {
        if (Environment.GetEnvironmentVariable("GEMINI_API_KEY") is { Length: > 0 } env) return env;
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "gemini-api.json");
        return File.Exists(file) && Json.Load(file).Str("api_key", null) is { Length: > 0 } key ? key
            : throw new ArtException("no Gemini API key: set GEMINI_API_KEY or put {\"api_key\": \"...\"} in ~/.config/gemini-api.json");
    }

    static string Mime(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        _ => "image/png",
    };

    static string Shorten(string text) => text.Length > 2000 ? text[..2000] + "..." : text;
}
