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
    private static readonly Size Default = new(1120, 720);
    private static readonly Size Smallest = new(800, 560);
    private static readonly Size Large = new(1536, 820);

    private static readonly string Folder =
        Environment.GetEnvironmentVariable("PHONE_WEBCAM_SCREENSHOTS") ?? Path.Combine(AppContext.BaseDirectory, "Screenshots");

    private static readonly string[] Filter =
        (Environment.GetEnvironmentVariable("PHONE_WEBCAM_SCREENSHOTS_ONLY") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);

    private readonly FakeWebcamClient _client = new(DemoStates.LiveInProgram);

    [Fact(Explicit = true)]
    public Task Take() => Wpf.Run(async () =>
    {
        Directory.CreateDirectory(Folder);
        var model = new MainViewModel(
            _client, new SettingsStore(null), new TestDesktop(), UiThread.For(Dispatcher.CurrentDispatcher), Texts.Current);
        var window = new MainWindow(model, _client);
        window.Show();
        await model.StartAsync();

        foreach (var scene in Scenes())
        {
            if (Filter.Length > 0 && !Filter.Any(scene.Name.Contains))
            {
                continue;
            }

            Theme.Apply(scene.Colors);
            Texts.Current.Choose(scene.Language);
            (window.Width, window.Height) = (scene.Size.Width, scene.Size.Height);
            model.Page = scene.Page;
            _client.TurnPhone(scene.Angle);
            _client.Show(scene.State);
            scene.Prepare?.Invoke(window);
            await Task.Delay(250, TestContext.Current.CancellationToken);
            await Wpf.Settle();
            Save(window, Path.Combine(Folder, scene.Name + ".png"));
            scene.CleanUp?.Invoke(window);
        }

        window.Close();
        await _client.DisposeAsync();
    });

    private static IEnumerable<Scene> Scenes()
    {
        foreach (var (colors, language) in new[] { (ColorScheme.Dark, "de"), (ColorScheme.Light, "en") })
        {
            var look = $"{colors}-{language}".ToLowerInvariant();
            Scene In(string name, ClientState state) => new($"{look}-{name}", state) { Colors = colors, Language = language };

            yield return In("live", DemoStates.LiveInProgram);
            yield return In("live-small", DemoStates.LiveInProgram) with { Size = Smallest };
            yield return In("live-large", DemoStates.LiveInProgram) with { Size = Large };
            yield return In("live-wifi", DemoStates.LiveOverWiFi);
            yield return In("reconnecting", DemoStates.Reconnecting);
            yield return In("first-start", DemoStates.FirstStart);
            yield return In("away", DemoStates.Waiting);
            yield return In("phones", DemoStates.LiveInProgram) with { Page = Page.Phones };
            yield return In("settings", DemoStates.LiveInProgram) with { Page = Page.Settings };
            yield return In("pairing-usb", DemoStates.PairingByCable);
            yield return In("pairing-wifi", DemoStates.PairingOverWiFi);
            yield return In("no-sensor", DemoStates.NoOrientationSensor);
            yield return In("simple-camera", DemoStates.SimpleCamera);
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

    private static IEnumerable<Popup> OpenPopups(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is Popup { IsOpen: true } popup)
            {
                yield return popup;
            }

            foreach (var other in OpenPopups(child))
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

        public double? Angle { get; init; } = 270;

        public Action<Window>? Prepare { get; init; }

        public Action<Window>? CleanUp { get; init; }
    }
}
