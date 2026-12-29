using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PhoneWebcam.App.Controls;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Demo;

/// <summary>
/// Films the demo scene the way the phone does, see "Position of the phone" in protocol/PROTOCOL.md.
/// Belongs to the thread that created it.
/// </summary>
public sealed class DemoCamera
{
    /// <summary>Clockwise rotation that a sideways camera needs when the phone is upright.</summary>
    public const double SensorOrientation = 90;

    private static readonly Size Sensor = new(1440, 1080);

    private readonly Drawing _scene;
    private byte[] _pixels = [];
    private byte[] _nv12 = [];

    public DemoCamera()
    {
        var resources = new ResourceDictionary { Source = new Uri("/PhoneWebcam;component/Demo/DemoScene.xaml", UriKind.Relative) };
        _scene = (Drawing)resources["DemoScene"];
    }

    /// <param name="rotation">Clockwise rotation applied to the camera picture.</param>
    /// <param name="lean">How far the finished picture is from upright.</param>
    /// <returns>The picture in NV12 with rows of <see cref="StreamSettings.Width"/> bytes, BT.709, limited range.</returns>
    public ReadOnlySpan<byte> Film(StreamSettings settings, CameraKind camera, double rotation, double lean)
    {
        var output = new Size(settings.Width, settings.Height);
        var zoom = settings.Zoom * camera switch
        {
            CameraKind.Ultrawide => 0.6,
            CameraKind.Tele => 2,
            _ => 1,
        };

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.PushTransform(new ScaleTransform(settings.Mirror ? -1 : 1, 1, output.Width / 2, 0));
            if (settings.Framing == Framing.Blur)
            {
                context.DrawImage(FilmBlurred(output, zoom, rotation, lean), new Rect(output));
                context.DrawRectangle(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), null, new Rect(output));
            }

            var scale = settings.Framing == Framing.Fill
                ? PictureGeometry.FillScale(Sensor, output, rotation)
                : PictureGeometry.FitScale(Sensor, output, rotation);
            DrawScene(context, output, scale, zoom, rotation, lean);
            DrawLight(context, output, settings);
        }

        var target = new RenderTargetBitmap(settings.Width, settings.Height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return ToNv12(target);
    }

    private void DrawScene(DrawingContext context, Size output, double scale, double zoom, double rotation, double lean)
    {
        var center = new TranslateTransform(output.Width / 2, output.Height / 2);
        var area = new RectangleGeometry(new Rect(-Sensor.Width / 2, -Sensor.Height / 2, Sensor.Width, Sensor.Height))
        {
            Transform = new TransformGroup { Children = [new ScaleTransform(scale, scale), new RotateTransform(rotation), center] },
        };
        context.PushClip(area);
        context.PushTransform(center);
        context.PushTransform(new RotateTransform(lean));
        context.PushTransform(new ScaleTransform(scale * zoom, scale * zoom));
        context.DrawDrawing(_scene);
        context.Pop();
        context.Pop();
        context.Pop();
        context.Pop();
    }

    /// <summary>A tiny picture looks blurred when it is drawn large.</summary>
    private RenderTargetBitmap FilmBlurred(Size output, double zoom, double rotation, double lean)
    {
        var small = new Size(output.Width / 40, output.Height / 40);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            DrawScene(context, small, PictureGeometry.FillScale(Sensor, small, rotation), zoom, rotation, lean);
        }

        var target = new RenderTargetBitmap((int)small.Width, (int)small.Height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return target;
    }

    private static void DrawLight(DrawingContext context, Size output, StreamSettings settings)
    {
        var brightness = Math.Clamp(settings.Exposure / 4 + (settings.Torch ? 0.12 : 0), -0.6, 0.6);
        var color = brightness > 0 ? Colors.White : Colors.Black;
        color.A = (byte)(Math.Abs(brightness) * 255);
        context.DrawRectangle(new SolidColorBrush(color), null, new Rect(output));
    }

    private ReadOnlySpan<byte> ToNv12(BitmapSource picture)
    {
        int width = picture.PixelWidth, height = picture.PixelHeight, stride = width * 4;
        if (_pixels.Length != stride * height)
        {
            _pixels = new byte[stride * height];
            _nv12 = new byte[width * height * 3 / 2];
        }

        picture.CopyPixels(_pixels, stride, 0);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = _pixels.AsSpan(y * stride + x * 4, 3);
                int b = pixel[0], g = pixel[1], r = pixel[2];
                _nv12[y * width + x] = (byte)(16 + ((47 * r + 157 * g + 16 * b + 128) >> 8));
                if (((x | y) & 1) == 0)
                {
                    var uv = width * height + y / 2 * width + x;
                    _nv12[uv] = (byte)(128 + ((-26 * r - 86 * g + 112 * b + 128) >> 8));
                    _nv12[uv + 1] = (byte)(128 + ((112 * r - 102 * g - 10 * b + 128) >> 8));
                }
            }
        }

        return _nv12;
    }
}
