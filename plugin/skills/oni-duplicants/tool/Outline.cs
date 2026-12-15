using SkiaSharp;

namespace OniDuplicants;

/// <summary>
/// "outline": a Klei-like outline for cut parts. The band just inside the silhouette (and around holes such as the face
/// opening) turns to the outline colour, fading over the last pixel, so the shape is unchanged and nothing is added
/// outside it.
/// </summary>
static class Outline
{
    public static int Fix(byte[] px, int w, int h, double width, SKColor colour)
    {
        // Distance to the nearest mostly transparent pixel: a two-pass chamfer (1 straight, 1.414 diagonal).
        const double Far = 1e9;
        double[] d = new double[w * h];
        for (int i = 0; i < w * h; i++) d[i] = px[i * 4 + 3] < 128 ? 0 : Far;
        (int Dx, int Dy, double C)[] forward = [(-1, 0, 1), (0, -1, 1), (-1, -1, 1.414), (1, -1, 1.414)];
        (int Dx, int Dy, double C)[] backward = [(1, 0, 1), (0, 1, 1), (1, 1, 1.414), (-1, 1, 1.414)];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) Relax(x, y, forward);
        for (int y = h - 1; y >= 0; y--)
            for (int x = w - 1; x >= 0; x--) Relax(x, y, backward);
        int count = 0;
        byte[] ink = [colour.Blue, colour.Green, colour.Red];
        for (int i = 0; i < w * h; i++)
        {
            int a = px[i * 4 + 3];
            if (a == 0) continue;
            double dist = a >= 128 ? d[i] : 0.5;
            double t = dist <= width ? 1 : Math.Max(0, 1 - (dist - width));
            if (t <= 0) continue;
            for (int c = 0; c < 3; c++) px[i * 4 + c] = (byte)(int)(px[i * 4 + c] * (1 - t) + ink[c] * t);
            count++;
        }
        return count;

        void Relax(int x, int y, (int Dx, int Dy, double C)[] steps)
        {
            int i = y * w + x;
            if (d[i] == 0) return;
            foreach ((int dx, int dy, double c) in steps)
            {
                int nx = x + dx, ny = y + dy;
                double v = nx >= 0 && ny >= 0 && nx < w && ny < h ? d[ny * w + nx] + c : c;
                if (v < d[i]) d[i] = v;
            }
        }
    }
}
