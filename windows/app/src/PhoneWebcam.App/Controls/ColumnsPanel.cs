using System.Windows;
using System.Windows.Controls;

namespace PhoneWebcam.App.Controls;

/// <summary>Puts its children side by side in equal columns, or below each other if they would become too narrow.</summary>
public sealed class ColumnsPanel : Panel
{
    public static readonly DependencyProperty MinColumnWidthProperty = DependencyProperty.Register(
        nameof(MinColumnWidth), typeof(double), typeof(ColumnsPanel),
        new FrameworkPropertyMetadata(280.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(ColumnsPanel),
        new FrameworkPropertyMetadata(24.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private int _columns = 1;

    public double MinColumnWidth
    {
        get => (double)GetValue(MinColumnWidthProperty);
        set => SetValue(MinColumnWidthProperty, value);
    }

    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    private UIElement[] VisibleChildren => [.. InternalChildren.Cast<UIElement>().Where(child => child.Visibility != Visibility.Collapsed)];

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = VisibleChildren;
        if (children.Length == 0)
        {
            return default;
        }

        var allInOneRow = children.Length * MinColumnWidth + (children.Length - 1) * Gap <= availableSize.Width;
        _columns = allInOneRow ? children.Length : 1;
        var column = new Size(ColumnWidth(availableSize.Width), double.PositiveInfinity);
        foreach (var child in children)
        {
            child.Measure(column);
        }

        var height = _columns > 1
            ? children.Max(child => child.DesiredSize.Height)
            : children.Sum(child => child.DesiredSize.Height);
        return new Size(double.IsInfinity(availableSize.Width) ? children.Sum(child => child.DesiredSize.Width) : availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = ColumnWidth(finalSize.Width);
        double x = 0, y = 0;
        foreach (var child in VisibleChildren)
        {
            child.Arrange(new Rect(x, y, width, _columns > 1 ? finalSize.Height : child.DesiredSize.Height));
            if (_columns > 1)
            {
                x += width + Gap;
            }
            else
            {
                y += child.DesiredSize.Height;
            }
        }

        return finalSize;
    }

    private double ColumnWidth(double width) => Math.Max(0, (width - (_columns - 1) * Gap) / _columns);
}
