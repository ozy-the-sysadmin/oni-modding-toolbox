namespace OniDuplicants;

/// <summary>
/// "degreen": green-tinted pixels left in cut parts (olive at a face-hole edge, a green fringe on black hair) take the
/// colour of the nearest untinted opaque pixel within 8 px, keeping their own lightness ratio (up to 1.3) and alpha.
/// Only for styles with no green in them.
/// </summary>
static class Degreen
{
    public static int Fix(byte[] px, int w, int h)
    {
        byte[] src = (byte[])px.Clone();
        bool Tinted(int i) => src[i + 3] > 0 && src[i + 1] > Math.Max(src[i + 2], src[i]) + 2;
        double Light(int i) => (src[i + 2] * 3 + src[i + 1] * 6 + src[i]) / 10.0 + 1;
        int count = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                if (!Tinted(i)) continue;
                int best = Nearest(x, y);
                if (best < 0) continue;
                double k = Math.Min(1.3, Light(i) / Light(best));
                for (int c = 0; c < 3; c++) px[i + c] = (byte)Math.Min(255, (int)(src[best + c] * k));
                count++;
            }
        return count;

        // Ring by ring outwards, so the closest ring wins; within a ring, column by column.
        int Nearest(int x, int y)
        {
            for (int r = 1; r <= 8; r++)
                for (int dx = -r; dx <= r; dx++)
                    for (int dy = -r; dy <= r; dy += Math.Abs(dx) == r ? 1 : 2 * r)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                        int j = (yy * w + xx) * 4;
                        if (src[j + 3] == 255 && !Tinted(j)) return j;
                    }
            return -1;
        }
    }
}
