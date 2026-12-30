using System.IO;
using System.Windows;
using PhoneWebcam.App.Demo;
using PhoneWebcam.App.Look;
using PhoneWebcam.App.Platform;
using PhoneWebcam.App.Text;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.App.Views;
using PhoneWebcam.Core;

namespace PhoneWebcam.App;

public static class Program
{
    /// <summary>Starts without a window, next to the clock.</summary>
    public const string BackgroundOption = "--background";

    /// <summary>Plays with a simulated phone. Leaves the settings of the user alone.</summary>
    private const string DemoOption = "--demo";

    private const string RemoveUserDataOption = "--remove-user-data";

    /// <summary>What has not ended after this time ends together with the process.</summary>
    private static readonly TimeSpan EndPatience = TimeSpan.FromSeconds(3);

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
        var isDemo = args.Contains(DemoOption);
        IWebcamClient client = isDemo ? new FakeWebcamClient(DemoStates.Live) : new WebcamClient();
        var store = new SettingsStore(isDemo ? null : Path.Combine(SettingsStore.Folder, "ui.json"));
        app.Startup += async (_, _) => await StartAsync(app, client, store);
        var exitCode = app.Run();
        client.DisposeAsync().AsTask().Wait(EndPatience);
        return exitCode;
    }

    private static async Task StartAsync(App app, IWebcamClient client, SettingsStore store)
    {
        app.ShutdownMode = ShutdownMode.OnMainWindowClose;
        Theme.FollowWindows();
        Texts.Current.Choose(store.Current.Language);
        var model = new MainViewModel(client, store, new Desktop(), UiThread.For(app.Dispatcher), Texts.Current);
        app.MainWindow = new MainWindow(model, client);
        app.MainWindow.Show();
        await model.StartAsync();
    }
}
