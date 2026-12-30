using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PhoneWebcam.App.Demo;
using PhoneWebcam.App.Look;
using PhoneWebcam.App.Text;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.App.Views;
using PhoneWebcam.Core;
using Page = PhoneWebcam.App.ViewModels.Page;

namespace PhoneWebcam.App.Tests;

/// <summary>Not a test: takes pictures of the important states. Take-Screenshots.ps1 runs it.</summary>
public sealed class Screenshots
{
    private static readonly Size Default = new(1120, 692);
    private static readonly Size Smallest = new(800, 560);
    private static readonly Size Large = new(1536, 820);

    private static readonly string Folder =
        Environment.GetEnvironmentVariable("PHONE_WEBCAM_SCREENSHOTS") ?? Path.Combine(AppContext.BaseDirectory, "Screenshots");

    private static readonly string[] Filter =
        (Environment.GetEnvironmentVariable("PHONE_WEBCAM_SCREENSHOTS_ONLY") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);

    private readonly FakeWebcamClient _client = new(DemoStates.LiveInProgram);
    private int _pictures;

    [Fact(Explicit = true)]
    public Task Take() => Wpf.Run(async () =>
    {
        Directory.CreateDirectory(Folder);
        var model = new MainViewModel(
            _client, new SettingsStore(null), new TestDesktop(), UiThread.For(Dispatcher.CurrentDispatcher), Texts.Current);
        var window = new MainWindow(model, _client);
        window.CameraPage.Preview.PictureShown += () => _pictures++;
        window.Show();
        await model.StartAsync();

        foreach (var scene in Scenes().Where(scene => Filter.Length == 0 || Filter.Any(scene.Name.Contains)))
        {
            Theme.Apply(scene.Colors);
            Texts.Current.Choose(scene.Language);
            (window.Width, window.Height) = (scene.Size.Width, scene.Size.Height);
            model.Page = scene.Page;
            _client.Show(scene.State);
            _client.TurnPhone(90);
            _client.TurnPhone(scene.Angle);
            scene.Prepare?.Invoke(window);
            await PictureOf(scene);
            Save(window, Path.Combine(Folder, scene.Name + ".png"));
            scene.CleanUp?.Invoke(window);
        }

        window.Close();
        await _client.DisposeAsync();
    });

    private static IEnumerable<Scene> Scenes()
    {
        yield return new Scene("light-de-live", DemoStates.LiveInProgram) { Colors = ColorScheme.Light };
        foreach (var (colors, language) in new[] { (ColorScheme.Dark, "de"), (ColorScheme.Light, "en") })
        {
            var look = $"{colors}-{language}".ToLowerInvariant();
            Scene In(string name, ClientState state) => new($"{look}-{name}", state) { Colors = colors, Language = language };

            yield return In("live", DemoStates.LiveInProgram);
            yield return In("live-small", DemoStates.LiveInProgram) with { Size = Smallest };
            yield return In("live-large", DemoStates.LiveInProgram) with { Size = Large };
            yield return In("live-wifi", DemoStates.LiveOverWiFi);

            var live = DemoStates.LiveInProgram;
            yield return In("position-leaning", live) with { Angle = 68 };
            yield return In("position-level", live with { Settings = live.Settings! with { Orientation = Core.Orientation.Level } }) with { Angle = 68 };
            yield return In("position-fixed", live with { Settings = live.Settings! with { Orientation = Core.Orientation.Up } });
            yield return In("position-flat", live) with { Angle = null };
            yield return In("position-upright-blur", live with { Settings = live.Settings! with { Framing = Framing.Blur, Tilt = 6.5 } }) with { Angle = 0 };
            yield return In("position-front", live with { Settings = live.Settings! with { Camera = "1", Framing = Framing.Fit } }) with { Angle = 270 };
            yield return In("no-sensor", DemoStates.NoOrientationSensor);
            yield return In("simple-camera", DemoStates.SimpleCamera);

            yield return In("microphone-setup", DemoStates.Live);
            yield return In("microphone-phone-off", DemoStates.With(MicrophoneState.Off));
            yield return In("microphone-unused", DemoStates.With(MicrophoneState.On));
            yield return In("microphone-silenced", DemoStates.With(MicrophoneState.Silenced));
            yield return In("microphone-more", DemoStates.LiveInProgram) with
            {
                Prepare = window => More(window).IsChecked = true,
                CleanUp = window => More(window).IsChecked = false,
            };
            yield return In("microphone-page-offer", DemoStates.Live) with { Page = Page.Microphone };
            yield return In("microphone-page-restart", DemoStates.With(VirtualMicrophoneState.RestartNeeded)) with { Page = Page.Microphone };
            yield return In("microphone-page-broken", DemoStates.With(VirtualMicrophoneState.Failed)) with { Page = Page.Microphone };
            yield return In("microphone-page-done", DemoStates.LiveInProgram) with { Page = Page.Microphone };

            yield return In("reconnecting", DemoStates.Reconnecting);
            yield return In("camera-in-use", DemoStates.With(StreamProblem.CameraInUse));
            yield return In("not-installed", DemoStates.With(VirtualCameraState.NotInstalled));
            yield return In("unreachable", DemoStates.With(ConnectionProblem.Unreachable));
            yield return In("first-start", DemoStates.FirstStart);
            yield return In("away", DemoStates.Waiting);
            yield return In("pairing-usb", DemoStates.PairingByCable);
            yield return In("pairing-wifi", DemoStates.PairingOverWiFi);

            yield return In("phones", DemoStates.LiveInProgram) with { Page = Page.Phones };
            yield return In("settings", DemoStates.LiveInProgram) with { Page = Page.Settings };
            foreach (var step in Enum.GetValues<GuideStep>())
            {
                yield return In($"guide-{step}".ToLowerInvariant(), DemoStates.FirstStart) with
                {
                    Page = Page.Guide,
                    Prepare = window => ((MainViewModel)window.DataContext).Guide.Step = step,
                };
            }
        }
    }

