using System.Windows;
using System.Windows.Controls;

namespace PhoneWebcam.App.Controls;

/// <summary>
/// Gives its first child, the picture, the largest 16:9 area that leaves enough room for its second child below.
/// </summary>
public sealed class StageLayout : Panel
{
    private const double AspectRatio = 16.0 / 9;
    private const double MinPictureWidth = 320;

    private Size _picture;

    protected override Size MeasureOverride(Size availableSize)
    {
        // The controls below may need more height in a narrow window, so measure them with the final width.
        var width = availableSize.Width;
        for (var pass = 0; pass < 2; pass++)
        {
            Controls.Measure(new Size(width, double.PositiveInfinity));
            var height = Math.Max(0, availableSize.Height - Controls.DesiredSize.Height);
            width = Math.Clamp(height * AspectRatio, Math.Min(MinPictureWidth, availableSize.Width), availableSize.Width);
        }

        Controls.Measure(new Size(width, double.PositiveInfinity));
        _picture = new Size(width, width / AspectRatio);
        Picture.Measure(_picture);
        return new Size(width, _picture.Height + Controls.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var left = Math.Max(0, (finalSize.Width - _picture.Width) / 2);
        Picture.Arrange(new Rect(new Point(left, 0), _picture));
        Controls.Arrange(new Rect(left, _picture.Height, _picture.Width, Controls.DesiredSize.Height));
        return finalSize;
    }

    private UIElement Picture => InternalChildren[0];

    private UIElement Controls => InternalChildren[1];
}
