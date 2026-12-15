using System.CommandLine;
using System.Globalization;
using System.Text;
using System.Text.Json;
using OniArt;
using OniDuplicants;

Console.OutputEncoding = Encoding.UTF8;

// A command body: an ArtException or a missing or unreadable file is one message and exit code 1, not a stack trace.
static int Guard(Func<string> body)
{
    try
    {
        Console.WriteLine(body());
        return 0;
    }
    catch (Exception e) when (e is ArtException or IOException or UnauthorizedAccessException or JsonException or HttpRequestException)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
}

static string Full(string path) => Path.GetFullPath(path);

static string Existing(string path) => File.Exists(path) ? Path.GetFullPath(path) : throw new ArtException($"no such file: {path}");

static string ExistingDir(string path) => Directory.Exists(path) ? Path.GetFullPath(path) : throw new ArtException($"no such folder: {path}");

// a,b or a repeated: the values, split.
static List<string> Listed(string[]? values) =>
    [.. (values ?? []).SelectMany(v => v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))];

static Option<string> Required(string name, string description) => new(name) { Description = description, Required = true };

static Option<string?> Optional(string name, string description) => new(name) { Description = description };

static Option<T> Valued<T>(string name, string description, T value) => new(name) { Description = description, DefaultValueFactory = _ => value };

static Option<bool> Flag(string name, string description) => new(name) { Description = description };

static Option<string[]> Many(string name, string description) => new(name) { Description = description, AllowMultipleArgumentsPerToken = true };

static Argument<string[]> Files() => new("files") { Description = "The PNG files, changed in place", Arity = ArgumentArity.OneOrMore };

const string DataHelp = "The Duplicant export (ArtExport: data.json with idle_default, ladder_ladder_0_1_loop, ladder_dig_loop, and the sprites)";

RootCommand root = new("New Duplicant art for Oxygen Not Included mods: hairstyles (template sheet, cut, layered PSD mannequins and their read-back, the front split, repairs, colour variants), catalog faces (sheet, cut, 128 px icons), and one approved Gemini call. The process: the oni-duplicants skill.");

// ---------------------------------------------------------------- hair-sheet
Option<string> hsData = Required("--data", DataHelp);
Option<string> hsOut = Required("--out", "The folder for <name>.png and <name>.layout.json");
Option<string> hsName = Valued("--name", "The sheet's name", "hair-sheet");
Option<int> hsCount = Valued("--count", "Empty triples to fill", 4);
Option<double> hsScale = Valued("--scale", "Sheet pixels per anim unit", 0.8);
Option<double> hsChin = Valued("--chin-y", "The chin line in hair space", 140.0);
Option<bool> hsGreen = Flag("--green", "Green cells with a darker-green Duplicant and a dashed chin (older sheets) instead of white cells on a grey page with a grey outline");
Option<bool> hsHeadOnly = Flag("--head-only", "Only the head's outline, nothing below the chin");
Option<int> hsHeadExtra = Valued("--head-only-extra", "Sheet pixels the head-only cut moves down", 0);
Option<bool> hsFace = Flag("--face", "With --head-only: the game's eyes and mouth in the guide colour (front and profile), so the image model draws the turn");
Option<bool> hsSolid = Flag("--solid-body", "Keep the body solid below the chin (else only outlined, so long hair is drawn whole)");
Option<string[]> hsRefs = Many("--ref", "A reference triple, folder,style[,label]: a parts folder (<style>_front, _back, _profile) or an export of a game hair symbol (<style>_0, _1, _2); repeat, two a row");
Option<string?> hsTitle = Optional("--title", "The title line");
Option<string?> hsSub = Optional("--subtitle", "The line under the title");
Command hairSheet = new("hair-sheet", "A template sheet of hairstyle triples (front, back, profile) for an image model") { hsData, hsOut, hsName, hsCount, hsScale, hsChin, hsGreen, hsHeadOnly, hsHeadExtra, hsFace, hsSolid, hsRefs, hsTitle, hsSub };
hairSheet.SetAction(r => Guard(() => HairSheet.Write(ExistingDir(r.GetValue(hsData)!), [.. (r.GetValue(hsRefs) ?? []).Select(HairReference.Parse)],
    new(r.GetValue(hsCount), r.GetValue(hsScale), r.GetValue(hsChin), r.GetValue(hsGreen), r.GetValue(hsHeadOnly), r.GetValue(hsHeadExtra), r.GetValue(hsFace),
        r.GetValue(hsSolid), r.GetValue(hsTitle), r.GetValue(hsSub)), Full(r.GetValue(hsOut)!), r.GetValue(hsName)!)));
