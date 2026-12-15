using OniArt;
using SkiaSharp;

namespace OniDuplicants;

/// <summary>
/// The bald Duplicant of one hair view, drawn in hair space on a canvas [x0, y0, x1, y1] (anim units), and the guide
/// shapes the hair sheet makes of it: outlined below the chin, head only, the face painted in.
/// </summary>
sealed class Figure
{
    public int W { get; }
    public int H { get; }
    public byte[] Px { get; }

    Figure(byte[] px, int w, int h)
    {
        Px = px;
        W = w;
        H = h;
    }

    /// <summary>tint: every pixel takes this colour, alpha kept (a guide silhouette); null keeps the colours.</summary>
    public static Figure Render(HairSpace space, int view, double[] cv, double scale, SKColor? tint)
    {
        int w = (int)Math.Round((cv[2] - cv[0]) * scale), h = (int)Math.Round((cv[3] - cv[1]) * scale);
        List<HairElement> els = space.Frame(view);
        Affine to = Affine.ScaleThenMove(scale, -cv[0] * scale, -cv[1] * scale);
        byte[] px = PartImages.Render(w, h, to, [.. Enumerable.Range(0, els.Count).Reverse().Select(i => els[i])
            .Where(e => !HairSpace.HairSymbols.Contains(e.Symbol)).Select(e => (space.Sprite(e.Key), e.M))]);
        if (tint is SKColor c)
            for (int i = 0; i < px.Length; i += 4)
                if (px[i + 3] > 0) (px[i], px[i + 1], px[i + 2]) = (c.Blue, c.Green, c.Red);
        return new(px, w, h);
    }

    public Figure Copy() => new((byte[])Px.Clone(), W, H);

    bool Solid(int x, int y) => x >= 0 && y >= 0 && x < W && y < H && Px[(y * W + x) * 4 + 3] >= 128;

    /// <summary>From row down, only the outline (width px) is kept: long hair drawn there shows whole.</summary>
    public void OutlineBelow(int row, int width)
    {
        byte[] src = (byte[])Px.Clone();
        bool Was(int x, int y) => x >= 0 && y >= 0 && x < W && y < H && src[(y * W + x) * 4 + 3] >= 128;
        for (int y = Math.Max(0, row); y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!Was(x, y)) continue;
                bool edge = false;
                for (int dy = -width; dy <= width && !edge; dy++)
                    for (int dx = -width; dx <= width && !edge; dx++) edge = !Was(x + dx, y + dy);
                if (!edge) Clear((y * W + x) * 4);
            }
    }

    /// <summary>The head as an outline only, nothing from row down, and only the largest piece (no hand beside it).</summary>
    public void HeadOnly(int row, int width)
    {
        OutlineBelow(0, width);
        for (int y = Math.Max(0, row); y < H; y++)
            for (int x = 0; x < W; x++) Clear((y * W + x) * 4);
        int[] label = new int[W * H];
        int id = 0, best = 0, bestN = 0;
        Stack<int> stack = new();
        for (int i = 0; i < W * H; i++)
        {
            if (label[i] != 0 || !Solid(i % W, i / W)) continue;
            id++;
            int n = 0;
            label[i] = id;
            stack.Push(i);
            while (stack.Count > 0)
            {
                int q = stack.Pop(), qx = q % W, qy = q / W;
                n++;
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int nx = qx + dx, ny = qy + dy;
                        if (!Solid(nx, ny) || label[ny * W + nx] != 0) continue;
                        label[ny * W + nx] = id;
                        stack.Push(ny * W + nx);
                    }
            }
            if (n > bestN) (bestN, best) = (n, id);
        }
        for (int i = 0; i < W * H; i++)
            if (label[i] != 0 && label[i] != best) Clear(i * 4);
    }

    /// <summary>
    /// The face (eyes, mouth) of the coloured figure painted in the guide colour above row, so the turn of the front
    /// view and the direction of the profile are visible: dark pixels at least 4 px inside the whole silhouette.
    /// </summary>
    public void PaintFace(Figure coloured, Figure whole, int row, SKColor guide)
    {
        for (int y = 0; y < Math.Min(row, coloured.H); y++)
            for (int x = 0; x < coloured.W; x++)
            {
                int i = (y * W + x) * 4;
                if (coloured.Px[i + 3] < 128 || Masks.Luma(coloured.Px, i) > 70) continue;
                bool inside = true;
                for (int dy = -4; dy <= 4 && inside; dy++)
                    for (int dx = -4; dx <= 4 && inside; dx++) inside = whole.Solid(x + dx, y + dy);
                if (inside) (Px[i], Px[i + 1], Px[i + 2], Px[i + 3]) = (guide.Blue, guide.Green, guide.Red, 255);
            }
    }

    void Clear(int i) => Px[i] = Px[i + 1] = Px[i + 2] = Px[i + 3] = 0;
}
