namespace OniDuplicants;

/// <summary>
/// A returned hair sheet's pixels and what counts as its background: white cells (the default template; their light
/// grey head guide too) or green ones (older sheets).
/// </summary>
sealed class SheetImage(byte[] px, int w, int h, bool green)
{
    public int W { get; } = w;
    public int H { get; } = h;
    public bool Green { get; } = green;

    public int R(int k) => px[k * 4 + 2];
    public int G(int k) => px[k * 4 + 1];
    public int B(int k) => px[k * 4];

    /// <summary>Background as the template drew it, before any tolerance for edges.</summary>
    public bool IsBackground(int k)
    {
        int r = R(k), g = G(k), b = B(k);
        if (Green) return g > 140 && g - Math.Max(r, b) > 80;
        int mn = Math.Min(r, Math.Min(g, b)), mx = Math.Max(r, Math.Max(g, b));
        return mn > 215 && mx - mn < 22;
    }

    /// <summary>
    /// The head guide: the background flood passes through it, it never becomes art. Green sheets: the template's
    /// #00B800 only (darker green is the black outline mixed with the background).
    /// </summary>
    public bool IsGuide(int k)
    {
        int r = R(k), g = G(k), b = B(k);
        if (Green) return g > 150 && g - Math.Max(r, b) > 110;
        int mn = Math.Min(r, Math.Min(g, b)), mx = Math.Max(r, Math.Max(g, b));
        return mn > 168 && mx - mn < 16;
    }

    double BackgroundShare(int x0, int y0, int x1, int y1)
    {
        int n = 0, t = 0;
        for (int y = Math.Max(0, y0); y <= Math.Min(H - 1, y1); y++)
            for (int x = Math.Max(0, x0); x <= Math.Min(W - 1, x1); x++)
            {
                t++;
                if (IsBackground(y * W + x)) n++;
            }
        return t == 0 ? 0 : n / (double)t;
    }

    /// <summary>
    /// A cell's real edges: each side moves (within +-search) to where the line just inside is background and the line
    /// just outside is not (the page, the frame or a reference box). Returns x, y, w, h inside the edges.
    /// </summary>
    public (int X, int Y, int W, int H) FindCell(int x, int y, int w, int h, int search)
    {
        int ya = y + h / 10, yb = y + h * 9 / 10, xa = x + w / 10, xb = x + w * 9 / 10;
        int left = Best(x, c => BackgroundShare(c + 1, ya, c + 2, yb) - BackgroundShare(c - 3, ya, c - 2, yb));
        int right = Best(x + w - 1, c => BackgroundShare(c - 2, ya, c - 1, yb) - BackgroundShare(c + 2, ya, c + 3, yb));
        int top = Best(y, c => BackgroundShare(xa, c + 1, xb, c + 2) - BackgroundShare(xa, c - 3, xb, c - 2));
        int bottom = Best(y + h - 1, c => BackgroundShare(xa, c - 2, xb, c - 1) - BackgroundShare(xa, c + 2, xb, c + 3));
        return (left + 1, top + 1, right - left - 1, bottom - top - 1);

        int Best(int start, Func<int, double> score)
        {
            int best = start;
            double bestScore = -9;
            for (int d = -search; d <= search; d++)
            {
                double s = score(start + d);
                if (s > bestScore)
                {
                    bestScore = s;
                    best = start + d;
                }
            }
            return best;
        }
    }
}
