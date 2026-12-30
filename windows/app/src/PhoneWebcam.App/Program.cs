using System.IO;
using System.Windows;
using PhoneWebcam.App.Demo;
using PhoneWebcam.App.Look;
using PhoneWebcam.App.Platform;
using PhoneWebcam.App.Text;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.App.Views;

namespace PhoneWebcam.App;

public static class Program
{
    /// <summary>Starts without a window, next to the clock.</summary>
    public const string BackgroundOption = "--background";

    private const string RemoveUserDataOption = "--remove-user-data";

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains(RemoveUserDataOption))
        {
            UserData.RemoveAll();
            return 0;
        }

        var app = new App();
        app.InitializeComponent();
        app.Startup += async (_, _) => await StartAsync(app);
        return app.Run();
    }

    private static async Task StartAsync(App app)
    {
        app.ShutdownMode = ShutdownMode.OnMainWindowClose;
        Theme.FollowWindows();

        var store = new SettingsStore(Path.Combine(SettingsStore.Folder, "ui.json"));
        Texts.Current.Choose(store.Current.Language);
        var client = new FakeWebcamClient(DemoStates.Live);
        var model = new MainViewModel(client, store, new Desktop(), UiThread.For(app.Dispatcher), Texts.Current);
        app.MainWindow = new MainWindow(model, client);
        app.MainWindow.Show();
        await model.StartAsync();
    }
}
