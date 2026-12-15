namespace OniDuplicants;

/// <summary>
/// The art of one hair sheet cell as BGRA pixels: the background flooded in from the cell border (through the head
/// guide), enclosed background larger than a highlight dropped too, edge pixels given an alpha by unmixing them
/// against the background colour (no halo, no fade left behind), then specks removed.
/// </summary>
static class CellMatte
{
    static readonly (int Dx, int Dy)[] Four = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <param name="sheet">The sheet.</param>
    /// <param name="cx">Cell left, sheet pixels (inside the frame), likewise cy, cw, ch.</param>
    /// <param name="cy">Cell top.</param>
    /// <param name="cw">Cell width.</param>
    /// <param name="ch">Cell height.</param>
    /// <param name="minSpeck">Connected pieces smaller than this many pixels go.</param>
    /// <param name="enclosedMax">Enclosed background of at least this many pixels goes (a face hole framed by hair).</param>
    public static (byte[] Px, double R, double G, double B) Cut(SheetImage sheet, int cx, int cy, int cw, int ch, int minSpeck, int enclosedMax)
    {
        int n = cw * ch, sw = sheet.W;
        byte[] o = new byte[n * 4];
        bool[] bg = new bool[n];
        Queue<int> q = new();
        int K(int i) => (cy + i / cw) * sw + cx + i % cw;
        bool Passable(int i) => sheet.IsBackground(K(i)) || sheet.IsGuide(K(i));

        // Seeds and the background colour: the background pixels on the cell border (green sheets: anywhere, since
        // green never belongs to the art; on white ones an enclosed white is a highlight and stays).
        double sr = 0, sg = 0, sb = 0;
        int sc = 0;
        for (int y = 0; y < ch; y++)
            for (int x = 0; x < cw; x++)
            {
                if (!sheet.Green && x > 1 && y > 1 && x < cw - 2 && y < ch - 2) continue;
                int i = y * cw + x, k = K(i);
                if (!sheet.IsBackground(k)) continue;
                sr += sheet.R(k);
                sg += sheet.G(k);
                sb += sheet.B(k);
                sc++;
                bg[i] = true;
                q.Enqueue(i);
            }
        double bgR = sc > 0 ? sr / sc : sheet.Green ? 0 : 255, bgG = sc > 0 ? sg / sc : 255, bgB = sc > 0 ? sb / sc : sheet.Green ? 0 : 255;
        Flood(q, cw, ch, (i, m) => !bg[m] && Passable(m), m => bg[m] = true, null);

        // Enclosed background bigger than a highlight goes too.
        bool[] seen = new bool[n];
        List<int> piece = [];
        for (int s = 0; s < n; s++)
        {
            if (bg[s] || seen[s] || !sheet.IsBackground(K(s))) continue;
            piece.Clear();
            seen[s] = true;
            q.Enqueue(s);
            Flood(q, cw, ch, (i, m) => !seen[m] && !bg[m] && Passable(m), m => seen[m] = true, piece);
            if (piece.Count >= enclosedMax)
                foreach (int i in piece) bg[i] = true;
        }

        // Distance (4-connected) from the background, inside the art.
        int[] dist = new int[n];
        for (int i = 0; i < n; i++)
        {
            dist[i] = bg[i] ? 0 : 999;
            if (bg[i]) q.Enqueue(i);
        }
        while (q.Count > 0)
        {
            int i = q.Dequeue(), x = i % cw, y = i / cw;
            foreach ((int dx, int dy) in Four)
            {
                int nx = x + dx, ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= cw || ny >= ch) continue;
                int m = ny * cw + nx;
                if (dist[m] > dist[i] + 1)
                {
                    dist[m] = dist[i] + 1;
                    q.Enqueue(m);
                }
            }
        }

