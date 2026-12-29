using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.Simulator.Video;

/// <summary>
/// The world in front of the simulated camera, always upright: a landscape with an arrow that points up.
/// Kept in the color format of the video, with the origin in the middle and one unit per pixel.
/// </summary>
internal sealed class Scene
{
    /// <summary>Large enough for the corners of the camera picture at any rotation.</summary>
    public const int Size = 2400;

    private const int BlurSize = 48;

    private readonly byte[] _luma = new byte[Size * Size];
    private readonly byte[] _chroma = new byte[Size * Size / 2];
    private readonly float[] _blurred = new float[BlurSize * BlurSize * 3];

    public Scene(Facing facing)
    {
        using var bitmap = Paint(facing);
        Convert(bitmap);
        Blur();
    }

    public byte Luma(double x, double y)
    {
        x = Math.Clamp(x + (Size / 2), 0, Size - 1.001);
        y = Math.Clamp(y + (Size / 2), 0, Size - 1.001);
        int left = (int)x, top = (int)y;
        double right = x - left, bottom = y - top;
        var index = (top * Size) + left;
        return (byte)((((_luma[index] * (1 - right)) + (_luma[index + 1] * right)) * (1 - bottom))
                      + (((_luma[index + Size] * (1 - right)) + (_luma[index + Size + 1] * right)) * bottom));
    }

    public (byte U, byte V) Chroma(double x, double y)
    {
        var column = (int)Math.Clamp((x + (Size / 2)) / 2, 0, (Size / 2) - 1);
        var row = (int)Math.Clamp((y + (Size / 2)) / 2, 0, (Size / 2) - 1);
        var index = (row * Size) + (column * 2);
        return (_chroma[index], _chroma[index + 1]);
    }

    /// <summary>The same place in a very blurred version, for the borders of the framing "blur".</summary>
    public (byte Y, byte U, byte V) Blurred(double x, double y)
    {
        x = Math.Clamp(((x / Size) + 0.5) * BlurSize, 0, BlurSize - 1.001);
        y = Math.Clamp(((y / Size) + 0.5) * BlurSize, 0, BlurSize - 1.001);
        int left = (int)x, top = (int)y;
        float right = (float)(x - left), bottom = (float)(y - top);
        Span<float> result = stackalloc float[3];
        for (var i = 0; i < 3; i++)
        {
            var index = (((top * BlurSize) + left) * 3) + i;
            var upper = (_blurred[index] * (1 - right)) + (_blurred[index + 3] * right);
            var lower = (_blurred[index + (BlurSize * 3)] * (1 - right)) + (_blurred[index + (BlurSize * 3) + 3] * right);
            result[i] = (upper * (1 - bottom)) + (lower * bottom);
        }

        return ((byte)result[0], (byte)result[1], (byte)result[2]);
    }

    private static Bitmap Paint(Facing facing)
    {
        var isFront = facing == Facing.Front;
        var bitmap = new Bitmap(Size, Size, PixelFormat.Format32bppRgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.TranslateTransform(Size / 2, Size / 2);

        const int half = Size / 2;
        const int horizon = 130;
        var sky = new Rectangle(-half, -half, Size, half + horizon);
        var ground = new Rectangle(-half, horizon, Size, half - horizon);
        using (var brush = new LinearGradientBrush(
                   sky,
                   isFront ? Color.FromArgb(60, 40, 110) : Color.FromArgb(30, 90, 170),
                   isFront ? Color.FromArgb(250, 170, 120) : Color.FromArgb(200, 230, 250),
                   LinearGradientMode.Vertical))
        {
            graphics.FillRectangle(brush, sky);
        }

        using (var brush = new LinearGradientBrush(ground, Color.FromArgb(110, 170, 80), Color.FromArgb(30, 70, 40), LinearGradientMode.Vertical))
        {
            graphics.FillRectangle(brush, ground);
        }

        graphics.FillEllipse(isFront ? Brushes.OrangeRed : Brushes.Gold, -560, -320, 150, 150);
        graphics.FillRectangle(Brushes.Bisque, 380, 0, 220, 190);
        graphics.FillPolygon(Brushes.Firebrick, [new Point(350, 0), new Point(490, -120), new Point(630, 0)]);
        graphics.FillRectangle(Brushes.SaddleBrown, 465, 90, 50, 100);
        graphics.FillRectangle(Brushes.SaddleBrown, -500, 60, 30, 140);
        graphics.FillEllipse(Brushes.ForestGreen, -580, -90, 190, 190);

        graphics.FillPolygon(
            Brushes.White,
            [
                new Point(0, -330), new Point(140, -180), new Point(55, -180), new Point(55, -50),
                new Point(-55, -50), new Point(-55, -180), new Point(-140, -180),
            ]);
        using var font = new Font(FontFamily.GenericSansSerif, 60, FontStyle.Bold, GraphicsUnit.Pixel);
        using var centered = new StringFormat { Alignment = StringAlignment.Center };
        graphics.DrawString("UP", font, Brushes.DarkSlateBlue, 0, -190, centered);
        graphics.DrawString(isFront ? "FRONT CAMERA" : "BACK CAMERA", font, Brushes.White, 0, 270, centered);
        return bitmap;
    }

    /// <summary>BT.709 in limited range, like the video.</summary>
    private unsafe void Convert(Bitmap bitmap)
    {
        var data = bitmap.LockBits(new Rectangle(0, 0, Size, Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        for (var y = 0; y < Size; y++)
        {
            var row = (byte*)data.Scan0 + (y * data.Stride);
            for (var x = 0; x < Size; x++)
            {
                double b = row[x * 4], g = row[(x * 4) + 1], r = row[(x * 4) + 2];
                var luma = (0.2126 * r) + (0.7152 * g) + (0.0722 * b);
                _luma[(y * Size) + x] = (byte)Math.Round(16 + (luma * 219 / 255));
                if (x % 2 == 0 && y % 2 == 0)
                {
                    var index = (y / 2 * Size) + x;
                    _chroma[index] = (byte)Math.Round(128 + ((b - luma) / 1.8556 * 224 / 255));
                    _chroma[index + 1] = (byte)Math.Round(128 + ((r - luma) / 1.5748 * 224 / 255));
                }
            }
        }

        bitmap.UnlockBits(data);
    }

    private void Blur()
    {
        const int block = Size / BlurSize;
        for (var row = 0; row < BlurSize; row++)
        {
            for (var column = 0; column < BlurSize; column++)
            {
                double luma = 0, u = 0, v = 0;
                for (var y = 0; y < block; y++)
                {
                    for (var x = 0; x < block; x++)
                    {
                        luma += _luma[(((row * block) + y) * Size) + (column * block) + x];
                        var index = (((row * block) + y) / 2 * Size) + ((((column * block) + x) / 2) * 2);
                        u += _chroma[index];
                        v += _chroma[index + 1];
                    }
                }

                var target = ((row * BlurSize) + column) * 3;
                _blurred[target] = (float)(luma / (block * block));
                _blurred[target + 1] = (float)(u / (block * block));
                _blurred[target + 2] = (float)(v / (block * block));
            }
        }
    }
}