root.Subcommands.Add(hairSheet);

// ---------------------------------------------------------------- hair-cut
Option<string> hcLayout = Required("--layout", "The sheet's <name>.layout.json");
Option<string> hcImage = Required("--image", "The returned image");
Option<string> hcOut = Required("--out", "The parts folder (parts merge into what is there)");
Option<string> hcPrefix = Required("--prefix", "Prefix of the part ids: <prefix>_t01_front ...");
Option<bool> hcGreen = Flag("--green", "The sheet has green cells (made with hair-sheet --green)");
Option<int> hcSpeck = Valued("--min-speck", "Pieces smaller than this many pixels go", 40);
Option<int> hcEnclosed = Valued("--enclosed-area", "Enclosed background of at least this many template pixels goes (a face hole); smaller is a highlight and stays", 1000);
Command hairCut = new("hair-cut", "Cut the hairstyle triples out of a returned hair sheet") { hcLayout, hcImage, hcOut, hcPrefix, hcGreen, hcSpeck, hcEnclosed };
hairCut.SetAction(r => Guard(() => HairCut.Run(Existing(r.GetValue(hcLayout)!), Existing(r.GetValue(hcImage)!), Full(r.GetValue(hcOut)!), r.GetValue(hcPrefix)!,
    r.GetValue(hcGreen), r.GetValue(hcSpeck), r.GetValue(hcEnclosed))));
root.Subcommands.Add(hairCut);

// ---------------------------------------------------------------- mannequin
Option<string> mqData = Required("--data", DataHelp);
Option<string> mqParts = Required("--parts", "The cut (or read-back) parts folder");
Option<string> mqOut = Required("--out", "The folder for <style>.psd, <style>.fit.json and previews/<style>.png");
Option<string[]> mqStyles = Many("--style", "Styles to make, style or style=label (default: every style of the parts folder)");
Command mannequin = new("mannequin", "Layered PSD mannequins for fitting hairstyles by hand") { mqData, mqParts, mqOut, mqStyles };
mannequin.SetAction(r => Guard(() =>
{
    HairSpace space = HairSpace.Open(ExistingDir(r.GetValue(mqData)!));
    string parts = ExistingDir(r.GetValue(mqParts)!), output = Full(r.GetValue(mqOut)!);
    List<string> styles = Listed(r.GetValue(mqStyles));
    if (styles.Count == 0) styles = PartImages.Styles(parts, "_front", "_back", "_profile");
    return string.Join(Environment.NewLine, styles.Select(s => s.Split('=', 2)).Select(s => Mannequin.Write(space, parts, s[0], s.Length > 1 ? s[1] : s[0], output)));
}));
root.Subcommands.Add(mannequin);

// ---------------------------------------------------------------- read-psd
Option<string> rpPsd = Required("--psd", "An arranged mannequin PSD, or a folder of them");
Option<string> rpOut = Required("--out", "The parts folder (parts merge into what is there)");
Command readPsd = new("read-psd", "Read the hair layers of arranged mannequins back into parts") { rpPsd, rpOut };
readPsd.SetAction(r => Guard(() => ReadBack.Run(Full(r.GetValue(rpPsd)!), Full(r.GetValue(rpOut)!))));
root.Subcommands.Add(readPsd);

// ---------------------------------------------------------------- head-split
Option<string> spData = Required("--data", DataHelp);
Option<string> spParts = Required("--parts", "The parts folder with whole fronts");
Option<string> spOut = Required("--out", "The layered parts folder");
Option<string[]> spStyles = Many("--style", "Styles to split (default: every style with a front)");
Command headSplit = new("head-split", "Split front hair by the head's outline into _front (over the head) and _front_low (behind the body); back and profile copied") { spData, spParts, spOut, spStyles };
headSplit.SetAction(r => Guard(() => HeadSplit.Run(ExistingDir(r.GetValue(spData)!), ExistingDir(r.GetValue(spParts)!), Listed(r.GetValue(spStyles)), Full(r.GetValue(spOut)!))));
root.Subcommands.Add(headSplit);