    private static ToggleButton More(MainWindow window) => Find<MicrophoneControls>(window).More;

    private static T Find<T>(DependencyObject parent)
        where T : DependencyObject => Below(parent).OfType<T>().First();

    /// <summary>Waits until the preview shows the scene. The first picture may still be from the scene before.</summary>
    private async Task PictureOf(Scene scene)
    {
        var expected = _pictures + 2;
        var isFilming = scene is { Page: Page.Camera, State: { Connection.Phase: ConnectionPhase.Streaming, PhoneStatus.Problem: null } };
        for (var tries = 0; tries < 100 && isFilming && _pictures < expected; tries++)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        await Task.Delay(200, TestContext.Current.CancellationToken);
        await Wpf.Settle();
    }

    private static void Save(Window window, string path)
    {
        const double scale = 1.25;
        var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
        var picture = new DrawingVisual();
        using (var context = picture.RenderOpen())
        {
            context.DrawImage(Render(root, scale), new Rect(root.RenderSize));
            foreach (var popup in OpenPopups(window))
            {
                var content = (FrameworkElement)PresentationSource.FromVisual(popup.Child)!.RootVisual;
                var corner = root.PointFromScreen(content.PointToScreen(default));
                context.DrawImage(Render(content, scale), new Rect(corner, content.RenderSize));
            }
        }

        var bitmap = new RenderTargetBitmap(
            (int)(root.ActualWidth * scale), (int)(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(picture);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var file = File.Create(path);
        encoder.Save(file);
    }

    private static RenderTargetBitmap Render(FrameworkElement element, double scale)
    {
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(element.ActualWidth * scale), (int)Math.Ceiling(element.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(element);
        return bitmap;
    }

    private static IEnumerable<Popup> OpenPopups(DependencyObject parent) => Below(parent).OfType<Popup>().Where(popup => popup.IsOpen);

    private static IEnumerable<DependencyObject> Below(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var other in Below(child))
            {
                yield return other;
            }
        }
    }

    private sealed record Scene(string Name, ClientState State)
    {
        public ColorScheme Colors { get; init; }

        public string Language { get; init; } = "de";

        public Size Size { get; init; } = Default;

        public Page Page { get; init; } = Page.Camera;

        public double? Angle { get; init; } = 90;

        public Action<MainWindow>? Prepare { get; init; }

        public Action<MainWindow>? CleanUp { get; init; }
    }
}
