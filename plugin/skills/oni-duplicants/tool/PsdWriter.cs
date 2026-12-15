using System.Text;
using OniArt;
using SkiaSharp;

namespace OniDuplicants;

/// <summary>
/// Writes a layered 8-bit RGB PSD, raw channels, each layer cropped to its pixels, and the flattened picture of the
/// visible layers both as the PSD's merged image and as a PNG preview.
/// </summary>
static class PsdWriter
{
    /// <param name="path">The PSD.</param>
    /// <param name="previewPng">The flattened picture.</param>
    /// <param name="w">Canvas width.</param>
    /// <param name="h">Canvas height.</param>
    /// <param name="layers">Bottom to top: name, full-canvas BGRA pixels, hidden.</param>
    public static void Write(string path, string previewPng, int w, int h, IReadOnlyList<(string Name, byte[] Px, bool Hidden)> layers)
    {
        using MemoryStream info = new();
        BE16(info, layers.Count);
        List<byte[][]> channels = [];
        foreach ((string name, byte[] px, bool hidden) in layers)
        {
            SKRectI r = Masks.Bounds(px, w, h, 0);
            if (r.IsEmpty) r = SKRectI.Create(0, 0, 1, 1);
            int n = r.Width * r.Height;
            byte[][] c = [new byte[n], new byte[n], new byte[n], new byte[n]];
            int i = 0;
            for (int y = r.Top; y < r.Bottom; y++)
                for (int x = r.Left; x < r.Right; x++, i++)
                {
                    int p = (y * w + x) * 4;
                    (c[0][i], c[1][i], c[2][i], c[3][i]) = (px[p + 3], px[p + 2], px[p + 1], px[p]);
                }
            channels.Add(c);
            BE32(info, r.Top);
            BE32(info, r.Left);
            BE32(info, r.Bottom);
            BE32(info, r.Right);
            BE16(info, 4);
            foreach (int id in new[] { -1, 0, 1, 2 })
            {
                BE16(info, id & 0xFFFF);
                BE32(info, 2 + n);
            }
            Ascii(info, "8BIMnorm");
            info.Write([255, 0, (byte)(hidden ? 2 : 0), 0]);
            byte[] ascii = Encoding.ASCII.GetBytes(name);
            int nameLen = (1 + ascii.Length + 3) / 4 * 4;
            BE32(info, 4 + 4 + nameLen);
            BE32(info, 0);
            BE32(info, 0);
            info.WriteByte((byte)ascii.Length);
            info.Write(ascii);
            for (int k = 1 + ascii.Length; k < nameLen; k++) info.WriteByte(0);
        }
        foreach (byte[][] c in channels)
            foreach (byte[] plane in c)
            {
                BE16(info, 0);
                info.Write(plane);
            }
        if (info.Length % 2 == 1) info.WriteByte(0);

        using FileStream f = File.Create(path);
        Ascii(f, "8BPS");
        BE16(f, 1);
        f.Write(new byte[6]);
        BE16(f, 3);
        BE32(f, h);
        BE32(f, w);
        BE16(f, 8);
        BE16(f, 3);
        BE32(f, 0);
        BE32(f, 0);
        BE32(f, 4 + info.Length + 4);
        BE32(f, info.Length);
        info.Position = 0;
        info.CopyTo(f);
        BE32(f, 0);

        byte[] flat = Flatten(w, h, layers, previewPng);
        BE16(f, 0);
        byte[] plane2 = new byte[w * h];
        for (int k = 2; k >= 0; k--)
        {
            for (int j = 0; j < w * h; j++) plane2[j] = flat[j * 4 + k];
            f.Write(plane2);
        }
    }

    static byte[] Flatten(int w, int h, IReadOnlyList<(string Name, byte[] Px, bool Hidden)> layers, string previewPng)
    {
        using SKBitmap flat = Raster.Surface(w, h);
        using (SKCanvas g = new(flat))
        {
            g.Clear(SKColors.Transparent);
            foreach ((string _, byte[] px, bool hidden) in layers)
            {
                if (hidden) continue;
                using SKBitmap b = Raster.FromPixels(px, w, h);
                Raster.Place(g, b, 0, 0);
            }
        }
        Raster.SavePng(flat, previewPng);
        return Raster.Pixels(flat);
    }

    static void BE16(Stream s, int v)
    {
        s.WriteByte((byte)(v >> 8));
        s.WriteByte((byte)v);
    }

    static void BE32(Stream s, long v)
    {
        s.WriteByte((byte)(v >> 24));
        s.WriteByte((byte)(v >> 16));
        s.WriteByte((byte)(v >> 8));
        s.WriteByte((byte)v);
    }

    static void Ascii(Stream s, string t) => s.Write(Encoding.ASCII.GetBytes(t));
}
