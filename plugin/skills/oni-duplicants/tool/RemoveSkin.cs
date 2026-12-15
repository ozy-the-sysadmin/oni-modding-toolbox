using SkiaSharp;

namespace OniDuplicants;

/// <summary>
/// "remove-skin": a hairstyle drawn with skin (a bald scalp) loses it, because the game draws the Duplicant's own head,
/// in its own skin tone, under the hair. Pixels whose colour is within a tolerance (sum of channel differences) of the
/// skin become transparent. Without a colour, the most common warm opaque colour of each image is taken.
/// </summary>
static class RemoveSkin
{
    public static int Fix(byte[] px, int w, int h, SKColor? skin, int tolerance, Action<string> note)
    {
        SKColor c = skin ?? MostCommonWarm(px, w, h);
        note($"skin #{c.Red:X2}{c.Green:X2}{c.Blue:X2}");
        int count = 0;
        for (int i = 0; i < w * h * 4; i += 4)
        {
            if (px[i + 3] < 10) continue;
            int d = Math.Abs(px[i + 2] - c.Red) + Math.Abs(px[i + 1] - c.Green) + Math.Abs(px[i] - c.Blue);
            if (d >= tolerance) continue;
            px[i] = px[i + 1] = px[i + 2] = px[i + 3] = 0;
            count++;
        }
        return count;
    }

    // Every other pixel each way, colours binned by their top four bits; the bin's middle is returned.
    static SKColor MostCommonWarm(byte[] px, int w, int h)
    {
        Dictionary<int, int> bins = [];
        for (int y = 0; y < h; y += 2)
            for (int x = 0; x < w; x += 2)
            {
                int i = (y * w + x) * 4;
                byte r = px[i + 2], g = px[i + 1], b = px[i];
                if (px[i + 3] <= 250 || r <= b + 40 || r <= 150) continue;
                int key = (r & 0xF0) << 16 | (g & 0xF0) << 8 | (b & 0xF0);
                bins[key] = bins.GetValueOrDefault(key) + 1;
            }
        if (bins.Count == 0) throw new OniArt.ArtException("no warm opaque colour to take for the skin: give --skin");
        int top = bins.MaxBy(p => p.Value).Key;
        return new((byte)((top >> 16) + 8), (byte)(((top >> 8) & 0xFF) + 8), (byte)((top & 0xFF) + 8));
    }
}
