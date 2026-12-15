using OniArt;
using SkiaSharp;

namespace OniDuplicants;

/// <summary>
/// A PNG's pixels exactly as stored (BGRA, not premultiplied), for repairs that rewrite a file: decoding through a
/// premultiplied bitmap would shift the colour of faint edge pixels on every pass.
/// </summary>
static class ImageFile
{
    public static (byte[] Px, int W, int H) Read(string path)
    {
        using SKCodec codec = (File.Exists(path) ? SKCodec.Create(path) : throw new ArtException($"no such image: {path}"))
            ?? throw new ArtException($"not an image this tool can read: {path}");
        SKImageInfo info = new(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        SKCodecResult result = codec.GetPixels(info, out byte[] px);
        return result is SKCodecResult.Success or SKCodecResult.IncompleteInput ? (px, info.Width, info.Height)
            : throw new ArtException($"cannot decode {path}: {result}");
    }
}
