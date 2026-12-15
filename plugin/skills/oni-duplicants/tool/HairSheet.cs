using System.Text.Json.Nodes;
using OniArt;
using SkiaSharp;

namespace OniDuplicants;

/// <summary>What the hair sheet looks like.</summary>
/// <param name="Count">Empty triples to fill.</param>
/// <param name="Scale">Sheet pixels per anim unit.</param>
/// <param name="ChinY">The chin line, hair space.</param>
/// <param name="Green">Green cells and a darker-green figure (older sheets) instead of white cells and a grey outline.</param>
/// <param name="HeadOnly">Only the head's outline, nothing below the chin; HeadOnlyExtra moves that line down.</param>
/// <param name="HeadOnlyExtra">Sheet pixels the head-only cut moves down.</param>
/// <param name="Face">Eyes and mouth painted into the head guide (front and profile).</param>
/// <param name="SolidBody">The body stays solid below the chin (else only outlined, so long hair is drawn whole).</param>
/// <param name="Title">The sheet's title line (null: the default).</param>
/// <param name="Subtitle">The line under it (null: the default for the mode).</param>
sealed record HairSheetOptions(int Count, double Scale, double ChinY, bool Green, bool HeadOnly, int HeadOnlyExtra, bool Face, bool SolidBody,
    string? Title, string? Subtitle);

/// <summary>A reference triple: a style's three hair views from a parts or export folder.</summary>
sealed record HairReference(string Dir, string Style, string Label)
{
    /// <summary>"folder,style,label".</summary>
    public static HairReference Parse(string text)
    {
        string[] p = text.Split(',', 3, StringSplitOptions.TrimEntries);
        if (p.Length < 2) throw new ArtException($"a reference is folder,style[,label], not {text}");
        return new(Path.GetFullPath(p[0]), p[1], p.Length > 2 ? p[2] : p[1]);
    }

    /// <summary>
    /// The sprites of one view, drawn in this order: a cut or fitted style (&lt;style&gt;_front_low then
    /// &lt;style&gt;_front), or a game hair symbol exported by frame (&lt;symbol&gt;_0, _1, _2).
    /// </summary>
    public IEnumerable<Sprite> View(int v)
    {
        string name = Style + "_" + HairSpace.Views[v];
        Sprite? main = Sprites.Get(Dir, name), low = Sprites.Get(Dir, name + "_low");
        if (main is null && low is null) main = Sprites.Get(Dir, Style + "_" + v);
        if (main is null && low is null) throw new ArtException($"no {name} nor {Style}_{v} in {Dir}");
        if (low is not null) yield return low;
        if (main is not null) yield return main;
    }
}

/// <summary>
/// "hair-sheet": the template an image model fills with new hairstyles. Reference triples first (the game's hair or
/// approved ones of ours on the coloured Duplicant), then empty triples (front, back, profile) with the Duplicant as a
/// guide, all in hair space on the same canvas. Writes &lt;name&gt;.png and &lt;name&gt;.layout.json (hair-cut reads it).
/// </summary>
static class HairSheet
{
    static readonly double[] Canvas = [-170, -130, 130, 280];
    const int Margin = 16, Inner = 6, Pad = 8, LabelH = 20, TripleGap = 36, RowGap = 18, PerRow = 2;

