using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace PhoneWebcam.App.Controls;

/// <summary>Draws a line icon from Look/Icons.xaml in the color of the surrounding text.</summary>
public sealed class Icon : FrameworkElement
{
    private const double Grid = 20;
    private const double Stroke = 1.5;

    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(Geometry), typeof(Icon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(Icon),
        new FrameworkPropertyMetadata(
            Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

    static Icon()
    {
        WidthProperty.OverrideMetadata(typeof(Icon), new FrameworkPropertyMetadata(Grid));
        HeightProperty.OverrideMetadata(typeof(Icon), new FrameworkPropertyMetadata(Grid));
    }

    public Geometry? Data
    {
        get => (Geometry?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var pen = new Pen(Foreground, Stroke)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        drawingContext.PushTransform(new ScaleTransform(ActualWidth / Grid, ActualHeight / Grid));
        drawingContext.DrawGeometry(null, pen, Data);
        drawingContext.Pop();
    }
}
