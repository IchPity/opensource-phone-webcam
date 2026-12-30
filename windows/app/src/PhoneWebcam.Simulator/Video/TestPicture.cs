using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using PhoneWebcam.Core;
using PhoneWebcam.Core.Video;

namespace PhoneWebcam.Simulator.Video;

/// <summary>How the phone looks at the world and what it makes of it.</summary>
/// <param name="Rotation">Rotation the phone applies to the raw camera picture.</param>
/// <param name="Upright">Rotation that would make it upright. If the two differ, the picture leans.</param>
internal readonly record struct View(
    int Width,
    int Height,
    Facing Facing,
    double Rotation,
    double Upright,
    double Zoom,
    double Exposure,
    bool Mirror,
    Framing Framing,
    string Caption);

/// <summary>
/// Draws the finished picture of the simulated phone in NV12: the scene, a ball that circles around the arrow,
/// frame number and time, a caption with the settings, and the frame code for programs.
/// </summary>
internal sealed class TestPicture
{
    // The raw picture of the camera, in units of the scene.
    private const double CameraWidth = 1920;
    private const double CameraHeight = 1440;

    private const int GlyphWidth = 40;
    private const int GlyphHeight = 76;
    private const string Glyphs = "0123456789:. ";
    private const double TextTop = 25;

    private readonly Dictionary<Facing, Scene> _scenes = [];
    private readonly byte[][] _glyphs = [.. Glyphs.Select(PaintGlyph)];
    private byte[] _background = [];
    private View _backgroundView;

    /// <summary>The same number, time and view always give the same picture.</summary>
    /// <param name="isLit">Paints everything white, except for the frame code.</param>
    public void Draw(Span<byte> picture, uint number, TimeSpan time, in View view, bool isLit = false)
    {
        if (isLit)
        {
            picture[..(view.Width * view.Height)].Fill(235);
            picture[(view.Width * view.Height)..].Fill(128);
            FrameCode.Write(picture, view.Width, view.Height, number);
            return;
        }

        if (view != _backgroundView)
        {
            _background = DrawBackground(view);
            _backgroundView = view;
        }

        _background.CopyTo(picture);
        var transform = new Transform(view);
        DrawBall(picture, view, transform, time);
        DrawText(picture, view, transform, $"{number:D6} {(int)time.TotalMinutes:D2}:{time.Seconds:D2}.{time.Milliseconds:D3}");
        FrameCode.Write(picture, view.Width, view.Height, number);
    }

