using PhoneWebcam.App.Controls;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests.Controls;

public sealed class PictureConverterTests
{
    public static TheoryData<ColorMatrix, ColorRange, bool> AllKinds => new(
        from matrix in Enum.GetValues<ColorMatrix>()
        from range in Enum.GetValues<ColorRange>()
        from half in new[] { false, true }
        select (matrix, range, half));

    [Theory]
    [MemberData(nameof(AllKinds))]
    public void Colors_match_the_standard(ColorMatrix matrix, ColorRange range, bool half)
    {
        // Neither the width nor its half is a multiple of the eight pixels that are converted at a time.
        const int width = 54, height = 20, stride = 64;
        var data = new byte[stride * height * 3 / 2];
        new Random(1).NextBytes(data);
        var picture = new Picture { Data = data, Width = width, Height = height, Stride = stride, Matrix = matrix, Range = range };
        var scale = half ? 2 : 1;
        var target = new int[width / scale * (height / scale)];

        PictureConverter.Convert(picture, target, half);

        for (var y = 0; y < height / scale; y++)
        {
            for (var x = 0; x < width / scale; x++)
            {
                var pixel = target[y * (width / scale) + x];
                var luma = half
                    ? (data[2 * y * stride + 2 * x] + data[2 * y * stride + 2 * x + 1]
                        + data[(2 * y + 1) * stride + 2 * x] + data[(2 * y + 1) * stride + 2 * x + 1] + 2) / 4
                    : data[y * stride + x];
                var chroma = (height + y * scale / 2) * stride + x * scale / 2 * 2;
                var (red, green, blue) = Expected(luma, data[chroma], data[chroma + 1], matrix, range);
                Assert.Equal(0, pixel >> 24);
                Assert.InRange((pixel >> 16) & 0xFF, red - 1, red + 1);
                Assert.InRange((pixel >> 8) & 0xFF, green - 1, green + 1);
                Assert.InRange(pixel & 0xFF, blue - 1, blue + 1);
            }
        }
    }

    [Theory]
    [InlineData(ColorRange.Limited, 16, 235)]
    [InlineData(ColorRange.Full, 0, 255)]
    public void Black_and_white_are_exact(ColorRange range, byte black, byte white)
    {
        var data = new byte[16 * 2 * 3 / 2];
        data.AsSpan().Fill(128);
        data.AsSpan(0, 16).Fill(black);
        data.AsSpan(16, 16).Fill(white);
        var target = new int[16 * 2];

        PictureConverter.Convert(new Picture { Data = data, Width = 16, Height = 2, Stride = 16, Matrix = ColorMatrix.Bt709, Range = range }, target, half: false);

        Assert.All(target[..16], pixel => Assert.Equal(0, pixel));
        Assert.All(target[16..], pixel => Assert.Equal(0xFFFFFF, pixel));
    }

    /// <summary>The formulas of ITU-R BT.601 and BT.709, written the other way round than in the converter.</summary>
    private static (int Red, int Green, int Blue) Expected(int luma, int u, int v, ColorMatrix matrix, ColorRange range)
    {
        var (y, cb, cr) = range == ColorRange.Limited
            ? ((luma - 16) / 219.0, (u - 128) / 224.0, (v - 128) / 224.0)
            : (luma / 255.0, (u - 128) / 255.0, (v - 128) / 255.0);
        var (red, green, blue) = matrix == ColorMatrix.Bt709
            ? (y + 1.5748 * cr, y - 0.1873 * cb - 0.4681 * cr, y + 1.8556 * cb)
            : (y + 1.402 * cr, y - 0.3441 * cb - 0.7141 * cr, y + 1.772 * cb);
        return (ToByte(red), ToByte(green), ToByte(blue));
    }

    private static int ToByte(double value) => (int)Math.Round(Math.Clamp(value, 0, 1) * 255);
}
