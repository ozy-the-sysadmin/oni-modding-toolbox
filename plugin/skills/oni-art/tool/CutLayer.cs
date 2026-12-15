namespace OniArt;

/// <summary>
/// One output of a context cut: an RGBA layer over its pose panel (premultiplied floats), the element whose space it
/// goes into, the job.js part it stands for and the pose it was cut from.
/// </summary>
sealed class CutLayer
{
    public required string Id { get; set; }
    public required string Part { get; set; }
    public required PosedElement Anchor { get; init; }
    public required float[] Rgba { get; init; }
    public int Pose { get; set; }
    public string? Note { get; init; }
}
