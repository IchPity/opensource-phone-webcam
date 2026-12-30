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

    /// <summary>The controls are allowed to be wider than the picture. Squeezed below it, they would need more height, and the picture would shrink.</summary>
    private const double MinControlsWidth = 760;

    private Size _picture;
    private double _controlsWidth;

    protected override Size MeasureOverride(Size availableSize)
    {
        // The controls below may need more height in a narrow window, so measure them with the final width.
        var width = availableSize.Width;
        for (var pass = 0; pass < 2; pass++)
        {
            _controlsWidth = Math.Max(width, Math.Min(MinControlsWidth, availableSize.Width));
            Controls.Measure(new Size(_controlsWidth, double.PositiveInfinity));
            var height = Math.Max(0, availableSize.Height - Controls.DesiredSize.Height);
            width = Math.Clamp(height * AspectRatio, Math.Min(MinPictureWidth, availableSize.Width), availableSize.Width);
        }

        _picture = new Size(width, width / AspectRatio);
        Picture.Measure(_picture);
        return new Size(_controlsWidth, _picture.Height + Controls.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Picture.Arrange(new Rect(new Point(Center(_picture.Width), 0), _picture));
        Controls.Arrange(new Rect(Center(_controlsWidth), _picture.Height, _controlsWidth, Controls.DesiredSize.Height));
        return finalSize;

        double Center(double width) => Math.Max(0, (finalSize.Width - width) / 2);
    }

    private UIElement Picture => InternalChildren[0];

    private UIElement Controls => InternalChildren[1];
}
