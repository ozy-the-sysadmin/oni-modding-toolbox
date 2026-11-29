using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace OniProbe
{
    /// <summary>
    /// screenshot?path=&amp;maxw=1600&amp;x=&amp;y=&amp;w=&amp;h= : the rendered game view including UI, captured at end of frame
    /// from the back buffer (works while the window is covered or unfocused, as long as the game renders). x/y/w/h is
    /// an optional crop in full-resolution pixels, top-left origin; the result is then scaled down (area average) to
    /// at most maxw pixels wide (0 = no scaling). Never a copy of the desktop: only the game's own rendered frame.
    /// </summary>
    internal static class Shots
    {
        // Unity's player has CaptureScreenshotAsTexture; Moono's engine only CaptureScreenshot(path), which writes the
        // rendered frame (UI included) to a PNG a few frames later. Checked by reflection so this class still JIT-compiles there.
        private static readonly bool hasAsTexture =
            typeof(ScreenCapture).GetMethod("CaptureScreenshotAsTexture", Type.EmptyTypes) != null;
        private const float FileWaitSeconds = 10f;

        public static IEnumerator Take(Req r)
        {
            yield return new WaitForEndOfFrame();
            Texture2D shot = null;
            string reply = null;
            string source = "back buffer";
            if (hasAsTexture)
            {
                try
                {
                    shot = CaptureAsTexture();
                }
                catch (Exception e)
                {
                    reply = "ERR screenshot failed: " + e;
                }
            }
            else
            {
                source = "ScreenCapture.CaptureScreenshot file";
                string tmp = Path.Combine(Probe.OutDir, "capture-" + System.DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture) + ".png");
                try
                {
                    Directory.CreateDirectory(Probe.OutDir);
                    ScreenCapture.CaptureScreenshot(tmp);
                }
                catch (Exception e)
                {
                    reply = "ERR screenshot failed: " + e;
                }
                byte[] png = null;
                if (reply == null)
                {
                    // Wait until the file exists and its size has stopped changing for one frame.
                    float until = Time.realtimeSinceStartup + FileWaitSeconds;
                    long last = -1;
                    while (png == null && Time.realtimeSinceStartup < until)
                    {
                        yield return null;
                        png = ReadWhenComplete(tmp, ref last);
                    }
                    if (png == null)
                    {
                        reply = "ERR screenshot: no PNG from ScreenCapture.CaptureScreenshot within " + FileWaitSeconds +
                            " s (headless, minimised or not rendering?)";
                    }
                }
                TryDelete(tmp);
                if (png != null)
                {
                    shot = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!LoadPng(shot, png))
                    {
                        UnityEngine.Object.Destroy(shot);
                        shot = null;
                        reply = "ERR screenshot: the captured PNG could not be decoded";
                    }
                }
            }
            if (shot != null)
            {
                try
                {
                    reply = Capture(shot, r) + " source=" + source;
                }
                catch (Exception e)
                {
                    reply = "ERR screenshot failed: " + e;
                }
                finally
                {
                    UnityEngine.Object.Destroy(shot);
                }
            }
            r.Reply(reply ?? "ERR screenshot: nothing captured");
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static Texture2D CaptureAsTexture() => ScreenCapture.CaptureScreenshotAsTexture();

        // ImageConversion.LoadImage by reflection: binding it at compile time drags in its ReadOnlySpan overload, whose
        // netstandard 2.1 reference a net48 build cannot take (CS1705).
        private static MethodInfo loadImage;

        private static bool LoadPng(Texture2D tex, byte[] png)
        {
            if (loadImage == null)
            {
                loadImage = typeof(ImageConversion).GetMethod("LoadImage", BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(Texture2D), typeof(byte[]) }, null);
            }
            return loadImage != null && (bool)loadImage.Invoke(null, new object[] { tex, png });
        }

        private static byte[] ReadWhenComplete(string path, ref long last)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }
                long len = new FileInfo(path).Length;
                if (len == 0 || len != last)
                {
                    last = len;
                    return null;
                }
                return File.ReadAllBytes(path);
            }
            catch (IOException)
            {
                return null;   // still being written
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
            }
        }

        private static string Capture(Texture2D shot, Req r)
        {
            {
                int sw = shot.width, sh = shot.height;
                int x = r.GetI("x", 0), y = r.GetI("y", 0);
                int w = r.GetI("w", sw - x), h = r.GetI("h", sh - y);
                x = Mathf.Clamp(x, 0, sw - 1);
                y = Mathf.Clamp(y, 0, sh - 1);
                w = Mathf.Clamp(w, 1, sw - x);
                h = Mathf.Clamp(h, 1, sh - y);
                int maxw = r.GetI("maxw", 1600);
                Color32[] src = shot.GetPixels32();
                // Texture rows run bottom-up; the crop is given top-down.
                int y0 = sh - y - h;
                int ow = w, oh = h;
                if (maxw > 0 && w > maxw)
                {
                    ow = maxw;
                    oh = Math.Max(1, (int)Math.Round(h * (double)maxw / w));
                }
                Color32[] dst = new Color32[ow * oh];
                if (ow == w && oh == h)
                {
                    for (int j = 0; j < h; j++)
                    {
                        Array.Copy(src, (y0 + j) * sw + x, dst, j * ow, w);
                    }
                    // The back buffer's alpha is not meaningful; make the PNG opaque.
                    for (int i = 0; i < dst.Length; i++)
                    {
                        dst[i].a = 255;
                    }
                }
                else
                {
                    Downscale(src, sw, x, y0, w, h, dst, ow, oh);
                }
                Texture2D outTex = new Texture2D(ow, oh, TextureFormat.RGBA32, false);
                try
                {
                    outTex.SetPixels32(dst);
                    outTex.Apply(false);
                    byte[] png = outTex.EncodeToPNG();
                    string path = r.Get("path");
                    if (string.IsNullOrEmpty(path))
                    {
                        path = Path.Combine(Probe.OutDir, "shot-" + System.DateTime.Now.ToString("HHmmss-fff", CultureInfo.InvariantCulture) + ".png");
                    }
                    string dir = Path.GetDirectoryName(Path.GetFullPath(path));
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(path, png);
                    return string.Format(CultureInfo.InvariantCulture,
                        "ok {0}\nscreen={1}x{2} crop={3},{4},{5}x{6} image={7}x{8} scale={9:F3} (image px * {10:F3} + crop origin = screen px, top-left origin) bytes={11}",
                        path, sw, sh, x, y, w, h, ow, oh, (double)ow / w, (double)w / ow, png.Length);
                }
                finally
                {
                    UnityEngine.Object.Destroy(outTex);
                }
            }
        }

        /// <summary>Area-average downscale of a bottom-up region of src into dst (ow x oh, bottom-up).</summary>
        private static void Downscale(Color32[] src, int sw, int x0, int y0, int w, int h, Color32[] dst, int ow, int oh)
        {
            double fx = (double)w / ow, fy = (double)h / oh;
            for (int j = 0; j < oh; j++)
            {
                int sy0 = (int)(j * fy), sy1 = Math.Max(sy0 + 1, Math.Min(h, (int)((j + 1) * fy)));
                for (int i = 0; i < ow; i++)
                {
                    int sx0 = (int)(i * fx), sx1 = Math.Max(sx0 + 1, Math.Min(w, (int)((i + 1) * fx)));
                    int rr = 0, gg = 0, bb = 0, n = 0;
                    for (int yy = sy0; yy < sy1; yy++)
                    {
                        int row = (y0 + yy) * sw + x0;
                        for (int xx = sx0; xx < sx1; xx++)
                        {
                            Color32 c = src[row + xx];
                            rr += c.r;
                            gg += c.g;
                            bb += c.b;
                            n++;
                        }
                    }
                    dst[j * ow + i] = new Color32((byte)(rr / n), (byte)(gg / n), (byte)(bb / n), 255);
                }
            }
        }
    }
}
