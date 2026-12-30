using System.Windows;
using System.Windows.Controls;

namespace PhoneWebcam.App.Views;

/// <summary>The picture, its controls and the position of the phone. Without a phone: what to do next.</summary>
public partial class CameraPage : UserControl
{
    /// <summary>Below this width, the status needs the room above the side panel.</summary>
    private const double NarrowWidth = 1000;

    public CameraPage() => InitializeComponent();

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        var isNarrow = ActualWidth < NarrowWidth;
        Grid.SetColumnSpan(Header, isNarrow ? 2 : 1);
        Grid.SetRow(Side, isNarrow ? 1 : 0);
        Grid.SetRowSpan(Side, isNarrow ? 2 : 3);
        Side.CornerRadius = isNarrow ? new CornerRadius(12, 0, 0, 0) : default;
    }
}
