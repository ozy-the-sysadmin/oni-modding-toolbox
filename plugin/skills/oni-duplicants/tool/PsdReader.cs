using System.Text;
using OniArt;

namespace OniDuplicants;

/// <summary>
/// Reads the layers of an 8-bit RGB PSD, raw or RLE (what Photoshop saves; not ZIP): name (the Unicode one when
/// present), visibility, rectangle and pixels.
/// </summary>
static class PsdReader
{
    public static List<PsdLayer> Read(string path)
    {
        using BinaryReader r = new(File.OpenRead(path));
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "8BPS") throw new ArtException($"not a PSD: {path}");
        if (R16(r) != 1) throw new ArtException($"{path}: large documents (PSB) are not supported");
        r.ReadBytes(6);
        R16(r);
        R32(r);
        R32(r);
        if (R16(r) != 8) throw new ArtException($"{path}: only 8 bits per channel are supported");
        R16(r);
        Skip(r, R32(r));
        Skip(r, R32(r));
        R32(r);
        R32(r);
        int count = Math.Abs((short)R16(r));
        List<(int Top, int Left, int Bottom, int Right, bool Hidden, string Name, List<(int Id, long Length)> Channels)> heads = [];
        for (int i = 0; i < count; i++)
        {
            int top = (int)R32(r), left = (int)R32(r), bottom = (int)R32(r), right = (int)R32(r);
            int nc = R16(r);
            List<(int, long)> chans = [];
            for (int k = 0; k < nc; k++) chans.Add(((short)R16(r), R32(r)));
            r.ReadBytes(4 + 4 + 1 + 1);
            bool hidden = (r.ReadByte() & 2) != 0;
            r.ReadByte();
            long extra = R32(r), extraEnd = r.BaseStream.Position + extra;
            Skip(r, R32(r));
            Skip(r, R32(r));
            int nl = r.ReadByte();
            string name = Encoding.Latin1.GetString(r.ReadBytes(nl));
            long pos = r.BaseStream.Position + (4 - (1 + nl) % 4) % 4;
            while (pos + 12 <= extraEnd)
            {
                r.BaseStream.Position = pos;
                string sig = Encoding.ASCII.GetString(r.ReadBytes(4)), key = Encoding.ASCII.GetString(r.ReadBytes(4));
                if (sig is not "8BIM" and not "8B64") break;
                long len = R32(r);
                if (key == "luni")
                {
                    int n = (int)R32(r);
                    StringBuilder sb = new();
                    for (int k = 0; k < n; k++) sb.Append((char)R16(r));
                    name = sb.ToString().TrimEnd('\0');
                }
                pos += 12 + len + len % 2;
            }
            r.BaseStream.Position = extraEnd;
            heads.Add((top, left, bottom, right, hidden, name, chans));
        }
        List<PsdLayer> layers = [];
        foreach (var l in heads)
        {
            int w = l.Right - l.Left, h = l.Bottom - l.Top;
            Dictionary<int, byte[]> data = [];
            // Channel -2 and below (masks) have their own size; they are skipped.
            foreach ((int id, long len) in l.Channels) data[id] = id < -1 ? Channel(r, len, 0, 0) : Channel(r, len, w, h);
            byte[] px = new byte[Math.Max(0, w * h) * 4];
            if (w > 0 && h > 0)
                for (int i = 0; i < w * h; i++)
                {
                    px[i * 4] = data.TryGetValue(2, out byte[]? b) ? b[i] : (byte)0;
                    px[i * 4 + 1] = data.TryGetValue(1, out byte[]? g) ? g[i] : (byte)0;
                    px[i * 4 + 2] = data.TryGetValue(0, out byte[]? red) ? red[i] : (byte)0;
                    px[i * 4 + 3] = data.TryGetValue(-1, out byte[]? a) ? a[i] : (byte)255;
                }
            layers.Add(new() { Name = l.Name, Hidden = l.Hidden, Left = l.Left, Top = l.Top, Right = l.Right, Bottom = l.Bottom, Px = px });
        }
        return layers;
    }

    static byte[] Channel(BinaryReader r, long len, int w, int h)
    {
        long start = r.BaseStream.Position;
        int comp = R16(r);
        byte[] o = new byte[Math.Max(0, w * h)];
        if (w > 0 && h > 0)
        {
            if (comp == 0) r.Read(o, 0, w * h);
            else if (comp == 1)
            {
                int[] counts = new int[h];
                for (int y = 0; y < h; y++) counts[y] = R16(r);
                for (int y = 0; y < h; y++)
                {
                    byte[] src = r.ReadBytes(counts[y]);
                    int si = 0, di = y * w, end = y * w + w;
                    while (si < src.Length && di < end)
                    {
                        int n = (sbyte)src[si++];
                        if (n >= 0)
                            for (int k = 0; k <= n && di < end; k++) o[di++] = src[si++];
                        else if (n != -128)
                        {
                            byte v = src[si++];
                            for (int k = 0; k < 1 - n && di < end; k++) o[di++] = v;
                        }
                    }
                }
            }
            else throw new ArtException($"PSD channel compression {comp} is not supported: save without ZIP compression");
        }
        r.BaseStream.Position = start + len;
        return o;
    }

    static void Skip(BinaryReader r, long n) => r.BaseStream.Position += n;

    static int R16(BinaryReader r)
    {
        byte[] b = r.ReadBytes(2);
        return b[0] << 8 | b[1];
    }

    static long R32(BinaryReader r)
    {
        byte[] b = r.ReadBytes(4);
        return (long)b[0] << 24 | (long)b[1] << 16 | (long)b[2] << 8 | b[3];
    }
}
