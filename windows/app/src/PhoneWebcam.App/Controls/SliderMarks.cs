using System.Windows;
using System.Windows.Media;

namespace PhoneWebcam.App.Controls;

/// <summary>Marks along a slider, like the scale on a lens.</summary>
public sealed class SliderMarks : FrameworkElement
{
    public static readonly DependencyProperty MinimumProperty = Register<double>(nameof(Minimum));
    public static readonly DependencyProperty MaximumProperty = Register<double>(nameof(Maximum));
    public static readonly DependencyProperty MarksProperty = Register<DoubleCollection>(nameof(Marks));
    public static readonly DependencyProperty StrokeProperty = Register<Brush>(nameof(Stroke));

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public DoubleCollection? Marks
    {
        get => (DoubleCollection?)GetValue(MarksProperty);
        set => SetValue(MarksProperty, value);
    }

    public Brush? Stroke
    {
        get => (Brush?)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Marks is null || Maximum <= Minimum)
        {
            return;
        }

        var pen = new Pen(Stroke, 1);
        foreach (var mark in Marks.Where(mark => mark >= Minimum && mark <= Maximum))
        {
            var x = Math.Round((mark - Minimum) / (Maximum - Minimum) * ActualWidth);
            drawingContext.DrawLine(pen, new Point(x, 0), new Point(x, ActualHeight));
        }
    }

    private static DependencyProperty Register<T>(string name) => DependencyProperty.Register(
        name, typeof(T), typeof(SliderMarks),
        new FrameworkPropertyMetadata(default(T), FrameworkPropertyMetadataOptions.AffectsRender));
}
