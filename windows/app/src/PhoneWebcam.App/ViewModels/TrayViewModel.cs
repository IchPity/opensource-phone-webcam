using PhoneWebcam.App.Platform;
using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

public enum TrayState
{
    /// <summary>No phone is connected.</summary>
    Off,

    /// <summary>A phone is connected, but its camera is off.</summary>
    Ready,

    /// <summary>The camera or the microphone of the phone is on.</summary>
    Live,
}

/// <summary>The icon next to the clock and its menu.</summary>
public sealed class TrayViewModel : Observable
{
    private readonly Texts _texts;
    private ClientState _client = new();
    private bool _hasSound;

    public TrayViewModel(MainViewModel main, IDesktop desktop, Texts texts)
    {
        _texts = texts;
        Open = new Command(desktop.ShowWindow);
        ToggleConnection = new Command(() => main.Execute(IsConnected ? UserAction.Disconnect : UserAction.Connect));
        Exit = new Command(desktop.Exit);
    }

    public TrayState State => _client.Connection.Phase switch
    {
        ConnectionPhase.Streaming => TrayState.Live,
        ConnectionPhase.Connected when _hasSound => TrayState.Live,
        ConnectionPhase.Connected => TrayState.Ready,
        _ => TrayState.Off,
    };

    public string Tip { get; private set; } = "";

    /// <summary>Null if there is no phone that could be connected.</summary>
    public string? ConnectionText => IsConnected
        ? _texts.Format("Tray_Disconnect", Notice.NameOf(_client.Connection, _texts) ?? _texts["Phone_Unnamed"])
        : Notice.BestPhone(_client.Phones) is { IsPaired: true } phone ? _texts.Format("Tray_Connect", Notice.NameOf(phone, _texts)) : null;

    public Command Open { get; }

    public Command ToggleConnection { get; }

    public Command Exit { get; }

    private bool IsConnected => _client.Connection.Phase != ConnectionPhase.Disconnected;

    public void Update(ClientState client, StatusPath path, bool hasSound)
    {
        (_client, _hasSound) = (client, hasSound);
        var detail = State == TrayState.Off ? path.Phone.Detail : path.Picture.Title;
        var picture = $"{path.Phone.Title}, {detail}";
        Tip = _texts.Format("Tray_Tip", hasSound ? _texts.Format("Tray_Microphone", picture) : picture);
        NotifyAll();
    }
}
