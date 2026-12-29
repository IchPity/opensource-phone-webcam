using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PhoneWebcam.App.Look;

namespace PhoneWebcam.App.Controls;

/// <summary>A turning arc: the program is working on it. Stands still if animations are switched off in Windows.</summary>
public sealed class Busy : FrameworkElement
{
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Busy),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly RotateTransform _rotation = new();

    public Busy()
    {
        SetResourceReference(StrokeProperty, "Primary");
        RenderTransform = _rotation;
        RenderTransformOrigin = new Point(0.5, 0.5);
        IsVisibleChanged += (_, _) => _rotation.BeginAnimation(
            RotateTransform.AngleProperty,
            IsVisible && Theme.HasMotion
                ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever }
                : null);
    }

    public Brush? Stroke
    {
        get => (Brush?)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        const double thickness = 3;
        var radius = (Math.Min(ActualWidth, ActualHeight) - thickness) / 2;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var arc = new StreamGeometry();
        using (var context = arc.Open())
        {
            context.BeginFigure(new Point(center.X, center.Y - radius), isFilled: false, isClosed: false);
            context.ArcTo(new Point(center.X - radius, center.Y), new Size(radius, radius), 0, isLargeArc: true,
                SweepDirection.Clockwise, isStroked: true, isSmoothJoin: true);
        }

        drawingContext.DrawGeometry(null, new Pen(Stroke, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, arc);
    }
}