// ---------------------------------------------------------------- pad-fronts
Option<string> pfData = Required("--data", DataHelp);
Option<string> pfParts = Required("--parts", "The layered parts folder");
Option<double> pfBand = Valued("--band", "Units of behind-body hair along the head's outline copied into the front", (double)FrontRule.SplitBand);
Command padFronts = new("pad-fronts", "Copy the behind-body hair along the head's outline into the over-head front, once per front (padded.json)") { pfData, pfParts, pfBand };
padFronts.SetAction(r => Guard(() => PadFronts.Run(ExistingDir(r.GetValue(pfData)!), ExistingDir(r.GetValue(pfParts)!), r.GetValue(pfBand))));
root.Subcommands.Add(padFronts);

// ---------------------------------------------------------------- repairs
Option<int> ffRadius = Valued("--radius", "How far to look for a solid pixel", 3);
Argument<string[]> ffFiles = Files();
Command fixFringe = new("fix-fringe", "Olive edge pixels take the colour of the nearest solid pixel") { ffRadius, ffFiles };
fixFringe.SetAction(r => Guard(() => InPlace.Apply(r.GetValue(ffFiles)!.Select(Existing), (px, w, h) => FixFringe.Fix(px, w, h, r.GetValue(ffRadius)))));
root.Subcommands.Add(fixFringe);

Argument<string[]> dgFiles = Files();
Command degreen = new("degreen", "Green-tinted pixels take the colour of the nearest untinted one (styles with no green in them)") { dgFiles };
degreen.SetAction(r => Guard(() => InPlace.Apply(r.GetValue(dgFiles)!.Select(Existing), Degreen.Fix)));
root.Subcommands.Add(degreen);

Option<string?> rsSkin = Optional("--skin", "The skin colour (default: each image's most common warm opaque colour)");
Option<int> rsTol = Valued("--tolerance", "Largest sum of channel differences still counted as skin", 60);
Argument<string[]> rsFiles = Files();
Command removeSkin = new("remove-skin", "Skin painted with the hair (a bald scalp) becomes transparent") { rsSkin, rsTol, rsFiles };
removeSkin.SetAction(r => Guard(() => InPlace.Apply(r.GetValue(rsFiles)!.Select(Existing), (px, w, h) =>
    RemoveSkin.Fix(px, w, h, r.GetValue(rsSkin) is string s ? Sheet.ParseColor(s) : null, r.GetValue(rsTol), Console.WriteLine))));
root.Subcommands.Add(removeSkin);

Option<double> olWidth = Valued("--width", "Outline width in pixels", 2.5);
Option<string> olColour = Valued("--colour", "Outline colour", "#2a1e12");
Argument<string[]> olFiles = Files();
Command outline = new("outline", "A Klei-like dark outline just inside the silhouette (and around holes)") { olWidth, olColour, olFiles };
outline.SetAction(r => Guard(() => InPlace.Apply(r.GetValue(olFiles)!.Select(Existing), (px, w, h) => Outline.Fix(px, w, h, r.GetValue(olWidth), Sheet.ParseColor(r.GetValue(olColour)!)))));
root.Subcommands.Add(outline);

Option<string> bfParts = Required("--parts", "The parts folder");
Option<string?> bfOut = Optional("--out", "The folder for <style>_front_fill.png (default: the parts folder)");
Option<double> bfCentre = Valued("--centre-x", "The head's centre line in hair space", -30.0);
Command backFill = new("back-fill", "Fill the gaps inside each front hairstyle with its dark shade: <style>_front_fill.png") { bfParts, bfOut, bfCentre };
backFill.SetAction(r => Guard(() => BackFill.Run(ExistingDir(r.GetValue(bfParts)!), Full(r.GetValue(bfOut) ?? r.GetValue(bfParts)!), r.GetValue(bfCentre))));
root.Subcommands.Add(backFill);

Option<string> rcParts = Required("--parts", "The (layered) parts folder");
Option<string[]> rcStyles = new("--styles") { Description = "The styles to colour, comma-separated or repeated", Required = true, AllowMultipleArgumentsPerToken = true };
Option<string> rcOut = Required("--out", "The folder for <part>__<colour>.png and colors.js");
Option<string?> rcPalette = Optional("--palette", "A palette file { \"name\": [\"#shadow\", \"#mid\", \"#highlight\"], ... } (default: nine hair colours)");
Command recolor = new("recolor", "Hair colour variants: lightness mapped onto a three-stop palette") { rcParts, rcStyles, rcOut, rcPalette };
recolor.SetAction(r => Guard(() => Recolor.Run(ExistingDir(r.GetValue(rcParts)!), Listed(r.GetValue(rcStyles)), Full(r.GetValue(rcOut)!),
    r.GetValue(rcPalette) is string p ? Existing(p) : null)));
