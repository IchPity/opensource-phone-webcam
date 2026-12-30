using System.Windows;
using System.Windows.Controls;

namespace PhoneWebcam.App.Controls;

/// <summary>Puts its children into two equal columns, or below each other if the columns would become too narrow.</summary>
public sealed class ColumnsPanel : Panel
{
    public static readonly DependencyProperty MinColumnWidthProperty = DependencyProperty.Register(
        nameof(MinColumnWidth), typeof(double), typeof(ColumnsPanel),
        new FrameworkPropertyMetadata(280.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(ColumnsPanel),
        new FrameworkPropertyMetadata(24.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private double[] _rows = [];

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
            _rows = [];
            return default;
        }

        var (columns, width) = Divide(availableSize.Width, children.Length);
        foreach (var child in children)
        {
            child.Measure(new Size(width, double.PositiveInfinity));
        }

        _rows = [.. children.Chunk(columns).Select(row => row.Max(child => child.DesiredSize.Height))];
        return new Size(columns * width + (columns - 1) * Gap, _rows.Sum());
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var children = VisibleChildren;
        var (columns, width) = Divide(finalSize.Width, children.Length);
        var y = 0.0;
        for (var i = 0; i < children.Length; i++)
        {
            var (row, column) = Math.DivRem(i, columns);
            children[i].Arrange(new Rect(column * (width + Gap), y, width, _rows[row]));
            if (column == columns - 1)
            {
                y += _rows[row];
            }
        }

        return finalSize;
    }

    private (int Columns, double Width) Divide(double width, int children) =>
        children > 1 && width >= 2 * MinColumnWidth + Gap ? (2, (width - Gap) / 2) : (1, width);
}
