using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Controls;

/// <summary>Shows the pictures of a client. While it is not active, it ignores them and costs nothing.</summary>
public sealed unsafe class Preview : FrameworkElement
{
    private const double CornerRadius = 12;

    private readonly Action _show;
    private volatile bool _isActive;
    private int _isDrawing;
    private byte* _pixels;
    private int _capacity;
    private int _width;
    private int _height;
    private WriteableBitmap? _bitmap;

    public Preview()
    {
        _show = Show;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
    }

    /// <summary>Raised on the user interface thread after a new picture has been handed to the screen.</summary>
    public event Action? PictureShown;

    public bool IsActive
    {
        get => _isActive;
        set => _isActive = value;
    }

    /// <summary>Handles <see cref="IWebcamClient.PictureReady"/> on the thread of the client.</summary>
    public void OnPictureReady(in Picture picture)
    {
        // If the last picture is not on the screen yet, this one is skipped.
        if (!_isActive || Interlocked.CompareExchange(ref _isDrawing, 1, 0) != 0)
        {
            return;
        }

        var size = picture.Width * picture.Height * 4;
        if (_capacity < size)
        {
            NativeMemory.Free(_pixels);
            _pixels = (byte*)NativeMemory.Alloc((nuint)size);
            _capacity = size;
        }

        (_width, _height) = (picture.Width, picture.Height);
        Convert(picture, _pixels);
        Dispatcher.BeginInvoke(DispatcherPriority.Render, _show);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_bitmap is not null)
        {
            drawingContext.DrawRoundedRectangle(new ImageBrush(_bitmap), null, new Rect(RenderSize), CornerRadius, CornerRadius);
        }
    }

    private void Show()
    {
        if (_bitmap is null || _bitmap.PixelWidth != _width || _bitmap.PixelHeight != _height)
        {
            _bitmap = new WriteableBitmap(_width, _height, 96, 96, PixelFormats.Bgr32, null);
            InvalidateVisual();
        }

        _bitmap.WritePixels(new Int32Rect(0, 0, _width, _height), (nint)_pixels, _capacity, _width * 4);
        Volatile.Write(ref _isDrawing, 0);
        PictureShown?.Invoke();
    }

    private static void Convert(in Picture picture, byte* target)
    {
        var chroma = picture.Data[(picture.Stride * picture.Height)..];
        for (var y = 0; y < picture.Height; y++)
        {
            for (var x = 0; x < picture.Width; x++)
            {
                var luma = 298 * (picture.Data[y * picture.Stride + x] - 16) + 128;
                var u = chroma[y / 2 * picture.Stride + (x & ~1)] - 128;
                var v = chroma[y / 2 * picture.Stride + (x | 1)] - 128;
                target[0] = (byte)Math.Clamp((luma + 541 * u) >> 8, 0, 255);
                target[1] = (byte)Math.Clamp((luma - 55 * u - 136 * v) >> 8, 0, 255);
                target[2] = (byte)Math.Clamp((luma + 459 * v) >> 8, 0, 255);
                target += 4;
            }
        }
    }
}
