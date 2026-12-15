using OniArt;
using SkiaSharp;

namespace OniDuplicants;

/// <summary>
/// A face cell of a returned face sheet cut from its white background: the background flooded in from the border,
/// light pixels touching the art kept as a black edge whose alpha is their darkness, then only the piece holding the
/// head's centre (specks and the neighbouring cell's edge go).
/// </summary>
static class FaceMatte
{
    static readonly (int Dx, int Dy)[] Four = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>The cell (sheet pixels) as BGRA; centre is where the head's centre is, in cell pixels.</summary>
    public static byte[] Cut(byte[] sheet, int sheetW, SKRectI cell, (int X, int Y) centre)
    {
        int w = cell.Width, h = cell.Height;
        byte[] src = Raster.Crop(sheet, sheetW, cell);
        bool Background(int i)
        {
            int b = src[i * 4], g = src[i * 4 + 1], r = src[i * 4 + 2];
            return Math.Min(r, Math.Min(g, b)) > 200 && Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) < 40;
        }
        bool[] seen = new bool[w * h];
        Queue<int> q = new();
        for (int x = 0; x < w; x++) Seed(x, 0, x, h - 1);
        for (int y = 0; y < h; y++) Seed(0, y, w - 1, y);
        while (q.Count > 0)
        {
            int i = q.Dequeue(), x = i % w, y = i / w;
            foreach ((int dx, int dy) in Four)
            {
                int nx = x + dx, ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                int m = ny * w + nx;
                if (seen[m] || !Background(m)) continue;
                seen[m] = true;
                q.Enqueue(m);
            }
        }
        byte[] o = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (!seen[i])
                {
                    Array.Copy(src, i * 4, o, i * 4, 3);
                    o[i * 4 + 3] = 255;
                    continue;
                }
                double l = (src[i * 4] + src[i * 4 + 1] + src[i * 4 + 2]) / 3.0;
                bool touches = Four.Any(d => x + d.Dx >= 0 && x + d.Dx < w && y + d.Dy >= 0 && y + d.Dy < h && !seen[(y + d.Dy) * w + x + d.Dx]);
                if (l < 250 && touches) o[i * 4 + 3] = (byte)(int)(255 - l);
            }
        KeepPiece(o, w, h, centre);
        return o;

        void Seed(int x0, int y0, int x1, int y1)
        {
            foreach (int i in new[] { y0 * w + x0, y1 * w + x1 })
                if (!seen[i] && Background(i))
                {
                    seen[i] = true;
                    q.Enqueue(i);
                }
        }
    }

    // The 8-connected piece holding the centre; when the centre itself is clear, the nearest visible pixel on its row.
    static void KeepPiece(byte[] o, int w, int h, (int X, int Y) centre)
    {
        int start = -1;
        for (int d = 0; d < w && start < 0; d++)
            foreach (int x in new[] { centre.X - d, centre.X + d })
                if (x >= 0 && x < w && o[(centre.Y * w + x) * 4 + 3] > 0)
                {
                    start = centre.Y * w + x;
                    break;
                }
        bool[] keep = new bool[w * h];
        Stack<int> stack = new();
        if (start >= 0)
        {
            keep[start] = true;
            stack.Push(start);
        }
        while (stack.Count > 0)
        {
            int i = stack.Pop(), x = i % w, y = i / w;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int m = ny * w + nx;
                    if (keep[m] || o[m * 4 + 3] == 0) continue;
                    keep[m] = true;
                    stack.Push(m);
                }
        }
        for (int i = 0; i < w * h; i++)
            if (!keep[i]) o[i * 4] = o[i * 4 + 1] = o[i * 4 + 2] = o[i * 4 + 3] = 0;
    }
}