        for (int y = 0; y < ch; y++)
            for (int x = 0; x < cw; x++)
            {
                int i = y * cw + x, k = K(i);
                if (bg[i]) continue;
                double cr = sheet.R(k), cg = sheet.G(k), cb = sheet.B(k), a = 1, fr = cr, fg = cg, fb = cb;
                if (dist[i] <= 2)
                {
                    // Foreground: the nearest pixel at least 3 deep; then unmix C = a F + (1 - a) B.
                    int best = -1, bd = int.MaxValue;
                    for (int dy = -6; dy <= 6; dy++)
                        for (int dx = -6; dx <= 6; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= cw || ny >= ch) continue;
                            int m = ny * cw + nx, dd = dx * dx + dy * dy;
                            if (dist[m] >= 3 && dd < bd)
                            {
                                bd = dd;
                                best = m;
                            }
                        }
                    if (best >= 0)
                    {
                        int km = K(best);
                        (fr, fg, fb) = (sheet.R(km), sheet.G(km), sheet.B(km));
                    }
                    else if (!sheet.Green) fr = fg = fb = 30;
                    else fg = Math.Min(cg, Math.Max(cr, cb));
                    // The edge is often the black outline, not the fill: the darkest art pixel within 2 px is tried as
                    // the foreground too, and whichever explains the pixel better wins (else outlines come out half
                    // transparent).
                    int dk = -1, dl = int.MaxValue;
                    for (int dy = -2; dy <= 2; dy++)
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= cw || ny >= ch) continue;
                            int m = ny * cw + nx;
                            if (bg[m]) continue;
                            int km = K(m), l = sheet.R(km) * 3 + sheet.G(km) * 6 + sheet.B(km);
                            if (l < dl)
                            {
                                dl = l;
                                dk = km;
                            }
                        }
                    if (dk >= 0 && dl < 900
                        && Residual(cr, cg, cb, sheet.R(dk), sheet.G(dk), sheet.B(dk), bgR, bgG, bgB) < Residual(cr, cg, cb, fr, fg, fb, bgR, bgG, bgB))
                        (fr, fg, fb) = (sheet.R(dk), sheet.G(dk), sheet.B(dk));
                    double vr = fr - bgR, vg = fg - bgG, vb = fb - bgB, len = vr * vr + vg * vg + vb * vb;
                    if (len > 40 * 40)
                    {
                        a = Math.Clamp(((cr - bgR) * vr + (cg - bgG) * vg + (cb - bgB) * vb) / len, 0, 1);
                        // Colour: what the pixel holds, un-premultiplied; F where that is unstable.
                        if (a > 0.35) (fr, fg, fb) = (bgR + (cr - bgR) / a, bgG + (cg - bgG) / a, bgB + (cb - bgB) / a);
                        else if (best < 0 && !sheet.Green) (fr, fg, fb) = (cr, cg, cb);
                    }
                    if (sheet.Green) fg = Math.Min(fg, Math.Max(fr, fb) + 20);
                }
                o[i * 4] = (byte)Math.Clamp(fb, 0, 255);
                o[i * 4 + 1] = (byte)Math.Clamp(fg, 0, 255);
                o[i * 4 + 2] = (byte)Math.Clamp(fr, 0, 255);
                o[i * 4 + 3] = (byte)Math.Round(a * 255);
            }
        DropSpecks(o, cw, ch, minSpeck);
        return (o, bgR, bgG, bgB);
    }

    static void Flood(Queue<int> q, int cw, int ch, Func<int, int, bool> take, Action<int> mark, List<int>? piece)
    {
        while (q.Count > 0)
        {
            int i = q.Dequeue(), x = i % cw, y = i / cw;
            piece?.Add(i);
            foreach ((int dx, int dy) in Four)
            {
                int nx = x + dx, ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= cw || ny >= ch) continue;
                int m = ny * cw + nx;
                if (!take(i, m)) continue;
                mark(m);
                q.Enqueue(m);
            }
        }
    }

    // Distance from C to the segment between background B and foreground F: how well C = a F + (1 - a) B fits.
    static double Residual(double cr, double cg, double cb, double fr, double fg, double fb, double br, double bg, double bb)
    {
        double vr = fr - br, vg = fg - bg, vb = fb - bb, len = vr * vr + vg * vg + vb * vb;
        double a = len > 1 ? Math.Clamp(((cr - br) * vr + (cg - bg) * vg + (cb - bb) * vb) / len, 0, 1) : 0;
        double dr = cr - (br + a * vr), dg = cg - (bg + a * vg), db = cb - (bb + a * vb);
        return dr * dr + dg * dg + db * db;
    }

    // Connected pieces (8-connected, alpha > 40) smaller than minSpeck go, and faint pixels with no solid one nearby.
    static void DropSpecks(byte[] o, int cw, int ch, int minSpeck)
    {
        int n = cw * ch;
        bool[] lab = new bool[n];
        List<int> comp = [];
        Queue<int> q = new();
        for (int s = 0; s < n; s++)
        {
            if (lab[s] || o[s * 4 + 3] <= 40) continue;
            comp.Clear();
            lab[s] = true;
            q.Enqueue(s);
            while (q.Count > 0)
            {
                int i = q.Dequeue(), x = i % cw, y = i / cw;
                comp.Add(i);
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= cw || ny >= ch) continue;
                        int m = ny * cw + nx;
                        if (lab[m] || o[m * 4 + 3] <= 40) continue;
                        lab[m] = true;
                        q.Enqueue(m);
                    }
            }
            if (comp.Count < minSpeck)
                foreach (int i in comp) o[i * 4 + 3] = 0;
        }
        for (int i = 0; i < n; i++)
        {
            if (o[i * 4 + 3] is 0 or > 40) continue;
            int x = i % cw, y = i / cw;
            bool near = false;
            for (int dy = -2; dy <= 2 && !near; dy++)
                for (int dx = -2; dx <= 2 && !near; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    near = nx >= 0 && ny >= 0 && nx < cw && ny < ch && o[(ny * cw + nx) * 4 + 3] > 40;
                }
            if (!near) o[i * 4 + 3] = 0;
        }
    }
}
