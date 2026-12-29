using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PhoneWebcam.App.Look;

namespace PhoneWebcam.App.Controls;

/// <summary>
/// A phone with its charging port, seen from the side with the camera in use, and the person it films.
/// The phone turns, the person stays upright. The Android app draws the same figure.
/// </summary>
public sealed class PhoneFigure : FrameworkElement
{
    // Everything is drawn in a box of 100 x 100 around this center.
    private static readonly Point Center = new(50, 50);
    private static readonly Rect Body = new(26, 4, 48, 92);
    private static readonly Rect Port = new(41, 92, 18, 8);
    private static readonly Rect Lenses = new(32, 11, 12, 19);
    private static readonly Geometry Shoulders = Geometry.Parse("M34,63 A16,16 0 0 1 66,63 A3,3 0 0 1 63,66 H37 A3,3 0 0 1 34,63 Z");

    /// <summary>Clockwise rotation of the phone as it is drawn.</summary>
    public static readonly DependencyProperty AngleProperty = Register(nameof(Angle), 0.0);

    /// <summary>Clockwise rotation of the person: how far the picture is from upright.</summary>
    public static readonly DependencyProperty LeanProperty = Register(nameof(Lean), 0.0);

    /// <summary>Like <see cref="AngleProperty"/>, but turns smoothly to a new value.</summary>
    public static readonly DependencyProperty LiveAngleProperty = RegisterLive(nameof(LiveAngle), AngleProperty);

    /// <summary>Like <see cref="LeanProperty"/>, but turns smoothly to a new value.</summary>
    public static readonly DependencyProperty LiveLeanProperty = RegisterLive(nameof(LiveLean), LeanProperty);

    /// <summary>Shows the back with its lenses instead of the screen.</summary>
    public static readonly DependencyProperty IsBackProperty = Register(nameof(IsBack), true);

    /// <summary>Shows the phone lying on a table.</summary>
    public static readonly DependencyProperty IsFlatProperty = Register(nameof(IsFlat), false);

    public static readonly DependencyProperty StrokeProperty = Register<Brush>(nameof(Stroke), Brushes.Black);
    public static readonly DependencyProperty FillProperty = Register<Brush>(nameof(Fill), Brushes.White);
    public static readonly DependencyProperty AccentProperty = Register<Brush>(nameof(Accent), Brushes.Teal);

    static PhoneFigure() => Shoulders.Freeze();

    public double Angle
    {
        get => (double)GetValue(AngleProperty);
        set => SetValue(AngleProperty, value);
    }

    public double Lean
    {
        get => (double)GetValue(LeanProperty);
        set => SetValue(LeanProperty, value);
    }

    public double LiveAngle
    {
        get => (double)GetValue(LiveAngleProperty);
        set => SetValue(LiveAngleProperty, value);
    }

    public double LiveLean
    {
        get => (double)GetValue(LiveLeanProperty);
        set => SetValue(LiveLeanProperty, value);
    }

    public bool IsBack
    {
        get => (bool)GetValue(IsBackProperty);
        set => SetValue(IsBackProperty, value);
    }

    public bool IsFlat
    {
        get => (bool)GetValue(IsFlatProperty);
        set => SetValue(IsFlatProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public Brush Fill
    {
        get => (Brush)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Brush Accent
    {
        get => (Brush)GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var scale = Math.Min(ActualWidth, ActualHeight) / 100;
        drawingContext.PushTransform(new TranslateTransform((ActualWidth - 100 * scale) / 2, (ActualHeight - 100 * scale) / 2));
        drawingContext.PushTransform(new ScaleTransform(scale, scale));
        if (IsFlat)
        {
            drawingContext.PushTransform(new ScaleTransform(1, 0.4, Center.X, Center.Y));
        }

        drawingContext.PushTransform(new RotateTransform(Angle, Center.X, Center.Y));
        DrawPhone(drawingContext);
        drawingContext.Pop();

        if (IsFlat)
        {
            drawingContext.Pop();
        }
        else
        {
            drawingContext.PushTransform(new RotateTransform(Lean, Center.X, Center.Y));
            drawingContext.DrawEllipse(Accent, null, new Point(50, 42), 8.5, 8.5);
            drawingContext.DrawGeometry(Accent, null, Shoulders);
            drawingContext.Pop();
        }

        drawingContext.Pop();
        drawingContext.Pop();
    }

    private void DrawPhone(DrawingContext drawingContext)
    {
        var outline = new Pen(Stroke, 4);
        drawingContext.DrawRoundedRectangle(Fill, outline, Body, 9, 9);
        drawingContext.DrawRoundedRectangle(Accent, null, Port, 4, 4);
        if (IsBack)
        {
            drawingContext.DrawRoundedRectangle(null, new Pen(Stroke, 2.5), Lenses, 5, 5);
            drawingContext.DrawEllipse(Stroke, null, new Point(38, 17), 2.2, 2.2);
            drawingContext.DrawEllipse(Stroke, null, new Point(38, 24), 2.2, 2.2);
        }
        else
        {
            drawingContext.DrawEllipse(Stroke, null, new Point(50, 13), 2.5, 2.5);
        }
    }

    private static DependencyProperty Register<T>(string name, T initial) => DependencyProperty.Register(
        name, typeof(T), typeof(PhoneFigure),
        new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <param name="shown">The property that follows. The phone reports up to ten angles per second.</param>
    private static DependencyProperty RegisterLive(string name, DependencyProperty shown) => DependencyProperty.Register(
        name, typeof(double), typeof(PhoneFigure),
        new PropertyMetadata(0.0, (figure, change) =>
        {
            var target = (double)change.NewValue;
            var duration = Theme.HasMotion ? TimeSpan.FromMilliseconds(160) : TimeSpan.Zero;
            ((PhoneFigure)figure).BeginAnimation(shown, new DoubleAnimation(target, duration));
        }));
}
