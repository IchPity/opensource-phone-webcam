using System.Windows;
using System.Windows.Media;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Controls;

/// <summary>A small picture that shows how a <see cref="Core.Framing"/> fits the camera picture into the output.</summary>
public sealed class FramingFigure : FrameworkElement
{
    /// <summary>Phones use their whole sensor, which is 4:3.</summary>
    private static readonly Size Picture = new(4, 3);

    // The filmed person, in the units of the picture and around its center.
    private static readonly Geometry Person = Geometry.Parse(
        "M-0.62,-0.55 a0.62,0.62 0 1 0 1.24,0 a0.62,0.62 0 1 0 -1.24,0 Z M-1.15,4 V1.25 A1.1,1.05 0 0 1 1.15,1.25 V4 Z");

    public static readonly DependencyProperty FramingProperty = Register(nameof(Framing), Framing.Fill);

    /// <summary>Clockwise rotation of the sideways camera picture in the output.</summary>
    public static readonly DependencyProperty RotationProperty = Register(nameof(Rotation), 90.0);

    /// <summary>Clockwise rotation of the person: how far the picture is from upright.</summary>
    public static readonly DependencyProperty LeanProperty = Register(nameof(Lean), 0.0);

    public static readonly DependencyProperty FillProperty = Register<Brush>(nameof(Fill), Brushes.LightCyan);
    public static readonly DependencyProperty AccentProperty = Register<Brush>(nameof(Accent), Brushes.Teal);

    static FramingFigure() => Person.Freeze();

    public Framing Framing
    {
        get => (Framing)GetValue(FramingProperty);
        set => SetValue(FramingProperty, value);
    }

    public double Rotation
    {
        get => (double)GetValue(RotationProperty);
        set => SetValue(RotationProperty, value);
    }

    public double Lean
    {
        get => (double)GetValue(LeanProperty);
        set => SetValue(LeanProperty, value);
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
        var frame = new Rect(RenderSize);
        var fill = PictureGeometry.FillScale(Picture, RenderSize, Rotation);
        var fit = PictureGeometry.FitScale(Picture, RenderSize, Rotation);

        drawingContext.PushClip(new RectangleGeometry(frame, 4, 4));
        switch (Framing)
        {
            case Framing.Fill:
                DrawPicture(drawingContext, fill);
                break;
            case Framing.Fit:
                drawingContext.DrawRectangle(Brushes.Black, null, frame);
                DrawPicture(drawingContext, fit);
                break;
            case Framing.Blur:
                DrawBlurred(drawingContext, frame, fill);
                DrawPicture(drawingContext, fit);
                break;
        }

        drawingContext.Pop();
    }

    private void DrawPicture(DrawingContext drawingContext, double scale)
    {
        var area = new RectangleGeometry(new Rect(-Picture.Width / 2, -Picture.Height / 2, Picture.Width, Picture.Height));
        drawingContext.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2));
        drawingContext.PushTransform(new ScaleTransform(scale, scale));
        area.Transform = new RotateTransform(Rotation);
        drawingContext.PushClip(area);
        drawingContext.DrawGeometry(Fill, null, area);
        drawingContext.PushTransform(new RotateTransform(Lean));
        drawingContext.DrawGeometry(Accent, null, Person);
        drawingContext.Pop();
        drawingContext.Pop();
        drawingContext.Pop();
        drawingContext.Pop();
    }

    /// <summary>Several faint copies on top of each other look blurred.</summary>
    private void DrawBlurred(DrawingContext drawingContext, Rect frame, double scale)
    {
        drawingContext.DrawRectangle(Fill, null, frame);
        for (var step = -3; step <= 3; step++)
        {
            drawingContext.PushOpacity(0.18);
            drawingContext.PushTransform(new TranslateTransform(ActualWidth / 2 + step * 2.5, ActualHeight / 2));
            drawingContext.PushTransform(new ScaleTransform(scale * (1 + step * 0.05), scale * (1 + step * 0.05)));
            drawingContext.PushTransform(new RotateTransform(Lean));
            drawingContext.DrawGeometry(Accent, null, Person);
            drawingContext.Pop();
            drawingContext.Pop();
            drawingContext.Pop();
            drawingContext.Pop();
        }

        drawingContext.PushOpacity(0.35);
        drawingContext.DrawRectangle(Brushes.Black, null, frame);
        drawingContext.Pop();
    }

    private static DependencyProperty Register<T>(string name, T initial) => DependencyProperty.Register(
        name, typeof(T), typeof(FramingFigure),
        new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));
}
