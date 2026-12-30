using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace PhoneWebcam.App.Controls;

/// <summary>Shows how loud the microphone is. Reads the level itself while it is visible, and costs nothing otherwise.</summary>
public sealed class LevelMeter : FrameworkElement
{
    public static readonly DependencyProperty ReadLevelProperty = DependencyProperty.Register(
        nameof(ReadLevel), typeof(Func<double>), typeof(LevelMeter));

    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(LevelMeter), new PropertyMetadata(false, (meter, _) => ((LevelMeter)meter).StartOrStop()));

    public static readonly DependencyProperty FillProperty = RegisterBrush(nameof(Fill));

    public static readonly DependencyProperty TrackProperty = RegisterBrush(nameof(Track));

    /// <summary>How much of a loud moment is left at the next reading. Without this, the bar would only flicker.</summary>
    private const double Decay = 0.8;

    private readonly DispatcherTimer _timer;
    private double _level;

    public LevelMeter()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) => Show(Math.Max(Math.Clamp(ReadLevel?.Invoke() ?? 0, 0, 1), _level * Decay));
        SetResourceReference(FillProperty, "Primary");
        SetResourceReference(TrackProperty, "SurfaceVariant");
        IsVisibleChanged += (_, _) => StartOrStop();
    }

    /// <summary>Returns the level from 0 to 1.</summary>
    public Func<double>? ReadLevel
    {
        get => (Func<double>?)GetValue(ReadLevelProperty);
        set => SetValue(ReadLevelProperty, value);
    }

    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public Brush? Track
    {
        get => (Brush?)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var radius = ActualHeight / 2;
        drawingContext.DrawRoundedRectangle(Track, null, new Rect(RenderSize), radius, radius);
        if (_level > 0.01)
        {
            var width = Math.Max(ActualHeight, ActualWidth * _level);
            drawingContext.DrawRoundedRectangle(Fill, null, new Rect(0, 0, width, ActualHeight), radius, radius);
        }
    }

    private void StartOrStop()
    {
        _timer.IsEnabled = IsActive && IsVisible;
        if (!_timer.IsEnabled)
        {
            Show(0);
        }
    }

    private void Show(double level)
    {
        if (Math.Abs(level - _level) > 0.002 || level == 0)
        {
            _level = level;
            InvalidateVisual();
        }
    }

    private static DependencyProperty RegisterBrush(string name) => DependencyProperty.Register(
        name, typeof(Brush), typeof(LevelMeter), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
}