    private byte[] DrawBackground(View view)
    {
        if (!_scenes.TryGetValue(view.Facing, out var scene))
        {
            _scenes[view.Facing] = scene = new Scene(view.Facing);
        }

        var (width, height) = (view.Width, view.Height);
        var picture = new byte[PictureBuffer.SizeOf(width, height)];
        var inside = new Transform(view);
        var outside = new Transform(view with { Framing = Framing.Fill });
        var brightness = Math.Pow(2, view.Exposure / 2);

        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++)
            {
                double luma = 16;
                if (inside.ShowsCamera(x, y))
                {
                    var (sceneX, sceneY) = inside.ToScene(x, y);
                    luma = scene.Luma(sceneX, sceneY);
                }
                else if (view.Framing == Framing.Blur)
                {
                    var (sceneX, sceneY) = outside.ToScene(x, y);
                    luma = 16 + ((scene.Blurred(sceneX, sceneY).Y - 16) * 0.5);
                }

                picture[(y * width) + x] = (byte)Math.Clamp(16 + ((luma - 16) * brightness), 16, 235);
            }
        });
        Parallel.For(0, height / 2, row =>
        {
            for (var column = 0; column < width / 2; column++)
            {
                byte u = 128, v = 128;
                var (x, y) = ((column * 2) + 0.5, (row * 2) + 0.5);
                if (inside.ShowsCamera(x, y))
                {
                    var (sceneX, sceneY) = inside.ToScene(x, y);
                    (u, v) = scene.Chroma(sceneX, sceneY);
                }
                else if (view.Framing == Framing.Blur)
                {
                    var (sceneX, sceneY) = outside.ToScene(x, y);
                    (_, u, v) = scene.Blurred(sceneX, sceneY);
                }

                var index = (width * height) + (row * width) + (column * 2);
                picture[index] = u;
                picture[index + 1] = v;
            }
        });

        DrawCaption(picture, view);
        return picture;
    }

    private static void DrawBall(Span<byte> picture, View view, Transform transform, TimeSpan time)
    {
        var angle = time.TotalSeconds * Math.PI / 2;
        var (x, y) = transform.FromScene(Math.Sin(angle) * 280, -80 - (Math.Cos(angle) * 280));
        var radius = 34 * transform.Scale;
        for (var row = Math.Max(0, (int)(y - radius)); row <= Math.Min(view.Height - 1, y + radius); row++)
        {
            for (var column = Math.Max(0, (int)(x - radius)); column <= Math.Min(view.Width - 1, x + radius); column++)
            {
                if (double.Hypot(column - x, row - y) <= radius)
                {
                    SetPixel(picture, view, column, row, 90, 90, 230);
                }
            }
        }
    }

    private void DrawText(Span<byte> picture, View view, Transform transform, string text)
    {
        var textWidth = text.Length * GlyphWidth;
        var left = -textWidth / 2.0;
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var (cornerX, cornerY) in new[] { (left, TextTop), (-left, TextTop), (left, TextTop + GlyphHeight), (-left, TextTop + GlyphHeight) })
        {
            var (x, y) = transform.FromScene(cornerX, cornerY);
            (minX, minY, maxX, maxY) = (Math.Min(minX, x), Math.Min(minY, y), Math.Max(maxX, x), Math.Max(maxY, y));
        }

        for (var row = Math.Max(0, (int)minY); row <= Math.Min(view.Height - 1, maxY); row++)
        {
            for (var column = Math.Max(0, (int)minX); column <= Math.Min(view.Width - 1, maxX); column++)
            {
                var (sceneX, sceneY) = transform.ToScene(column, row);
                var (x, y) = ((int)Math.Floor(sceneX - left), (int)Math.Floor(sceneY - TextTop));
                if (x >= 0 && x < textWidth && y is >= 0 and < GlyphHeight)
                {
                    var glyph = _glyphs[Glyphs.IndexOf(text[x / GlyphWidth])];
                    SetPixel(picture, view, column, row, (byte)(30 + (glyph[(y * GlyphWidth) + (x % GlyphWidth)] * 205 / 255)), 128, 128);
                }
            }
        }
    }

    private static void DrawCaption(byte[] picture, View view)
    {
        var height = view.Height / 36 * 3 / 2;
        using var font = new Font(FontFamily.GenericSansSerif, view.Height / 36, FontStyle.Bold, GraphicsUnit.Pixel);
        using var ruler = new Bitmap(1, 1);
        using var graphics = Graphics.FromImage(ruler);
        var text = graphics.MeasureString(view.Caption, font, PointF.Empty, StringFormat.GenericTypographic);
        var width = Math.Min(view.Width, (int)text.Width + (height / 2));

        var mask = PaintText(view.Caption, font, width, height);
        for (var i = 0; i < mask.Length; i++)
        {
            SetPixel(picture, view, i % width, i / width, (byte)(30 + (mask[i] * 205 / 255)), 128, 128);
        }
    }

    private static byte[] PaintGlyph(char glyph)
    {
        using var font = new Font("Consolas", 66, FontStyle.Bold, GraphicsUnit.Pixel);
        return PaintText(glyph.ToString(), font, GlyphWidth, GlyphHeight);
    }

    /// <summary>White text on black, one byte per pixel.</summary>
    private static unsafe byte[] PaintText(string text, Font font, int width, int height)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            graphics.DrawString(text, font, Brushes.White, 0, 0, StringFormat.GenericTypographic);
        }

        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        var mask = new byte[width * height];
        for (var i = 0; i < mask.Length; i++)
        {
            mask[i] = ((byte*)data.Scan0 + (i / width * data.Stride))[i % width * 4];
        }

        bitmap.UnlockBits(data);
        return mask;
    }

    private static void SetPixel(Span<byte> picture, View view, int x, int y, byte luma, byte u, byte v)
    {
        picture[(y * view.Width) + x] = luma;
        var index = (view.Width * view.Height) + (y / 2 * view.Width) + (x & ~1);
        picture[index] = u;
        picture[index + 1] = v;
    }

    /// <summary>Converts between pixels of the finished picture and places in the scene.</summary>
    private readonly struct Transform
    {
        private readonly double _centerX;
        private readonly double _centerY;
        private readonly double _flip;
        private readonly double _framing;
        private readonly double _zoom;
        private readonly (double Sin, double Cos) _lean;
        private readonly (double Sin, double Cos) _rotation;

        public Transform(View view)
        {
            _centerX = (view.Width - 1) / 2.0;
            _centerY = (view.Height - 1) / 2.0;
            _flip = view.Mirror ? -1 : 1;
            _framing = Geometry.Scale(view.Framing == Framing.Fill, CameraWidth, CameraHeight, view.Width, view.Height, view.Rotation);
            _zoom = view.Zoom;
            _lean = Math.SinCos(double.DegreesToRadians(view.Rotation - view.Upright));
            _rotation = Math.SinCos(double.DegreesToRadians(view.Rotation));
        }

        public double Scale => _framing * _zoom;

        public (double X, double Y) ToScene(double x, double y)
        {
            var (viewX, viewY) = ((x - _centerX) * _flip / Scale, (y - _centerY) / Scale);
            return ((viewX * _lean.Cos) + (viewY * _lean.Sin), (viewY * _lean.Cos) - (viewX * _lean.Sin));
        }

        public (double X, double Y) FromScene(double x, double y)
        {
            var (viewX, viewY) = ((x * _lean.Cos) - (y * _lean.Sin), (x * _lean.Sin) + (y * _lean.Cos));
            return (_centerX + (viewX * Scale * _flip), _centerY + (viewY * Scale));
        }

        /// <summary>False where the rotated camera picture ends and the border begins.</summary>
        public bool ShowsCamera(double x, double y)
        {
            var (viewX, viewY) = ((x - _centerX) * _flip / _framing, (y - _centerY) / _framing);
            var rawX = (viewX * _rotation.Cos) + (viewY * _rotation.Sin);
            var rawY = (viewY * _rotation.Cos) - (viewX * _rotation.Sin);
            return Math.Abs(rawX) <= (CameraWidth / 2) + 1 && Math.Abs(rawY) <= (CameraHeight / 2) + 1;
        }
    }
}
