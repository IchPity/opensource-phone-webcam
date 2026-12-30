using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Controls;

/// <summary>
/// Turns NV12 into what Windows shows on the screen: blue, green, red and one unused byte for each pixel.
/// Works on eight pixels at a time, because this runs for every picture of the preview.
/// </summary>
internal static class PictureConverter
{
    /// <summary>Pixels that are converted at a time. The result cannot be narrower.</summary>
    private const int Step = 8;

    /// <summary>The factors below are multiplied by this power of two.</summary>
    private const int Precision = 16;

    /// <param name="half">Halves width and height, for pictures that are shown much smaller than they are.</param>
    public static void Convert(in Picture picture, Span<int> target, bool half)
    {
        var scale = half ? 2 : 1;
        var (width, height) = (picture.Width / scale, picture.Height / scale);
        var colors = new Colors(picture.Matrix, picture.Range);
        for (var y = 0; y < height; y++)
        {
            var luma = picture.Data.Slice(y * scale * picture.Stride, picture.Width);
            var chroma = picture.Data.Slice((picture.Height + y * scale / 2) * picture.Stride, picture.Width);
            var row = target.Slice(y * width, width);
            if (half)
            {
                ConvertHalf(luma, picture.Data.Slice((y * scale + 1) * picture.Stride, picture.Width), chroma, row, colors);
            }
            else
            {
                Convert(luma, chroma, row, colors);
            }
        }
    }

    private static void Convert(ReadOnlySpan<byte> luma, ReadOnlySpan<byte> chroma, Span<int> target, in Colors colors)
    {
        for (var start = 0; start < target.Length; start += Step)
        {
            // The last step may overlap the one before it.
            var x = Math.Min(start, target.Length - Step);
            var uv = Widen(chroma[x..]);
            var pixels = colors.Mix(
                Widen(luma[x..]),
                Vector256.Shuffle(uv, Vector256.Create(0, 0, 2, 2, 4, 4, 6, 6)),
                Vector256.Shuffle(uv, Vector256.Create(1, 1, 3, 3, 5, 5, 7, 7)));
            pixels.CopyTo(target[x..]);
        }
    }

    private static void ConvertHalf(
        ReadOnlySpan<byte> luma, ReadOnlySpan<byte> nextLuma, ReadOnlySpan<byte> chroma, Span<int> target, in Colors colors)
    {
        for (var start = 0; start < target.Length; start += Step)
        {
            var x = Math.Min(start, target.Length - Step);
            var uv = WidenPairs(chroma[(2 * x)..]);
            var sum = SumPairs(luma[(2 * x)..]) + SumPairs(nextLuma[(2 * x)..]) + Vector256.Create(2);
            var pixels = colors.Mix(sum >>> 2, uv & Vector256.Create(0xFF), uv >>> 8);
            pixels.CopyTo(target[x..]);
        }
    }

    /// <summary>Eight bytes, one in each number.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> Widen(ReadOnlySpan<byte> bytes)
    {
        var shorts = Vector128.WidenLower(Vector128.CreateScalar(MemoryMarshal.Read<ulong>(bytes)).AsByte());
        return Vector256.Create(Vector128.WidenLower(shorts), Vector128.WidenUpper(shorts)).AsInt32();
    }

    /// <summary>Sixteen bytes, two in each number.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> WidenPairs(ReadOnlySpan<byte> bytes)
    {
        var pairs = Vector128.Create(bytes[..16]).AsUInt16();
        return Vector256.Create(Vector128.WidenLower(pairs), Vector128.WidenUpper(pairs)).AsInt32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<int> SumPairs(ReadOnlySpan<byte> bytes)
    {
        var pairs = WidenPairs(bytes);
        return (pairs & Vector256.Create(0xFF)) + (pairs >>> 8);
    }

    /// <summary>How much each part of a pixel in the picture counts for red, green and blue.</summary>
    private readonly struct Colors
    {
        private readonly Vector256<int> _black;
        private readonly Vector256<int> _luma;
        private readonly Vector256<int> _redV;
        private readonly Vector256<int> _greenU;
        private readonly Vector256<int> _greenV;
        private readonly Vector256<int> _blueU;

        public Colors(ColorMatrix matrix, ColorRange range)
        {
            var (red, blue) = matrix == ColorMatrix.Bt601 ? (0.299, 0.114) : (0.2126, 0.0722);
            var green = 1 - red - blue;
            var isLimited = range == ColorRange.Limited;
            var color = 2 * (isLimited ? 255 / 224.0 : 1);
            _black = Vector256.Create(isLimited ? 16 : 0);
            _luma = Factor(isLimited ? 255 / 219.0 : 1);
            _redV = Factor(color * (1 - red));
            _greenU = Factor(color * (1 - blue) * blue / green);
            _greenV = Factor(color * (1 - red) * red / green);
            _blueU = Factor(color * (1 - blue));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<int> Mix(Vector256<int> y, Vector256<int> u, Vector256<int> v)
        {
            y = (y - _black) * _luma + Vector256.Create(1 << (Precision - 1));
            u -= Vector256.Create(128);
            v -= Vector256.Create(128);
            return ToByte(y + _blueU * u) | (ToByte(y - _greenU * u - _greenV * v) << 8) | (ToByte(y + _redV * v) << 16);
        }

        private static Vector256<int> Factor(double value) => Vector256.Create((int)Math.Round(value * (1 << Precision)));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static Vector256<int> ToByte(Vector256<int> value) =>
            Vector256.Min(Vector256.Max(value >> Precision, Vector256<int>.Zero), Vector256.Create(255));
    }
}
