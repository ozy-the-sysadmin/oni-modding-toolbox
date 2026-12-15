namespace OniArt;

/// <summary>Connected areas of a cut layer (alpha above 0.25, 8-neighbours).</summary>
static class Blobs
{
    /// <summary>
    /// A label per pixel (0: none; blobs under minArea get 0 too) and each label's size; faint edge pixels join the
    /// blob they touch (2 px).
    /// </summary>
    public static int[] Label(float[] rgba, int w, int h, int minArea, out List<int> sizes)
    {
        int[] lab = new int[w * h];
        sizes = [0];
        Stack<int> stack = new();
        for (int i = 0; i < w * h; i++)
        {
            if (lab[i] != 0 || rgba[i * 4 + 3] <= 0.25f) continue;
            int id = sizes.Count, count = 0;
            sizes.Add(0);
            lab[i] = id;
            stack.Push(i);
            while (stack.Count > 0)
            {
                int q = stack.Pop(), qx = q % w, qy = q / w;
                count++;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = qx + dx, ny = qy + dy;
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        int ni = ny * w + nx;
                        if (lab[ni] != 0 || rgba[ni * 4 + 3] <= 0.25f) continue;
                        lab[ni] = id;
                        stack.Push(ni);
                    }
            }
            sizes[id] = count;
        }
        for (int i = 0; i < w * h; i++)
            if (lab[i] != 0 && sizes[lab[i]] < minArea) lab[i] = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            int[] next = (int[])lab.Clone();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (lab[i] != 0 || rgba[i * 4 + 3] <= 0) continue;
                    for (int k = 0; k < 9 && next[i] == 0; k++)
                    {
                        int nx = x + k % 3 - 1, ny = y + k / 3 - 1;
                        if (nx >= 0 && ny >= 0 && nx < w && ny < h && lab[ny * w + nx] != 0) next[i] = lab[ny * w + nx];
                    }
                }
            lab = next;
        }
        return lab;
    }

    /// <summary>Keeps the main drawing (the biggest blob and any other at least a fifth of it); clears stray bits.</summary>
    public static void KeepMain(float[] rgba, int w, int h)
    {
        int[] lab = Label(rgba, w, h, 1, out List<int> sizes);
        int max = sizes.Max();
        for (int i = 0; i < w * h; i++)
            if (lab[i] == 0 || sizes[lab[i]] < max / 5) rgba[i * 4] = rgba[i * 4 + 1] = rgba[i * 4 + 2] = rgba[i * 4 + 3] = 0;
    }
}
