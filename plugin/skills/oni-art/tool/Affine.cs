using SkiaSharp;

namespace OniArt;

/// <summary>An anim matrix: x' = M00 x + M01 y + M02, y' = M10 x + M11 y + M12 (the order the exports write).</summary>
readonly record struct Affine(double M00, double M01, double M02, double M10, double M11, double M12)
{
    public static readonly Affine Identity = new(1, 0, 0, 0, 1, 0);

    public static Affine From(double[] m) => new(m[0], m[1], m[2], m[3], m[4], m[5]);

    /// <summary>Scale about the origin, then move.</summary>
    public static Affine ScaleThenMove(double scale, double dx, double dy) => new(scale, 0, dx, 0, scale, dy);

    /// <summary>b first, then a.</summary>
    public static Affine operator *(Affine a, Affine b) => new(
        a.M00 * b.M00 + a.M01 * b.M10, a.M00 * b.M01 + a.M01 * b.M11, a.M00 * b.M02 + a.M01 * b.M12 + a.M02,
        a.M10 * b.M00 + a.M11 * b.M10, a.M10 * b.M01 + a.M11 * b.M11, a.M10 * b.M02 + a.M11 * b.M12 + a.M12);

    public Affine Inverse()
    {
        double det = M00 * M11 - M01 * M10, a = M11 / det, b = -M01 / det, c = -M10 / det, d = M00 / det;
        return new(a, b, -(a * M02 + b * M12), c, d, -(c * M02 + d * M12));
    }

    public (double X, double Y) Apply(double x, double y) => (M00 * x + M01 * y + M02, M10 * x + M11 * y + M12);

    public SKMatrix ToSkia() => new((float)M00, (float)M01, (float)M02, (float)M10, (float)M11, (float)M12, 0, 0, 1);
}
