using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PhoneWebcam.App.Demo;
using PhoneWebcam.App.Look;
using PhoneWebcam.App.Platform;
using PhoneWebcam.App.Text;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.App.Views;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests;

/// <summary>
/// Not a test: takes pictures of all important states. Run Take-Screenshots.ps1 for it.
/// </summary>
public sealed class Screenshots
{
    [Fact(Explicit = true)]
    public Task Take() => Wpf.Run(async () =>
    {
        var folder = Environment.GetEnvironmentVariable("PHONE_WEBCAM_SCREENSHOTS") ?? Path.Combine(AppContext.BaseDirectory, "Screenshots");
        Directory.CreateDirectory(folder);
        Theme.Apply(ColorScheme.Dark);
        Texts.Current.Choose("de");
        var client = new FakeWebcamClient(DemoStates.LiveInProgram);
        var model = new MainViewModel(client, new SettingsStore(null), new Desktop(), UiThread.For(System.Windows.Threading.Dispatcher.CurrentDispatcher), Texts.Current);
        var window = new MainWindow(model, client);
        window.Show();
        await model.StartAsync();
        await Task.Delay(1500, TestContext.Current.CancellationToken);
        Save(window, 1.25, Path.Combine(folder, "main.png"));
    });

    private static void Save(Window window, double scale, string path)
    {
        var root = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
        var bitmap = new RenderTargetBitmap(
            (int)(root.ActualWidth * scale), (int)(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
