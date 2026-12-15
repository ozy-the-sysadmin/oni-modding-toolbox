using System.Text.Json.Nodes;
using OniArt;

namespace OniDuplicants;

/// <summary>An element of an exported frame, its matrix taken into the hair's own space.</summary>
sealed record HairElement(string Symbol, int Frame, Affine M)
{
    public string Key => Symbol + "_" + Frame;
}

/// <summary>
/// The three hair views of a Duplicant export (ArtExport's data.json and sprites): the game picks the hair view by the
/// frame of snapto_hair, 0 front three-quarter (idle), 1 back (ladder climb), 2 profile (ladder dig). Every element is
/// returned in the hair's space (the inverse of the snapto_hair matrix applied), where hair parts are drawn.
/// </summary>
sealed class HairSpace
{
    public static readonly string[] Views = ["front", "back", "profile"];
    static readonly string[] Anims = ["idle_default", "ladder_ladder_0_1_loop", "ladder_dig_loop"];

    /// <summary>Hair and hat symbols: a bald Duplicant leaves them out.</summary>
    public static readonly HashSet<string> HairSymbols = ["snapto_hair", "snapto_hat_hair", "snapto_hat"];

    readonly JsonObject anims;

    public string Dir { get; }

    HairSpace(string dir, JsonObject anims)
    {
        Dir = dir;
        this.anims = anims;
    }

    public static HairSpace Open(string dir)
    {
        string path = Path.Combine(dir, "data.json");
        if (!File.Exists(path)) throw new ArtException($"no data.json in {dir}: export the Duplicant with ArtExport first");
        JsonObject anims = Json.Obj(Json.Load(path)["anims"]);
        foreach (string a in Anims)
            if (anims[a] is null) throw new ArtException($"the export {dir} lacks the anim {a} (export anim_loco_new_kanim and anim_loco_ladder_kanim's anims)");
        return new(dir, anims);
    }

    JsonArray FramesOf(int view) => Json.Obj(anims[Anims[view]])["frames"] as JsonArray ?? throw new ArtException($"anim {Anims[view]} has no frames");

    public int FrameCount(int view) => FramesOf(view).Count;

    /// <summary>A frame's elements, front to back, in hair space.</summary>
    public List<HairElement> Frame(int view, int index = 0)
    {
        List<(string S, int F, Affine M)> els = [.. FramesOf(view)[index]!.AsArray().Select(e =>
        {
            JsonArray a = e!.AsArray();
            return (Json.AsString(a[0]!), (int)Json.Number(a[1]), new Affine(Json.Number(a[2]), Json.Number(a[3]), Json.Number(a[4]),
                Json.Number(a[5]), Json.Number(a[6]), Json.Number(a[7])));
        })];
        int hair = els.FindIndex(e => e.S == "snapto_hair");
        if (hair < 0) throw new ArtException($"frame {index} of {Anims[view]} has no snapto_hair");
        Affine inverse = els[hair].M.Inverse();
        return [.. els.Select(e => new HairElement(e.S, e.F, inverse * e.M))];
    }

    public Sprite? Sprite(string key) => Sprites.Get(Dir, key);

    /// <summary>The head shape of the front view: the split between the two hair layers follows its outline.</summary>
    public (Sprite Sprite, Affine M) Head()
    {
        HairElement head = Frame(0).FirstOrDefault(e => e.Symbol == "snapto_headshape") ?? throw new ArtException("the front view has no snapto_headshape");
        return (Sprite(head.Key) ?? throw new ArtException($"sprite {head.Key} missing from {Dir}"), head.M);
    }
}
