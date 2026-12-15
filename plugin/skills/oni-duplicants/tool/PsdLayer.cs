namespace OniDuplicants;

/// <summary>A PSD layer as full-canvas BGRA pixels (written) or its own rectangle (read).</summary>
sealed class PsdLayer
{
    public required string Name { get; init; }
    public bool Hidden { get; init; }

    /// <summary>Left, top, right, bottom on the canvas.</summary>
    public int Left { get; init; }
    public int Top { get; init; }
    public int Right { get; init; }
    public int Bottom { get; init; }

    /// <summary>BGRA pixels of the layer's rectangle.</summary>
    public required byte[] Px { get; init; }

    public int W => Right - Left;
    public int H => Bottom - Top;
}
