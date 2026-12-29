namespace PhoneWebcam.Core;

public delegate void PictureHandler(in Picture picture);

public enum ColorMatrix
{
    Bt601 = 1,
    Bt709 = 2,
}

public enum ColorRange
{
    Limited = 1,
    Full = 2,
}

/// <summary>A decoded picture in NV12: all rows of the Y plane, then all rows of the UV plane.</summary>
public readonly ref struct Picture
{
    public required ReadOnlySpan<byte> Data { get; init; }

    public required int Width { get; init; }

    public required int Height { get; init; }

    /// <summary>Bytes per row of both planes.</summary>
    public required int Stride { get; init; }

    public ColorMatrix Matrix { get; init; }

    public ColorRange Range { get; init; }

    /// <summary>Increases with every picture.</summary>
    public long Sequence { get; init; }
}
