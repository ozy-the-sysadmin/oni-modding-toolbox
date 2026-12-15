#:property TargetFramework=net10.0
// PreToolUse guard for Oxygen Not Included mod work: reads the hook's JSON on stdin and answers with a permission
// decision on stdout; silent when nothing applies. Run with dotnet, the same on Windows and Linux.
//  - Writing Debug.LogError into C# is denied: the game treats an error log line as a crash and opens its crash screen.
//  - A build that deploys into the player's real game profile (-p:Deploy=true without -p:OniUserDir) asks first:
//    deploying there is done only when the player asks for it; tests deploy into their own run home.
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

JsonElement call;
try
{
    call = JsonDocument.Parse(Console.In.ReadToEnd()).RootElement;
}
catch (JsonException)
{
    return;
}
string Field(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
JsonElement input = call.TryGetProperty("tool_input", out JsonElement i) ? i : default;

(string Decision, string Reason)? verdict = Field(call, "tool_name") switch
{
    "Write" or "Edit" when Field(input, "file_path").EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
        && Regex.IsMatch(Field(input, "content") + Field(input, "new_string"), @"Debug\.LogError\s*\(")
        => ("deny", "Debug.LogError makes Oxygen Not Included open its crash screen. Log a warning once instead (the mod's Log.WarnOnce, or Debug.LogWarning)."),
    "Bash" or "PowerShell" when Regex.IsMatch(Field(input, "command"), "Deploy=true", RegexOptions.IgnoreCase)
        && !Regex.IsMatch(Field(input, "command"), "OniUserDir=", RegexOptions.IgnoreCase)
        => ("ask", "This build deploys the mod into the player's real game profile (its mods/Dev folder). Only do that when the player asked for an install; tests deploy into their own run home."),
    _ => null,
};
if (verdict is { } v)
{
    JsonObject answer = new()
    {
        ["hookSpecificOutput"] = new JsonObject { ["hookEventName"] = "PreToolUse", ["permissionDecision"] = v.Decision, ["permissionDecisionReason"] = v.Reason },
    };
    Console.Write(answer.ToJsonString());
}
