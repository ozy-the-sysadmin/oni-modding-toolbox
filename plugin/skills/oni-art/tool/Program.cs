using System.CommandLine;
using System.Text;
using System.Text.Json;
using OniArt;

Console.OutputEncoding = Encoding.UTF8;

// A command body: an ArtException or a missing or unreadable file is one message and exit code 1, not a stack trace.
static int Guard(Func<string> body)
{
    try
    {
        Console.WriteLine(body());
        return 0;
    }
    catch (Exception e) when (e is ArtException or IOException or UnauthorizedAccessException or JsonException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

static string? Full(string? path) => path is null ? null : Path.GetFullPath(path);

// An input file that must exist, as a full path.
static string Existing(string path) => File.Exists(path) ? Path.GetFullPath(path) : throw new ArtException($"no such file: {path}");

static string Dir(string file) => Path.GetDirectoryName(Path.GetFullPath(file))!;

// --only a,b or --only a --only b: the ids to re-cut, the others kept (null: all).
static HashSet<string>? Ids(string[]? only)
{
    HashSet<string> ids = [.. (only ?? []).SelectMany(o => o.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))];
    return ids.Count == 0 ? null : ids;
}

static Option<string> Required(string name, string description) => new(name) { Description = description, Required = true };

static Option<string?> Optional(string name, string description) => new(name) { Description = description };

static Option<string[]> Only() => new("--only") { Description = "Re-cut only these ids (comma-separated or repeated); the others stay in the output folder", AllowMultipleArgumentsPerToken = true };

static Option<int> KeyLow() => new("--key-low") { Description = "Green dominance (G over max(R, B)) at or below which a pixel stays opaque", DefaultValueFactory = _ => 25 };

static Option<int> KeyHigh() => new("--key-high") { Description = "Green dominance at or above which a pixel is fully clear", DefaultValueFactory = _ => 100 };

const string LatestNote = " (default: the newest image in Downloads)";

RootCommand root = new("Art jobs for an image model (Gemini) in Oxygen Not Included mods: template and context sheets, cutting the returned image into game parts, rendering exported frames, the animated preview. The process: the oni-art skill.");

// ---------------------------------------------------------------- template
Option<string> templateJob = Required("--job", "The job file (<name>.job.json)");
Option<string?> templateOut = Optional("--out", "The folder for <name>.png and <name>.layout.json (default: the job's)");
Command template = new("template", "A sheet of empty green boxes beside the game's parts, for pieces with nothing around them (icons, stand-alone sprites)") { templateJob, templateOut };
template.SetAction(r => Guard(() => TemplateSheet.Write(Full(r.GetValue(templateJob))!, Full(r.GetValue(templateOut)) ?? Dir(r.GetValue(templateJob)!))));
root.Subcommands.Add(template);

// ---------------------------------------------------------------- cut
Option<string> cutLayout = Required("--layout", "The template's <name>.layout.json");
Option<string?> cutImage = Optional("--image", "The returned image" + LatestNote);
Option<string?> cutOut = Optional("--out", "The parts folder (default: parts next to the layout)");
Option<string[]> cutOnly = Only();
Option<int> cutKeyLow = KeyLow(), cutKeyHigh = KeyHigh();
Command cut = new("cut", "Cut the image returned for a template sheet into parts with their pivots") { cutLayout, cutImage, cutOut, cutOnly, cutKeyLow, cutKeyHigh };
cut.SetAction(r => Guard(() =>
{
    string layout = Existing(r.GetValue(cutLayout)!);
    string image = Full(r.GetValue(cutImage)) ?? Downloads.Latest();
    string output = Full(r.GetValue(cutOut)) ?? Path.Combine(Dir(layout), "parts");
    string name = Path.GetFileName(layout).Replace(".layout.json", "", StringComparison.Ordinal);
    Console.WriteLine($"cutting {image} by {name} into {output}");
    return BoxCut.Run(layout, image, output, Ids(r.GetValue(cutOnly)), r.GetValue(cutKeyLow), r.GetValue(cutKeyHigh)) + $"check: {Path.Combine(output, "_check.png")}";
}));
root.Subcommands.Add(cut);

// ---------------------------------------------------------------- key
Option<string> keyImage = Required("--image", "The image to key");
Option<string> keyOut = Required("--out", "The PNG to write");
Option<string?> keyBackground = Optional("--background", "Lay the result on this colour (#RRGGBB or a name such as white) instead of leaving it transparent");
Option<int> keyKeyLow = KeyLow(), keyKeyHigh = KeyHigh();
Command key = new("key", "Take the green out of a whole image (a concept, a single part)") { keyImage, keyOut, keyBackground, keyKeyLow, keyKeyHigh };
key.SetAction(r => Guard(() => KeyImage.Write(Full(r.GetValue(keyImage))!, Full(r.GetValue(keyOut))!, r.GetValue(keyBackground), r.GetValue(keyKeyLow), r.GetValue(keyKeyHigh))));
root.Subcommands.Add(key);

// ---------------------------------------------------------------- render
Option<string> renderData = Required("--data", "The export folder (data.json from ArtExport)");
Option<string> renderAnim = Required("--anim", "The anim to draw");
Option<string> renderFrames = new("--frames") { Description = "Frames, such as 0,4,8-12", DefaultValueFactory = _ => "0" };
Option<double> renderScale = new("--scale") { Description = "Pixels per anim unit", DefaultValueFactory = _ => 1 };
Option<string?> renderParts = Optional("--parts", "A parts folder whose parts replace the game's sprites of the same key");
Option<string> renderOut = Required("--out", "The PNG to write");
Command render = new("render", "Draw frames of an exported anim side by side") { renderData, renderAnim, renderFrames, renderScale, renderParts, renderOut };
render.SetAction(r => Guard(() => FrameRender.Write(Full(r.GetValue(renderData))!, r.GetValue(renderAnim)!, r.GetValue(renderFrames)!, r.GetValue(renderScale),
    Full(r.GetValue(renderParts)), Full(r.GetValue(renderOut))!)));
root.Subcommands.Add(render);

// ---------------------------------------------------------------- preview
Option<string> previewDir = Required("--dir", "The job's folder (where job.js is)");
Command preview = new("preview", "Write the animated preview page next to a job's job.js") { previewDir };
preview.SetAction(r => Guard(() => PreviewPage.WriteTo(Full(r.GetValue(previewDir))!)));
root.Subcommands.Add(preview);

// ---------------------------------------------------------------- context
Option<string> contextJob = Required("--job", "The context job (ctx.job.json) next to its job.js");
Option<string?> contextOut = Optional("--out", "The folder for <name>.png, <name>.context.json and <name>.poses.json (default: the job's)");
Command context = new("context", "Render the character as job.js poses it (headless Edge, Chrome or Chromium) on green, beside the target pictures") { contextJob, contextOut };
context.SetAction(r => Guard(() => ContextSheet.Write(Full(r.GetValue(contextJob))!, Full(r.GetValue(contextOut)) ?? Dir(r.GetValue(contextJob)!))));
root.Subcommands.Add(context);

// ---------------------------------------------------------------- cut-context
Option<string> ccContext = Required("--context", "The sheet's <name>.context.json");
Option<string?> ccImage = Optional("--image", "The returned image" + LatestNote);
Option<string?> ccOut = Optional("--out", "The parts folder (default: parts next to the context file)");
Option<string[]> ccOnly = Only();
Option<int> ccKeyLow = KeyLow(), ccKeyHigh = KeyHigh();
Command cutContext = new("cut-context", "Register the image returned for a context sheet to our render and cut the new parts out") { ccContext, ccImage, ccOut, ccOnly, ccKeyLow, ccKeyHigh };
cutContext.SetAction(r => Guard(() =>
{
    string contextFile = Existing(r.GetValue(ccContext)!);
    string image = Full(r.GetValue(ccImage)) ?? Downloads.Latest();
    string output = Full(r.GetValue(ccOut)) ?? Path.Combine(Dir(contextFile), "parts");
    Console.WriteLine($"cutting {image} by {Path.GetFileName(contextFile)} into {output}");
    return ContextCut.Run(contextFile, image, output, Ids(r.GetValue(ccOnly)), r.GetValue(ccKeyLow), r.GetValue(ccKeyHigh)) + $"check: {Path.Combine(output, "_check.png")}";
}));
root.Subcommands.Add(cutContext);

// ---------------------------------------------------------------- latest
Command latest = new("latest", "The newest image in the Downloads folder (what the owner just saved)");
latest.SetAction(_ => Guard(Downloads.Latest));
root.Subcommands.Add(latest);

return root.Parse(args).Invoke();
