namespace OniDuplicants;

/// <summary>
/// Where front-view hair goes. The game draws a hairstyle as one symbol over head and body, so long hair would cover
/// the shirt: the front is split into the game's hair layer (over the head) and a second layer behind the whole body.
/// A hair pixel stays over the body when it lies on the head, or within a band of its outline (so the head's own
/// contour never shows between the two parts), except in the middle of the face (the head eroded by FaceInner) below
/// the mouth line, where a beard or a band under the face gap goes behind. A lock that runs down without a gap from the
/// hair at the mouth line stays over.
/// </summary>
static class FrontRule
{
    /// <summary>The mouth line, in hair space (anim units, y down).</summary>
    public const double MouthLineY = 80;

    /// <summary>"Middle of the face": more than this many units inside the head outline.</summary>
    public const int FaceInner = 12;

    /// <summary>The over-head part overlaps the split by this many units.</summary>
    public const int SplitBand = 5;

    /// <summary>
    /// The rule on a grid whose row y lies at hair-space height uy(y). head: the head's pixels; hair (optional): the
    /// whole front hair, for the lock test; band and inner in grid pixels.
    /// </summary>
    public static bool[] OverHead(byte[] head, byte[]? hair, int w, int h, Func<int, double> uy, int band, int inner)
    {
        bool[] m = Masks.Alpha(head, w * h, 0);
        bool[] near = Masks.Dilate(m, w, h, band);
        bool[] edge = Masks.Dilate([.. m.Select(v => !v)], w, h, inner);
        bool[] connected = new bool[w * h];
        if (hair is not null)
        {
            int cutRow = 0;
            while (cutRow < h && uy(cutRow) <= MouthLineY) cutRow++;
            for (int x = 0; x < w; x++)
            {
                if (cutRow == 0 || hair[((cutRow - 1) * w + x) * 4 + 3] <= 64) continue;
                for (int y = cutRow; y < h; y++)
                {
                    int i = y * w + x;
                    if (hair[i * 4 + 3] <= 64) break;
                    connected[i] = true;
                }
            }
        }
        bool[] over = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            bool below = uy(y) > MouthLineY;
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                over[i] = near[i] && !(below && !edge[i] && !connected[i]);
            }
        }
        return over;
    }

    /// <summary>
    /// Splits front hair pixels: up keeps what stays over the body (the head plus the band), low loses what the head
    /// covers. Alpha is shared, so the two add up to the drawing.
    /// </summary>
    public static (byte[] Up, byte[] Low) Split(byte[] head, byte[] hair, int w, int h, Func<int, double> uy, double pxPerUnit)
    {
        int inner = (int)Math.Round(FaceInner * pxPerUnit);
        bool[] core = OverHead(head, hair, w, h, uy, 0, inner);
        bool[] over = OverHead(head, hair, w, h, uy, (int)Math.Ceiling(SplitBand * pxPerUnit), inner);
        byte[] up = (byte[])hair.Clone(), low = (byte[])hair.Clone();
        for (int i = 0; i < w * h; i++)
        {
            if (!over[i]) up[i * 4 + 3] = 0;
            if (core[i]) low[i * 4 + 3] = 0;
        }
        return (up, low);
    }
}
