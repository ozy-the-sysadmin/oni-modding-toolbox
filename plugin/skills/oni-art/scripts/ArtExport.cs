// Exports game art and animation data for an art job (process: the oni-art skill, reference/art-with-gemini.md).
// Run it with the harness in a background instance with a save loaded:
//   test <toolbox>\plugin\skills\oni-art\scripts\ArtExport.cs "out=<folder>;dupe=0;anim=anim_loco_new_kanim/floor_floor_1_0_loop;face=Zombie"
// Steps, ';'-separated, in order:
//   out=<folder>                 where files go (created); default <run home>\art-export
//   dupe=<i>                     the Duplicant whose resolved parts are exported (Kit.Dupes() order; default 0)
//   accessories                  lists that Duplicant's accessories and symbol overrides (which build each part is from)
//   anims=<kanim>                lists the anims of a kanim (name, frames, rate)
//   symbols=<kanim>[/<prefix>]   lists the build symbols of a kanim with their frame counts (prefix filters)
//   anim=<kanim>/<anim>[/...]    exports the frames of these anims (every element: symbol, frame, matrix, alpha) and the
//                                Duplicant's resolved sprite of every symbol frame they use
//   part=<symbol>/<frames>       exports the Duplicant's resolved sprite of a symbol, frames "0-15" or "3,10"
//   build=<kanim>/<symbol>/<frames>  exports a symbol straight from a build (no Duplicant)
//   face=<face>[,<face>...]      exports the Duplicant's eyes and mouth for these faces (Db Faces ids: Neutral, Zombie,
//                                Spores, Sick, Tired...) as face_<face>_eyes.png / face_<face>_mouth.png
// Writes <out>\<symbol>_<frame>.png (the texture region, unscaled) and <out>\data.js / data.json:
//   { rate, anims: { name: { rate, frames: [[ [symbol, frame, m00, m01, m02, m10, m11, m12, alpha], ... ], ...] } },
//     sprites: { key: [x0, y0, x1, y1, flipped, pngW, pngH] }, faces: { face: { eyes: key, mouth: key } } }
// Sprite boxes are in anim units relative to the symbol's pivot (0,0); x right, y down; elements front to back.
// Every file written is game art: keep it local (git-ignored), never commit or ship it as is.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace OniTests
{
    public static class ArtExport
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly KAnimHashedString SnapEyes = "snapto_eyes", SnapMouth = "snapto_mouth";

        private sealed class Job
        {
            public string Out;
            public MinionIdentity Dupe;
            public readonly StringBuilder Anims = new StringBuilder();
            public readonly StringBuilder Sprites = new StringBuilder();
            public readonly StringBuilder Faces = new StringBuilder();
            public readonly HashSet<string> Written = new HashSet<string>();
            public readonly Dictionary<Texture, Texture2D> Readable = new Dictionary<Texture, Texture2D>();
        }

        public static IEnumerator Run(string arg, StringBuilder output)
        {
            Report r = new Report("ArtExport", output);
            Job job = new Job { Out = Path.Combine(Kit.StateDir, "art-export") };
            foreach (string raw in (arg ?? "accessories").Split(';'))
            {
                string step = raw.Trim();
                if (step.Length == 0) continue;
                int eq = step.IndexOf('=');
                string key = eq < 0 ? step : step.Substring(0, eq), val = eq < 0 ? "" : step.Substring(eq + 1);
                output.AppendLine("== " + step);
                try
                {
                    switch (key)
                    {
                        case "out": job.Out = val; break;
                        case "dupe": job.Dupe = Kit.Dupes()[int.Parse(val, Inv)]; output.AppendLine("Duplicant " + job.Dupe.name); break;
                        case "accessories": Accessories(Dupe(job), output); break;
                        case "anims": ListAnims(val, output); break;
                        case "symbols": ListSymbols(val, output); break;
                        case "anim": ExportAnims(job, val, r, output); break;
                        case "part": ExportPart(job, val, r); break;
                        case "build": ExportBuild(job, val, r); break;
                        case "face": foreach (string f in val.Split(',')) ExportFace(job, f.Trim(), r, output); break;
                        default: r.Check(false, "unknown step " + key); break;
                    }
                }
                catch (Exception ex)
                {
                    r.Check(false, step + ": " + ex);
                }
                yield return null;
            }
            if (job.Written.Count > 0 || job.Anims.Length > 0)
            {
                string json = "{\"rate\":30,\"anims\":{" + job.Anims + "},\"sprites\":{" + job.Sprites + "},\"faces\":{" + job.Faces + "}}";
                File.WriteAllText(Path.Combine(job.Out, "data.json"), json);
                File.WriteAllText(Path.Combine(job.Out, "data.js"), "window.ART_DATA=" + json + ";\n");
                output.AppendLine($"wrote {job.Written.Count} sprites and data.json to {job.Out}");
            }
            foreach (Texture2D t in job.Readable.Values) UnityEngine.Object.Destroy(t);
            r.Summary();
        }

        private static MinionIdentity Dupe(Job job) => job.Dupe != null ? job.Dupe : (job.Dupe = Kit.Dupes()[0]);

        private static string H(KAnimHashedString h) => HashCache.Get().Get(h) ?? h.HashValue.ToString(Inv);

        private static string F(float v) => v.ToString("0.###", Inv);

        private static IEnumerable<int> Frames(string s)
        {
            foreach (string part in s.Split(','))
            {
                string[] ab = part.Split('-');
                int a = int.Parse(ab[0], Inv), b = ab.Length > 1 ? int.Parse(ab[1], Inv) : a;
                for (int i = a; i <= b; i++) yield return i;
            }
        }

        // ---- listings ------------------------------------------------------------------------------------------------

        private static void Accessories(MinionIdentity m, StringBuilder o)
        {
            Accessorizer acc = m.GetComponent<Accessorizer>();
            foreach (ResourceRef<Accessory> a in acc.GetAccessories())
            {
                Accessory x = a.Get();
                if (x != null) o.AppendLine($"  {x.slot.Id,-18} {x.Id,-26} frames={x.symbol.numFrames}");
            }
            SymbolOverrideController soc = m.GetComponent<SymbolOverrideController>();
            foreach (SymbolOverrideController.SymbolEntry se in soc.GetSymbolOverrides.OrderBy(e => H(e.targetSymbol)))
                o.AppendLine($"  override {H(se.targetSymbol),-20} <- {H(se.sourceSymbol.hash),-28} prio={se.priority} frames={se.sourceSymbol.numFrames}");
        }

        private static void ListAnims(string kanim, StringBuilder o)
        {
            KAnimFileData d = Assets.GetAnim(kanim).GetData();
            for (int i = 0; i < d.animCount; i++)
            {
                KAnim.Anim a = d.GetAnim(i);
                o.AppendLine($"  {a.name} frames={a.numFrames} rate={F(a.frameRate)}");
            }
        }

        private static void ListSymbols(string val, StringBuilder o)
        {
            string[] p = val.Split('/');
            KAnim.Build b = Assets.GetAnim(p[0]).GetData().build;
            int n = 0;
            foreach (KAnim.Build.Symbol s in b.symbols)
            {
                string name = H(s.hash);
                if (p.Length > 1 && !name.StartsWith(p[1], StringComparison.OrdinalIgnoreCase)) continue;
                o.AppendLine($"  {name} frames={s.numFrames}");
                n++;
            }
            o.AppendLine($"  {n} symbols");
        }

        // ---- exports -------------------------------------------------------------------------------------------------

        private static void ExportAnims(Job job, string val, Report r, StringBuilder o)
        {
            string[] p = val.Split('/');
            KAnimFileData src = Assets.GetAnim(p[0]).GetData();
            KBatchGroupData g = KAnimBatchManager.Instance().GetBatchGroupData(src.animBatchTag);
            for (int ai = 1; ai < p.Length; ai++)
            {
                KAnim.Anim a = src.GetAnim(p[ai]);
                if (!r.Check(a != null, $"{p[0]} has {p[ai]}")) continue;
                StringBuilder js = job.Anims;
                js.Append(js.Length == 0 ? "" : ",").Append('"').Append(a.name).Append("\":{\"rate\":").Append(F(a.frameRate)).Append(",\"frames\":[");
                for (int f = 0; f < a.numFrames; f++)
                {
                    KAnim.Anim.Frame fr = g.animFrames[a.firstFrameIdx + f];
                    js.Append(f == 0 ? "[" : ",[");
                    for (int e = 0; e < fr.numElements; e++)
                    {
                        KAnim.Anim.FrameElement el = g.frameElements[fr.firstElementIdx + e];
                        Matrix2x3 t = el.transform;
                        js.Append(e == 0 ? "" : ",").Append($"[\"{H(el.symbol)}\",{el.frame},{F(t.m00)},{F(t.m01)},{F(t.m02)},{F(t.m10)},{F(t.m11)},{F(t.m12)},{F(el.multAlpha)}]");
                        ResolvedPart(job, el.symbol, el.frame);
                    }
                    js.Append(']');
                }
                js.Append("]}");
                o.AppendLine($"  {a.name}: {a.numFrames} frames at {F(a.frameRate)} fps");
            }
        }

        private static void ExportPart(Job job, string val, Report r)
        {
            string[] p = val.Split('/');
            foreach (int f in Frames(p[1])) r.Check(ResolvedPart(job, new KAnimHashedString(p[0]), f) != null, $"{p[0]} frame {f}");
        }

        private static void ExportBuild(Job job, string val, Report r)
        {
            string[] p = val.Split('/');
            KAnim.Build.Symbol sym = Assets.GetAnim(p[0]).GetData().build.GetSymbol(new KAnimHashedString(p[1]));
            if (!r.Check(sym != null, $"{p[0]} has symbol {p[1]}")) return;
            foreach (int f in Frames(p[2])) r.Check(Write(job, sym, f, p[1] + "_" + f) != null, $"{p[1]} frame {f}");
        }

        private static void ExportFace(Job job, string face, Report r, StringBuilder o)
        {
            Accessorizer acc = Dupe(job).GetComponent<Accessorizer>();
            KAnimFileData shapes = Assets.GetAnim("head_master_swap_kanim").GetData();
            KAnim.Anim anim = null;
            HashedString hash = new HashedString(face);
            for (int i = 0; i < shapes.animCount && anim == null; i++)
                if (shapes.GetAnim(i).hash == hash) anim = shapes.GetAnim(i);
            if (!r.Check(anim != null, "head_master_swap has face " + face)) return;
            KBatchGroupData g = KAnimBatchManager.Instance().GetBatchGroupData(shapes.animBatchTag);
            KAnim.Anim.Frame fr = g.animFrames[anim.firstFrameIdx];
            int eyes = -1, mouth = -1;
            for (int e = 0; e < fr.numElements; e++)
            {
                KAnim.Anim.FrameElement el = g.frameElements[fr.firstElementIdx + e];
                if (el.symbol == SnapEyes && eyes < 0) eyes = el.frame;
                if (el.symbol == SnapMouth && mouth < 0) mouth = el.frame;
            }
            Accessory ae = acc.GetAccessory(Db.Get().AccessorySlots.Eyes), am = acc.GetAccessory(Db.Get().AccessorySlots.Mouth);
            string ke = eyes >= 0 ? Write(job, ae.symbol, eyes, $"face_{face}_eyes") : null;
            string km = mouth >= 0 ? Write(job, am.symbol, mouth, $"face_{face}_mouth") : null;
            r.Check(ke != null && km != null, $"face {face}: eyes {ae.Id} frame {eyes}, mouth {am.Id} frame {mouth}");
            job.Faces.Append(job.Faces.Length == 0 ? "" : ",").Append($"\"{face}\":{{\"eyes\":\"{ke}\",\"mouth\":\"{km}\",\"eyesFrame\":{eyes},\"mouthFrame\":{mouth}}}");
            o.AppendLine($"  {face}: {ae.Id} frame {eyes}, {am.Id} frame {mouth}");
        }

        // The sprite the Duplicant really shows for a symbol frame: the highest-priority override, else its own build.
        private static string ResolvedPart(Job job, KAnimHashedString symbol, int frame)
        {
            MinionIdentity m = Dupe(job);
            KBatchedAnimController c = m.GetComponent<KBatchedAnimController>();
            if (c.hiddenSymbolsSet.Contains(symbol)) return null;
            SymbolOverrideController.SymbolEntry best = default;
            bool found = false;
            foreach (SymbolOverrideController.SymbolEntry se in m.GetComponent<SymbolOverrideController>().GetSymbolOverrides)
                if (se.targetSymbol.HashValue == symbol.HashValue &&(!found || se.priority >= best.priority)) { best = se; found = true; }
            KAnim.Build.Symbol sym = found ? best.sourceSymbol : KAnimBatchManager.Instance().GetBatchGroupData(c.batchGroupID).GetSymbol(symbol);
            return sym == null ? null : Write(job, sym, frame, H(symbol) + "_" + frame);
        }

        private static string Write(Job job, KAnim.Build.Symbol sym, int frame, string key)
        {
            if (job.Written.Contains(key)) return key;
            KBatchGroupData sg = KAnimBatchManager.Instance().GetBatchGroupData(sym.build.batchTag);
            int idx = sym.GetFrameIdx(frame);
            if (idx < 0 || idx >= sym.firstFrameIdx + sym.numFrames) return null;
            KAnim.Build.SymbolFrameInstance fi = sg.GetSymbolFrameInstance(idx);
            Texture2D atlas = sg.GetTexure(fi.buildImageIdx);
            if (atlas == null) return null;
            if (!job.Readable.TryGetValue(atlas, out Texture2D rt)) job.Readable[atlas] = rt = Readable(atlas);
            int x0 = Mathf.RoundToInt(fi.uvMin.x * rt.width), x1 = Mathf.RoundToInt(fi.uvMax.x * rt.width);
            int y0 = Mathf.RoundToInt(Mathf.Min(fi.uvMin.y, fi.uvMax.y) * rt.height), y1 = Mathf.RoundToInt(Mathf.Max(fi.uvMin.y, fi.uvMax.y) * rt.height);
            if (x1 <= x0 || y1 <= y0) return null;
            Directory.CreateDirectory(job.Out);
            Texture2D crop = new Texture2D(x1 - x0, y1 - y0, TextureFormat.RGBA32, false);
            crop.SetPixels(rt.GetPixels(x0, y0, x1 - x0, y1 - y0));
            crop.Apply();
            File.WriteAllBytes(Path.Combine(job.Out, key + ".png"), EncodePng(crop));
            UnityEngine.Object.Destroy(crop);
            job.Sprites.Append(job.Sprites.Length == 0 ? "" : ",").Append($"\"{key}\":[{F(fi.bboxMin.x)},{F(fi.bboxMin.y)},{F(fi.bboxMax.x)},{F(fi.bboxMax.y)},{(fi.uvMin.y > fi.uvMax.y ? 1 : 0)},{x1 - x0},{y1 - y0}]");
            job.Written.Add(key);
            return key;
        }

        // ImageConversion through reflection: referencing its module directly breaks the test build (netstandard 2.1).
        private static byte[] EncodePng(Texture2D t) =>
            (byte[])Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule")
                .GetMethod("EncodeToPNG", new[] { typeof(Texture2D) }).Invoke(null, new object[] { t });

        // Game atlases are not readable: copy through a render texture.
        private static Texture2D Readable(Texture2D src)
        {
            RenderTexture rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, rt);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D t = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return t;
        }
    }
}
