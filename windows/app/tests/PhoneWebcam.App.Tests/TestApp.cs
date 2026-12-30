using Microsoft.Extensions.Time.Testing;
using PhoneWebcam.App.Demo;
using PhoneWebcam.App.Platform;
using PhoneWebcam.App.Text;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests;

/// <summary>All view models with a simulated phone, and a clock that only moves when a test says so.</summary>
internal sealed class TestApp
{
    public TestApp(ClientState state)
    {
        Texts.Choose("en");
        Client = new FakeWebcamClient(state, hasCamera: false, Time);
        Model = new MainViewModel(Client, Store, Desktop, new UiThread(action => action(), Time), Texts);
        Model.SetPreviewVisible(true);
    }

    public FakeTimeProvider Time { get; } = new();

    public Texts Texts { get; } = new();

    public SettingsStore Store { get; } = new(null);

    public TestDesktop Desktop { get; } = new();

    public FakeWebcamClient Client { get; }

    public MainViewModel Model { get; }

    public ConnectionPhase Phase => Client.State.Connection.Phase;
}

internal sealed class TestDesktop : IDesktop
{
    public bool StartsWithWindows { get; set; }

    public List<string> Opened { get; } = [];

    public bool HasExited { get; private set; }

    public bool IsWindowVisible { get; private set; } = true;

    public void Open(string address) => Opened.Add(address);

    public void ShowWindow() => IsWindowVisible = true;

    public void HideWindow() => IsWindowVisible = false;

    public void Exit() => HasExited = true;
}
