using System.Text.Json.Nodes;
using OniArt;
using SkiaSharp;

namespace OniDuplicants;

/// <summary>
/// "mannequin": one layered PSD per hairstyle for fitting it by hand. The bald Duplicant in the three hair views, each
/// drawn in the hair's own space, one layer per hair view, and on top what the game will draw over the hair, so the
/// PSD shows what the game will: front, the body outside the head, the head below the mouth line and what the game
/// already draws over the hair (mouth, near hand); back, nothing (the whole hairstyle is frontmost); profile, the near
/// arm (elements listed before the first belt). The front hair starts split by FrontRule unless the parts are split
/// already (read back from an edited PSD: the owner's choice is kept). A red ghost shows where the climbing hands pass
/// behind the hair. Writes &lt;style&gt;.psd, &lt;style&gt;.fit.json (read-psd needs it) and previews/&lt;style&gt;.png.
/// </summary>
static class Mannequin
{
    /// <summary>PSD pixels per anim unit.</summary>
    public const double Scale = 2;

    const int LabelH = 40, Gap = 20;
    const double PanelPad = 40;
    static readonly HashSet<string> ReachSymbols = ["hand_paint", "cuff", "arm_lower", "arm_lower_sleeve"];

    public static string Write(HairSpace space, string partsDir, string style, string label, string outDir)
    {
        List<HairElement>[] frames = [space.Frame(0), space.Frame(1), space.Frame(2)];
        Sprite? Part(string key) => Sprites.Get(partsDir, key);

        // The panel: every element of the three views and the hair parts, with a margin.
        double minX = -150, minY = -150, maxX = 150, maxY = 150;
        void Extend(Sprite s, Affine m)
        {
            foreach ((double x, double y) in new[] { m.Apply(s.X0, s.Y0), m.Apply(s.X1, s.Y0), m.Apply(s.X0, s.Y1), m.Apply(s.X1, s.Y1) })
                (minX, minY, maxX, maxY) = (Math.Min(minX, x), Math.Min(minY, y), Math.Max(maxX, x), Math.Max(maxY, y));
        }
        for (int v = 0; v < 3; v++)
        {
            foreach (HairElement e in frames[v])
                if (space.Sprite(e.Key) is Sprite s) Extend(s, e.M);
            if (Part(style + "_" + HairSpace.Views[v]) is Sprite p) Extend(p, Affine.Identity);
        }
        int pw = (int)Math.Ceiling((maxX - minX + 2 * PanelPad) * Scale), ph = (int)Math.Ceiling((maxY - minY + 2 * PanelPad) * Scale);
        int W = 3 * pw + 2 * Gap, H = ph + LabelH;
        (float X, float Y)[] origins = [.. Enumerable.Range(0, 3).Select(v => ((float)(v * (pw + Gap) + (PanelPad - minX) * Scale), (float)(LabelH + (PanelPad - minY) * Scale)))];
        Affine View(int v) => Affine.ScaleThenMove(Scale, origins[v].X, origins[v].Y);

        // Elements of a frame drawn back to front, hair left out; take picks them by their index (front to back).
        byte[] Bald(int v, Func<int, bool> take)
        {
            List<HairElement> fv = frames[v];
            return PartImages.Render(W, H, View(v), [.. Enumerable.Range(0, fv.Count).Reverse()
                .Where(i => take(i) && !HairSpace.HairSymbols.Contains(fv[i].Symbol)).Select(i => (space.Sprite(fv[i].Key), fv[i].M))]);
        }

        byte[] body = new byte[W * H * 4], topAll = new byte[W * H * 4], reach = new byte[W * H * 4], guide = new byte[W * H * 4];
        byte[] frontOver = new byte[W * H * 4], frontBehind = new byte[W * H * 4];
        byte[][] hairs = [new byte[W * H * 4], new byte[W * H * 4], new byte[W * H * 4]];
        byte[] wholeFront = [], headMask = [];
        bool preSplit = false;
        for (int v = 0; v < 3; v++)
        {
            List<HairElement> fv = frames[v];
            int hairAt = fv.FindIndex(e => e.Symbol == "snapto_hair"), beltAt = fv.FindIndex(e => e.Symbol == "belt");
            byte[] all = Bald(v, _ => true);
            Over(body, all);
            if (v == 0)
            {
                wholeFront = all;
                headMask = Bald(0, i => fv[i].Symbol == "snapto_headshape");
                Over(topAll, Bald(0, i => i < hairAt));
            }
            else if (v == 2 && beltAt > 0) Over(topAll, Bald(2, i => i < beltAt));
            Over(reach, Reach(space, v, W, H, View(v)));
            Over(guide, PartImages.Render(W, H, View(v), (space.Sprite("snapto_hair_" + v), Affine.Identity)));
            string key = style + "_" + HairSpace.Views[v];
            if (v == 0 && Part(key) is Sprite up && Part(key + "_low") is Sprite low)
            {
                Over(frontOver, PartImages.Render(W, H, View(0), (up, Affine.Identity)));
                Over(frontBehind, PartImages.Render(W, H, View(0), (low, Affine.Identity)));
                preSplit = true;
            }
            else if (Part(key) is Sprite whole) Over(hairs[v], PartImages.Render(W, H, View(v), (whole, Affine.Identity)));
        }
        double oy0 = origins[0].Y;
        double Uy(int y) => (y + 0.5 - oy0) / Scale;
        if (!preSplit) (frontOver, frontBehind) = FrontRule.Split(headMask, hairs[0], W, H, Uy, Scale);
        // "Body over hair": the whole front Duplicant minus where the hair stays over the head (same rule, same hair).
        byte[] hairAll = (byte[])frontBehind.Clone();
        for (int p = 3; p < hairAll.Length; p += 4) hairAll[p] = Math.Max(hairAll[p], frontOver[p]);
        bool[] core = FrontRule.OverHead(headMask, hairAll, W, H, Uy, 0, (int)Math.Round(FrontRule.FaceInner * Scale));
        byte[] bodyOver = (byte[])wholeFront.Clone();
        for (int p = 0; p < W * H; p++)
            if (core[p]) bodyOver[p * 4 + 3] = 0;

        (string, byte[], bool)[] layers =
        [
            ("Background", Solid(W, H, new SKColor(58, 66, 86)), false),
            ("Duplicant (do not move)", body, false),
            ("Hair front (behind body)", frontBehind, false),
            (ReadBack.BodyOverHair, bodyOver, false),
            ("Game hair (guide)", guide, true),
            ("Hair profile", hairs[2], false),
            ("Hair back", hairs[1], false),
            ("Hair front (over body)", frontOver, false),
            ("In front of all hair (do not move)", topAll, false),
            ("Hand path behind hair (guide)", reach, false),
            ("Labels", Labels(W, H, pw, label), false),
        ];
        Directory.CreateDirectory(Path.Combine(outDir, "previews"));
        string psd = Path.Combine(outDir, style + ".psd");
        PsdWriter.Write(psd, Path.Combine(outDir, "previews", style + ".png"), W, H, layers);
        Json.Write(Path.ChangeExtension(psd, ".fit.json"), new JsonObject
        {
            ["style"] = style,
            ["scale"] = Scale,
            ["origins"] = new JsonArray([.. origins.Select(o => new JsonArray(o.X, o.Y))]),
            ["panelWidth"] = pw,
            ["gap"] = Gap,
        });
        return $"{Path.GetFileName(psd)}: {W}x{H}";
    }

