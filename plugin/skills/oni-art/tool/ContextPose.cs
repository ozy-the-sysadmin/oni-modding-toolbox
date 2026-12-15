using System.Text.Json.Nodes;
using SkiaSharp;

namespace OniArt;

/// <summary>Where a pose panel came back: returned px = S * sheet px + (Tx, Ty).</summary>
sealed record Registration(double S, double Tx, double Ty, string Note);

/// <summary>A pose panel of a context sheet: its elements, its place on the sheet, our render of it, its registration.</summary>
sealed class ContextPose
{
    public required List<PosedElement> Elements { get; init; }
    public required SKRectI Rect { get; init; }
    public required double Ox { get; init; }
    public required double Oy { get; init; }
    public required byte[] Rendered { get; init; }
    public Registration Registration { get; set; } = new(1, 0, 0, "");

    public int Width => Rect.Width;
    public int Height => Rect.Height;

    /// <summary>Sheet-px matrix of an element: panel origin + scale * element matrix.</summary>
    public Affine SheetMatrix(PosedElement e, double scale) => Affine.ScaleThenMove(scale, Rect.Left + Ox, Rect.Top + Oy) * e.M;

    /// <summary>Elements of this pose drawn as a mask over the panel.</summary>
    public bool[] Mask(string data, double scale, Func<PosedElement, bool> keep) => PoseRender.MaskOf(Elements, data, Width, Height, Ox, Oy, scale, keep);

    public byte[] Render(string data, double scale, Func<PosedElement, bool>? keep, Func<PosedElement, Sprite?>? sub) =>
        PoseRender.Render(Elements, data, Width, Height, Ox, Oy, scale, keep, sub, null, Keying.Key);

    /// <summary>The element an anchor names: symbol "s" and its occurrence "n" (front to back), or a job.js "part".</summary>
    public PosedElement Find(JsonObject anchor)
    {
        string? s = anchor.Str("s", null), part = anchor.Str("part", null);
        int n = (int)anchor.Num("n", 0);
        return Elements.FirstOrDefault(q => (s is null || q.S == s) && (part is null || q.Part == part) && (s is null || q.N == n))
            ?? throw new ArtException("anchor " + Json.Text(anchor) + " not found in the pose");
    }

    public static ContextPose Read(JsonObject d, string data, double scale)
    {
        double[] origin = Json.Nums(d["origin"]);
        List<PosedElement> els = PosedElement.ListOf(d.List("elements"));
        SKRectI rect = Sheet.Rect(Json.Nums(d["rect"]));
        return new()
        {
            Elements = els,
            Rect = rect,
            Ox = origin[0],
            Oy = origin[1],
            Rendered = PoseRender.Render(els, data, rect.Width, rect.Height, origin[0], origin[1], scale, null, null, null, Keying.Key),
        };
    }

    /// <summary>Bilinear sample (r, g, b) of the returned image at a sheet-space point, through the registration.</summary>
    public void Sample(byte[] px, int w, int h, double sx, double sy, double[] c)
    {
        Registration reg = Registration;
        double x = reg.S * sx + reg.Tx - 0.5, y = reg.S * sy + reg.Ty - 0.5;
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        double fx = x - x0, fy = y - y0;
        c[0] = c[1] = c[2] = 0;
        for (int k = 0; k < 4; k++)
        {
            int xx = Math.Clamp(x0 + (k & 1), 0, w - 1), yy = Math.Clamp(y0 + (k >> 1), 0, h - 1);
            double wgt = ((k & 1) == 1 ? fx : 1 - fx) * ((k >> 1) == 1 ? fy : 1 - fy);
            int i = (yy * w + xx) * 4;
            c[0] += wgt * px[i + 2];
            c[1] += wgt * px[i + 1];
            c[2] += wgt * px[i];
        }
    }
}
