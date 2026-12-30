using System.Windows;
using System.Windows.Controls;

namespace PhoneWebcam.App.Controls;

/// <summary>
/// Puts stations and the lines between them in a row: station, line, station, line, station. The lines take the room
/// that is left. If there is too little, only the longest stations get narrower.
/// </summary>
public sealed class PathPanel : Panel
{
    public double MinLineWidth { get; set; } = 28;

    public double MaxLineWidth { get; set; } = 120;

    protected override Size MeasureOverride(Size availableSize)
    {
        var stations = Stations.ToList();
        foreach (var station in stations)
        {
            station.Measure(new Size(double.PositiveInfinity, availableSize.Height));
        }

        var limit = WidestStation([.. stations.Select(station => station.DesiredSize.Width)], availableSize.Width - Lines.Count() * MinLineWidth);
        foreach (var station in stations.Where(station => station.DesiredSize.Width > limit))
        {
            station.Measure(new Size(limit, availableSize.Height));
        }

        var stationWidth = stations.Sum(station => station.DesiredSize.Width);
        var lineWidth = LineWidth(availableSize.Width - stationWidth);
        foreach (var line in Lines)
        {
            line.Measure(new Size(lineWidth, availableSize.Height));
        }

        return new Size(
            Math.Min(availableSize.Width, stationWidth + Lines.Count() * lineWidth),
            stations.Max(station => station.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var lineWidth = LineWidth(finalSize.Width - Stations.Sum(station => station.DesiredSize.Width));
        var left = 0.0;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var child = InternalChildren[i];
            var width = i % 2 == 0 ? child.DesiredSize.Width : lineWidth;
            child.Arrange(new Rect(left, 0, width, finalSize.Height));
            left += width;
        }

        return finalSize;
    }

    /// <summary>The width that no station may exceed, so that all of them fit.</summary>
    internal static double WidestStation(IReadOnlyList<double> widths, double available)
    {
        var rest = available;
        var count = widths.Count;
        foreach (var width in widths.Order())
        {
            if (width * count >= rest)
            {
                return Math.Max(0, rest / count);
            }

            rest -= width;
            count--;
        }

        return double.PositiveInfinity;
    }

    private IEnumerable<UIElement> Stations => InternalChildren.Cast<UIElement>().Where((_, index) => index % 2 == 0);

    private IEnumerable<UIElement> Lines => InternalChildren.Cast<UIElement>().Where((_, index) => index % 2 == 1);

    private double LineWidth(double rest) => Math.Clamp(rest / Math.Max(1, Lines.Count()), MinLineWidth, MaxLineWidth);
}
