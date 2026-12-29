using System.Windows;
using System.Windows.Media;

namespace PhoneWebcam.App.Controls;

/// <summary>A small check mark in the top right corner of something that is selected.</summary>
public sealed class CheckBadge : FrameworkElement
{
    private const double Diameter = 18;
    private static readonly Geometry Check = Geometry.Parse("M5,9.4 L7.8,12.2 L13,6.2");

    public static readonly DependencyProperty FillProperty = Register(nameof(Fill));
    public static readonly DependencyProperty StrokeProperty = Register(nameof(Stroke));

    static CheckBadge() => Check.Freeze();

    public CheckBadge()
    {
        Width = Height = Diameter;
        Margin = new Thickness(0, -5, -5, 0);
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        SetResourceReference(FillProperty, "Primary");
        SetResourceReference(StrokeProperty, "OnPrimary");
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Brush? Stroke
    {
        get => (Brush?)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        const double radius = Diameter / 2;
        drawingContext.DrawEllipse(Fill, null, new Point(radius, radius), radius, radius);
        var pen = new Pen(Stroke, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        drawingContext.DrawGeometry(null, pen, Check);
    }

    private static DependencyProperty Register(string name) => DependencyProperty.Register(
        name, typeof(Brush), typeof(CheckBadge),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
}