root.Subcommands.Add(recolor);

// ---------------------------------------------------------------- catalog faces
static Option<int> Pairs() => Valued("--pairs", "Pairs (render, face) per row", 3);
const string IdsHelp = "The Duplicant ids in sheet order: the face sheet's .json, or A,B,C";

Option<string> fsRenders = Required("--renders", "The folder of game renders, <ID>.png");
Option<string> fsIds = Required("--ids", IdsHelp);
Option<string> fsOut = Required("--out", "The sheet PNG to write (its ids go beside it as .json)");
Option<int> fsPairs = Pairs();
Option<string> fsSkin = Valued("--skin-at", "The render pixel x,y whose colour is the skin", "300,560");
Command faceSheet = new("face-sheet", "A sheet of each Duplicant's render beside a blank catalog head in its skin colour") { fsRenders, fsIds, fsOut, fsPairs, fsSkin };
faceSheet.SetAction(r => Guard(() =>
{
    int[] at = [.. r.GetValue(fsSkin)!.Split(',').Select(v => int.Parse(v, CultureInfo.InvariantCulture))];
    if (at.Length != 2) throw new ArtException("--skin-at is x,y");
    return FaceSheet.Write(ExistingDir(r.GetValue(fsRenders)!), FaceIds.Parse(r.GetValue(fsIds)!), r.GetValue(fsPairs), (at[0], at[1]), Full(r.GetValue(fsOut)!));
}));
root.Subcommands.Add(faceSheet);

Option<string> cfSheet = Required("--sheet", "The returned face sheet");
Option<string> cfIds = Required("--ids", IdsHelp);
Option<string> cfOut = Required("--out", "The folder for <ID>.png");
Option<int> cfPairs = Pairs();
Command cutFaces = new("cut-faces", "Cut each face of a returned face sheet, trimmed, for review") { cfSheet, cfIds, cfOut, cfPairs };
cutFaces.SetAction(r => Guard(() => CutFaces.Run(Existing(r.GetValue(cfSheet)!), FaceIds.Parse(r.GetValue(cfIds)!), r.GetValue(cfPairs), Full(r.GetValue(cfOut)!))));
root.Subcommands.Add(cutFaces);

Option<string> icSheet = Required("--sheet", "The returned face sheet");
Option<string> icIds = Required("--ids", IdsHelp);
Option<string> icOut = Required("--out", "The folder for dreamicon_<id>.png");
Option<int> icPairs = Pairs();
Option<string[]> icClose = Many("--close", "Ids whose art reaches the bottom edge: a black band closes it");
Command icons = new("icons", "The game's 128 px catalog icon (dreamIcon) of each face of a returned face sheet") { icSheet, icIds, icOut, icPairs, icClose };
icons.SetAction(r => Guard(() => CatalogIcon.Run(Existing(r.GetValue(icSheet)!), FaceIds.Parse(r.GetValue(icIds)!), r.GetValue(icPairs), Full(r.GetValue(icOut)!),
    Listed(r.GetValue(icClose)).ToHashSet(StringComparer.OrdinalIgnoreCase))));
root.Subcommands.Add(icons);

// ---------------------------------------------------------------- generate
Option<string> gnPrompt = Required("--prompt", "The prompt text file");
Option<string[]> gnImages = Many("--image", "Images sent after the prompt, in this order (repeat)");
Option<string> gnOut = Required("--out", "The image to write");
Option<string> gnModel = Valued("--model", "The model", Gemini.DefaultModel);
Option<string> gnAspect = Valued("--aspect", "Aspect ratio of the answer", "3:2");
Option<string> gnSize = Valued("--size", "Image size of the answer", "2K");
Option<bool> gnConfirmed = Flag("--confirmed", "The owner approved this call (without it nothing is sent)");
Command generate = new("generate", "One Gemini image call; refused without --confirmed") { gnPrompt, gnImages, gnOut, gnModel, gnAspect, gnSize, gnConfirmed };
generate.SetAction(r => Guard(() => Gemini.Generate(Full(r.GetValue(gnPrompt)!), [.. (r.GetValue(gnImages) ?? []).Select(Full)], Full(r.GetValue(gnOut)!),
    r.GetValue(gnModel)!, r.GetValue(gnAspect)!, r.GetValue(gnSize)!, r.GetValue(gnConfirmed))));
root.Subcommands.Add(generate);

return root.Parse(args).Invoke();
