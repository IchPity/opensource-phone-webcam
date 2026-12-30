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

        // Every mark gets the same number of whole pixels, so that they all look alike.
        var pixels = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var width = Math.Max(1, Math.Round(pixels)) / pixels;
        foreach (var mark in Marks.Where(mark => mark >= Minimum && mark <= Maximum))
        {
            var center = (mark - Minimum) / (Maximum - Minimum) * ActualWidth;
            var left = Math.Clamp(Math.Round((center - width / 2) * pixels) / pixels, 0, Math.Max(0, ActualWidth - width));
            drawingContext.DrawRectangle(Stroke, null, new Rect(left, 0, width, ActualHeight));
        }
    }

    private static DependencyProperty Register<T>(string name) => DependencyProperty.Register(
        name, typeof(T), typeof(SliderMarks),
        new FrameworkPropertyMetadata(default(T), FrameworkPropertyMetadataOptions.AffectsRender));
}
