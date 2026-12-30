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

    /// <summary>Plays with a simulated phone. Changes nothing on this PC.</summary>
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

        var isDemo = args.Contains(DemoOption);
        var isInBackground = args.Contains(BackgroundOption);
        using var instance = SingleInstance.Start(isDemo ? "PhoneWebcam.Demo" : "PhoneWebcam", showOther: !isInBackground);
        if (instance is null)
        {
            return 0;
        }

        CrashReport.WriteBeforeEnding(SettingsStore.Folder, args);
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        IWebcamClient client = isDemo ? new FakeWebcamClient(DemoStates.Live) : new WebcamClient();
        var store = new SettingsStore(isDemo ? null : Path.Combine(SettingsStore.Folder, SettingsStore.FileName));
        var desktop = new Desktop(isDemo ? null : Autostart.ForThisProgram);
        app.Startup += async (_, _) =>
        {
            Theme.FollowWindows();
            Texts.Current.Choose(store.Current.Language);
            var model = new MainViewModel(client, store, desktop, UiThread.For(app.Dispatcher), Texts.Current);
            app.MainWindow = CreateWindow(model, client, store);
            var tray = new TrayIcon(model.Tray);
            app.Exit += (_, _) => tray.Dispose();
            instance.Listen(() => app.Dispatcher.Invoke(desktop.ShowWindow));
            if (!isInBackground)
            {
                desktop.ShowWindow();
            }

            if (client is FakeWebcamClient demo)
            {
                new DemoWindow(demo).Show();
            }

            await model.StartAsync();
        };
        var exitCode = app.Run();
        client.DisposeAsync().AsTask().Wait(EndPatience);
        return exitCode;
    }

    private static MainWindow CreateWindow(MainViewModel model, IWebcamClient client, SettingsStore store)
    {
        var window = new MainWindow(model, client);
        window.SourceInitialized += (_, _) => (store.Current.Window ?? WindowPlacement.Of(window))?.ApplyTo(window);
        window.Closing += (_, e) =>
        {
            store.Change(settings => settings with { Window = WindowPlacement.Of(window) ?? settings.Window });

            // The view model decides. If the whole program is ending, Windows closes the window anyway and this comes too late.
            e.Cancel = true;
            window.Dispatcher.BeginInvoke(model.Closing.Close);
        };
        return window;
    }
}
