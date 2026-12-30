using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Controls;

/// <summary>Shows the pictures of a client. While it is not active, it ignores them and costs nothing.</summary>
public sealed class Preview : FrameworkElement
{
    private const double CornerRadius = 12;

    private readonly Action _show;
    private volatile bool _isActive;
    private int _isDrawing;
    private int[] _pixels = [];
    private int _width;
    private int _height;
    private volatile int _shownWidth;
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

        // Nobody can see the difference, but the screen gets only a quarter of the data.
        var half = picture.Width / 2 >= _shownWidth;
        (_width, _height) = half ? (picture.Width / 2, picture.Height / 2) : (picture.Width, picture.Height);
        if (_pixels.Length < _width * _height)
        {
            _pixels = GC.AllocateUninitializedArray<int>(_width * _height);
        }

        PictureConverter.Convert(picture, _pixels, half);
        Dispatcher.BeginInvoke(DispatcherPriority.Render, _show);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        _shownWidth = (int)(sizeInfo.NewSize.Width * VisualTreeHelper.GetDpi(this).DpiScaleX);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new NamedPeer(this, AutomationControlType.Image);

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

        _bitmap.WritePixels(new Int32Rect(0, 0, _width, _height), _pixels, _width * 4, 0);
        Volatile.Write(ref _isDrawing, 0);
        PictureShown?.Invoke();
    }
}
