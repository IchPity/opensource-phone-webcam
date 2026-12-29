namespace PhoneWebcam.Simulator.Video;

/// <summary>
/// The number of a frame as a row of black and white squares in the lower left corner of the finished picture,
/// so that programs can check which picture reached them. Each square measures 1/45 of the picture height and the row
/// starts one square away from both edges. From the left: white, black, white, black, then the lowest 16 bits of the
/// number and 4 bits of checksum (exclusive or of the four groups of 4 bits), highest bit first, white for one.
/// </summary>
internal static class FrameCode
{
    private const int StartPattern = 0b1010;
    private const int Squares = 24;
    private const byte Black = 16;
    private const byte White = 235;

    public static void Write(Span<byte> picture, int width, int height, uint number)
    {
        var bits = Encode((ushort)number);
        var size = SquareSize(height);
        var chroma = picture[(width * height)..];
        for (var i = 0; i < Squares; i++)
        {
            var luma = ((bits >> (Squares - 1 - i)) & 1) == 1 ? White : Black;
            var left = size * (i + 1);
            for (var y = height - (2 * size); y < height - size; y++)
            {
                picture.Slice((y * width) + left, size).Fill(luma);
            }

            for (var y = (height / 2) - size; y < (height - size) / 2; y++)
            {
                chroma.Slice((y * width) + left, size).Fill(128);
            }
        }
    }

    /// <returns>Null if there is no readable code in the picture.</returns>
    public static ushort? Read(ReadOnlySpan<byte> luma, int width, int height, int stride)
    {
        var size = SquareSize(height);
        if (size < 4 || size * (Squares + 1) > width)
        {
            return null;
        }

        var bits = 0;
        for (var i = 0; i < Squares; i++)
        {
            var sum = 0;
            for (var y = size / 4; y < size * 3 / 4; y++)
            {
                for (var x = size / 4; x < size * 3 / 4; x++)
                {
                    sum += luma[((height - (2 * size) + y) * stride) + (size * (i + 1)) + x];
                }
            }

            var pixels = ((size * 3 / 4) - (size / 4)) * ((size * 3 / 4) - (size / 4));
            bits = (bits << 1) | (sum / pixels > 125 ? 1 : 0);
        }

        var number = (ushort)(bits >> 4);
        return bits == Encode(number) ? number : null;
    }

    // Even, because two rows and columns share their color.
    private static int SquareSize(int height) => height / 45 & ~1;

    private static int Encode(ushort number)
    {
        var check = (number >> 12) ^ (number >> 8) ^ (number >> 4) ^ number;
        return (StartPattern << 20) | (number << 4) | (check & 0xF);
    }
}
