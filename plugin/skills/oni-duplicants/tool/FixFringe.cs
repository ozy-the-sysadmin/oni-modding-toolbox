namespace OniDuplicants;

/// <summary>
/// "fix-fringe": olive edge pixels (left by green-spill removal on thin orange or blond strands, and dark outlines a
/// JPEG blurred into a green background) take the colour of the nearest solid pixel; alpha is kept. Olive: green at
/// least red and well above blue, and either semi-transparent or within 2 px of transparency.
/// </summary>
static class FixFringe
{
    public static int Fix(byte[] px, int w, int h, int radius)
    {
        byte[] src = (byte[])px.Clone();
        bool Olive(int i) => src[i + 3] > 0 && src[i + 1] >= src[i + 2] - 5 && src[i + 1] > src[i] + 25;
        bool[] bad = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                if (!Olive(i)) continue;
                bool edge = src[i + 3] < 235;
                for (int dy = -2; dy <= 2 && !edge; dy++)
                    for (int dx = -2; dx <= 2 && !edge; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        edge = xx < 0 || yy < 0 || xx >= w || yy >= h || src[(yy * w + xx) * 4 + 3] < 128;
                    }
                bad[y * w + x] = edge;
            }
        int count = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (!bad[y * w + x]) continue;
                int i = (y * w + x) * 4, best = -1, bestD = int.MaxValue;
                for (int dy = -radius; dy <= radius; dy++)
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx < 0 || yy < 0 || xx >= w || yy >= h || bad[yy * w + xx]) continue;
                        int j = (yy * w + xx) * 4, d = dx * dx + dy * dy;
                        if (src[j + 3] >= 235 && d < bestD)
                        {
                            bestD = d;
                            best = j;
                        }
                    }
                if (best >= 0)
                {
                    px[i] = src[best];
                    px[i + 1] = src[best + 1];
                    px[i + 2] = src[best + 2];
                }
                else
                {
                    px[i] = 25;
                    px[i + 1] = 25;
                    px[i + 2] = 30;
                }
                count++;
            }
        return count;
    }
}