    // Every frame's parts that pass behind the hair (the climbing hand), as a red ghost: hair over them hides them.
    static byte[] Reach(HairSpace space, int v, int w, int h, Affine view)
    {
        using SKBitmap b = Raster.Surface(w, h);
        using (SKCanvas g = new(b))
        using (SKColorFilter red = Sprites.Silhouette(new SKColor(230, 38, 38)))
        using (SKPaint ghost = new() { IsAntialias = true, ColorFilter = red, Color = new SKColor(0, 0, 0, 89) })
        {
            g.Clear(SKColors.Transparent);
            for (int fi = 0; fi < space.FrameCount(v); fi++)
            {
                List<HairElement> fr = space.Frame(v, fi);
                int hairAt = fr.FindIndex(e => e.Symbol == "snapto_hair");
                for (int i = hairAt + 1; i < fr.Count; i++)
                {
                    if (!ReachSymbols.Contains(fr[i].Symbol) || space.Sprite(fr[i].Key) is not Sprite s) continue;
                    g.Save();
                    g.SetMatrix((view * fr[i].M).ToSkia());
                    g.DrawImage(s.Image, new SKRect((float)s.X0, (float)s.Y0, (float)s.X1, (float)s.Y1), new SKSamplingOptions(SKCubicResampler.CatmullRom), ghost);
                    g.Restore();
                }
            }
        }
        return Raster.Pixels(b);
    }

    static byte[] Labels(int w, int h, int pw, string label)
    {
        using SKBitmap b = Raster.Surface(w, h);
        using (SKCanvas g = new(b))
        {
            g.Clear(SKColors.Transparent);
            for (int v = 0; v < 3; v++)
            {
                Sheet.Fill(g, SKRect.Create(v * (pw + Gap), 0, pw, LabelH), new SKColor(40, 46, 60));
                Text.Draw(g, $"{label} - {HairSpace.Views[v]}", v * (pw + Gap) + 10, 6, 20, true, SKColors.White);
            }
        }
        return Raster.Pixels(b);
    }

    static byte[] Solid(int w, int h, SKColor c)
    {
        byte[] px = new byte[w * h * 4];
        for (int i = 0; i < px.Length; i += 4) (px[i], px[i + 1], px[i + 2], px[i + 3]) = (c.Blue, c.Green, c.Red, 255);
        return px;
    }

    /// <summary>top laid over dst (source over, unpremultiplied pixels).</summary>
    static void Over(byte[] dst, byte[] top)
    {
        for (int i = 0; i < dst.Length; i += 4)
        {
            int ta = top[i + 3];
            if (ta == 0) continue;
            if (ta == 255 || dst[i + 3] == 0)
            {
                Array.Copy(top, i, dst, i, 4);
                continue;
            }
            double ft = ta / 255.0, fd = dst[i + 3] / 255.0 * (1 - ft), fa = ft + fd;
            for (int c = 0; c < 3; c++) dst[i + c] = (byte)Math.Round((top[i + c] * ft + dst[i + c] * fd) / fa);
            dst[i + 3] = (byte)Math.Round(fa * 255);
        }
    }
}