    public static string Write(string dataDir, IReadOnlyList<HairReference> refs, HairSheetOptions o, string outDir, string name)
    {
        HairSpace space = HairSpace.Open(dataDir);
        double[] cv = Canvas;
        double s = o.Scale;
        int cw = (int)Math.Round((cv[2] - cv[0]) * s), ch = (int)Math.Round((cv[3] - cv[1]) * s);
        int tw = 3 * cw + 2 * Inner + 2 * Pad, th = LabelH + ch + 2 * Pad;
        int refRows = (refs.Count + PerRow - 1) / PerRow, top = Margin + 44;
        int W = 2 * Margin + PerRow * tw + (PerRow - 1) * TripleGap;
        int H = top + (refRows + (o.Count + PerRow - 1) / PerRow) * (th + RowGap) + Margin;
        SKColor guide = o.Green ? new(0, 184, 0) : new(196, 196, 196);
        int chinRow = (int)Math.Round((o.ChinY - cv[1]) * s);
        Figure[] coloured = new Figure[3], guides = new Figure[3];
        for (int v = 0; v < 3; v++)
        {
            coloured[v] = Figure.Render(space, v, cv, s, null);
            guides[v] = Figure.Render(space, v, cv, s, guide);
            if (o.HeadOnly)
            {
                int row = chinRow + o.HeadOnlyExtra;
                Figure whole = guides[v].Copy();
                guides[v].HeadOnly(row, 2);
                if (o.Face && v != 1) guides[v].PaintFace(coloured[v], whole, row - (int)Math.Round(56 * s), guide);
            }
            else if (!o.SolidBody) guides[v].OutlineBelow(chinRow, 2);
        }

        using SKBitmap sheet = Raster.Surface(W, H);
        using SKCanvas g = new(sheet);
        g.Clear(o.Green ? SKColors.White : new SKColor(150, 150, 150));
        Text.Draw(g, o.Title ?? "Oxygen Not Included - Duplicant hairstyles. Each frame = ONE hairstyle seen front, back, profile.", Margin, Margin, 16, true, SKColors.Black);
        Text.Draw(g, o.Subtitle ?? DefaultSubtitle(o), Margin, Margin + 24, 12, false, SKColors.Black);
        using SKPaint frame = Stroke(new(60, 60, 60), 2, false), chin = Stroke(new(0, 144, 0), 3, true), chinRef = Stroke(new(140, 140, 140), 2, true);
        float chinOffset = (float)((o.ChinY - cv[1]) * s);

        (int X, int Y) Origin(int k) => (Margin + k % PerRow * (tw + TripleGap), top + k / PerRow * (th + RowGap));
        SKRectI Cell(int ox, int oy, int v) => SKRectI.Create(ox + Pad + v * (cw + Inner), oy + LabelH + Pad, cw, ch);
        void Place(Figure f, SKRectI r)
        {
            using SKBitmap b = Raster.FromPixels(f.Px, f.W, f.H);
            Raster.Place(g, b, r.Left, r.Top);
        }

        for (int k = 0; k < refs.Count; k++)
        {
            (int ox, int oy) = Origin(k);
            g.DrawRect(ox, oy, tw, th, frame);
            Text.Draw(g, refs[k].Label, ox + Pad, oy + 3, 11, true, Sheet.DimText);
            for (int v = 0; v < 3; v++)
            {
                SKRectI r = Cell(ox, oy, v);
                Sheet.Fill(g, r, Sheet.ReferenceBack);
                g.Save();
                g.ClipRect(r);
                Place(coloured[v], r);
                Affine view = Affine.ScaleThenMove(s, r.Left - cv[0] * s, r.Top - cv[1] * s);
                foreach (Sprite hair in refs[k].View(v)) Sprites.Draw(g, hair, Affine.Identity, view);
                g.Restore();
                g.DrawLine(r.Left, r.Top + chinOffset, r.Left + cw, r.Top + chinOffset, chinRef);
                Text.Draw(g, HairSpace.Views[v], r.Left + 3, r.Top + 3, 11, true, Sheet.DimText);
            }
        }
        JsonArray slots = [];
        for (int n = 1; n <= o.Count; n++)
        {
            (int ox, int oy) = Origin(refRows * PerRow + n - 1);
            g.DrawRect(ox, oy, tw, th, frame);
            Text.Draw(g, $"NEW {n}", ox + Pad, oy + 3, 11, true, SKColors.Black);
            for (int v = 0; v < 3; v++)
            {
                SKRectI r = Cell(ox, oy, v);
                Sheet.Fill(g, r, o.Green ? new SKColor(0, 255, 0) : SKColors.White);
                Place(guides[v], r);
                if (o.Green) g.DrawLine(r.Left, r.Top + chinOffset, r.Left + cw, r.Top + chinOffset, chin);
                slots.Add(new JsonObject
                {
                    ["id"] = $"t{n:D2}_{HairSpace.Views[v]}",
                    ["label"] = $"NEW {n} {HairSpace.Views[v]}",
                    ["rect"] = new JsonArray(r.Left, r.Top, cw, ch),
                    ["canvas"] = new JsonArray([.. cv.Select(c => JsonValue.Create(c))]),
                });
            }
        }
        Directory.CreateDirectory(outDir);
        Raster.SavePng(sheet, Path.Combine(outDir, name + ".png"));
        Json.Write(Path.Combine(outDir, name + ".layout.json"), new JsonObject
        {
            ["name"] = name,
            ["template"] = name + ".png",
            ["width"] = W,
            ["height"] = H,
            ["scale"] = s,
            ["density"] = 1.0,
            ["slots"] = slots,
        });
        return $"{name}.png {W}x{H}, {o.Count} triples, {refs.Count} references";
    }

    static string DefaultSubtitle(HairSheetOptions o) => o.Green
        ? "Dark green = the Duplicant. Dashed line = chin. Hair may be short, or long below the chin."
        : o.HeadOnly && o.Face
            ? "Grey outline = the Duplicant's head, eyes and mouth (guide only). Front view is turned slightly to the right, like the references."
            : "Grey outline = the Duplicant (guide only). Front view is turned slightly to the right, like the references.";

    // GDI+'s dash: three widths drawn, one left out.
    static SKPaint Stroke(SKColor c, float width, bool dashed) => new()
    {
        Color = c,
        StrokeWidth = width,
        Style = SKPaintStyle.Stroke,
        IsAntialias = true,
        PathEffect = dashed ? SKPathEffect.CreateDash([3 * width, width], 0) : null,
    };
}
