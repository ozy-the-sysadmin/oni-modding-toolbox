using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace OniArt;

/// <summary>
/// "cut-context": registers the image returned for a context sheet to our render, then cuts each part of the job's
/// "cuts" (<see cref="RegionCut"/>, <see cref="DiffCut"/>) into its anchor's space: &lt;id&gt;.png, parts.json /
/// parts.js (merged, as a box cut writes them) and _check.png.
/// </summary>
static class ContextCut
{
    public static string Run(string contextPath, string imagePath, string outDir, ISet<string>? only, int lo, int hi)
    {
        JsonObject c = Json.Load(contextPath);
        int W = (int)c.Num("width", 0), H = (int)c.Num("height", 0);
        double scale = c.Num("scale", 2), density = c.Num("density", 1);
        string data = c.Str("data", "game")!;
        StringBuilder log = new();
        byte[] px = BoxCut.FitToSheet(imagePath, W, H, "sheet", log);
        List<ContextPose> poses = [.. c.List("poses").Select(po => ContextPose.Read(Json.Obj(po), data, scale))];
        JsonArray cuts = c.List("cuts");

        // Registration per pose, ignoring every area a cut takes new art from.
        for (int pi = 0; pi < poses.Count; pi++)
        {
            ContextPose p = poses[pi];
            int w = p.Width, h = p.Height, n = w * h;
            bool[] ignore = new bool[n];
            foreach (JsonNode? co in cuts)
            {
                JsonObject cut = Json.Obj(co);
                if ((int)cut.Num("pose", 0) != pi) continue;
                bool[] m;
                if (cut.ContainsKey("keep"))
                {
                    double[] k = Json.Nums(cut["keep"]);
                    Affine sm = p.SheetMatrix(p.Find(Json.Obj(cut["anchor"])), scale);
                    m = PoseRender.FillPolygon(w, h, [sm.Apply(k[0], k[1]), sm.Apply(k[2], k[1]), sm.Apply(k[2], k[3]), sm.Apply(k[0], k[3])], p.Rect.Left, p.Rect.Top);
                }
                else
                {
                    string within = cut.Str("within", "")!;
                    m = p.Mask(data, scale, e => e.S == within);
                }
                m = PoseRender.Morph(m, w, h, 6, true);
                for (int i = 0; i < n; i++) ignore[i] |= m[i];
            }
            p.Registration = Registering.Fit(px, W, H, p, ignore);
            log.AppendLine(string.Create(CultureInfo.InvariantCulture, $"pose {pi + 1}: {p.Registration.Note}"));
        }

        List<CutLayer> layers = [];
        foreach (JsonNode? co in cuts)
        {
            JsonObject cut = Json.Obj(co);
            int pi = (int)cut.Num("pose", 0);
            if (pi < 0 || pi >= poses.Count) throw new ArtException($"a cut names pose {pi}, the sheet has {poses.Count}");
            ContextPose p = poses[pi];
            if (cut.ContainsKey("keep"))
            {
                string id = cut.Str("id", "")!;
                if (only is not null && !only.Contains(id)) continue;
                CutLayer l = RegionCut.Cut(px, W, H, p, cut, data, scale, lo, hi);
                l.Id = id;
                l.Part = cut.Str("part", id)!;
                l.Pose = pi;
                layers.Add(l);
            }
            else
                foreach (CutLayer l in DiffCut.Cut(px, W, H, p, cut, data, scale))
                    if (only is null || only.Contains(l.Id))
                    {
                        l.Pose = pi;
                        layers.Add(l);
                    }
        }

        PartsFile parts = PartsFile.Open(outDir);
        Dictionary<string, Sprite> made = [];
        foreach (CutLayer l in layers)
        {
            if (PartExtraction.ToPart(l, poses[l.Pose], scale, density) is not Sprite s)
            {
                parts.Remove(l.Id);
                log.AppendLine(l.Id + ": EMPTY (nothing new found there; any earlier cut of it removed)" + (l.Note is null ? "" : "; " + l.Note));
                continue;
            }
            Raster.SavePng(s.Image, Path.Combine(outDir, l.Id + ".png"));
            parts.Set(l.Id, s.X0, s.Y0, s.X1, s.Y1, s.Image.Width, s.Image.Height);
            made[l.Id] = s;
            log.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"{l.Id}: {s.Image.Width}x{s.Image.Height} px, box [{s.X0:0.#}, {s.Y0:0.#}, {s.X1:0.#}, {s.Y1:0.#}] in {l.Anchor.S} space (pose {l.Pose + 1})"));
        }
        parts.Save();
        if (made.Count > 0) ContextCheck.Write(px, W, H, poses, layers, made, data, scale, density, Path.Combine(outDir, "_check.png"));
        return log.ToString();
    }
}
