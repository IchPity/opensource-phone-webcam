using PhoneWebcam.App.Platform;
using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

public enum Page
{
    Camera,
    Phones,
    Guide,
    Settings,
}

/// <summary>
/// Everything the window shows, derived from the state of the client. Lives on the user interface thread.
/// </summary>
public sealed class MainViewModel : Observable
{
    public const string ReleasePage = "https://github.com/IchPity/opensource-phone-webcam/releases/latest";

    /// <summary>After this time without a new picture, the old one no longer counts as live.</summary>
    private static readonly TimeSpan PictureLifetime = TimeSpan.FromSeconds(3);

    private readonly IWebcamClient _client;
    private readonly IDesktop _desktop;
    private readonly UiThread _ui;
    private readonly Texts _texts;
    private int _isRefreshPending;
    private bool _isPreviewVisible;
    private DateTimeOffset _lastPicture = DateTimeOffset.MinValue;
    private ConnectionPhase _phase;
    private Page _page;
    private string? _lastAddress;
    private Notice? _stage;
    private Notice? _bar;
    private StatusPath _path;
    private PairingPrompt? _pairing;

    public MainViewModel(IWebcamClient client, SettingsStore store, IDesktop desktop, UiThread ui, Texts texts)
    {
        (_client, _desktop, _ui, _texts) = (client, desktop, ui, texts);
        Position = new(client, ui, texts);
        Camera = new(client, ui, texts);
        Phones = new(this, client, texts);
        Guide = new(this, client, ui, texts);
        Settings = new(client, store, desktop, texts);
        Adb = new(client, texts);
        _path = StatusPath.For(client.State, false, false, texts);

        Do = new Command(action => Execute((UserAction)action!));
        ShowPhones = new Command(() => Page = Page.Phones);
        ShowSettings = new Command(() => Page = Page.Settings);
        AddPhone = new Command(() => OpenGuide(GuideStep.App));
        Back = new Command(GoBack);
        ConfirmCode = new Command(() => client.AnswerPairing(true));
        RejectCode = new Command(() => client.AnswerPairing(false));
        TryCamera = new Command(() => desktop.Open("microsoft.windows.camera:"));
        ReadAdbTerms = new Command(() => desktop.Open("https://developer.android.com/studio/releases/platform-tools"));

        client.StateChanged += _ => RefreshSoon();
        texts.PropertyChanged += (_, _) => RefreshSoon();
        Refresh();
    }

    public PositionViewModel Position { get; }

    public CameraViewModel Camera { get; }

    public PhonesViewModel Phones { get; }

    public GuideViewModel Guide { get; }

    public SettingsViewModel Settings { get; }

    public AdbViewModel Adb { get; }

    public Page Page
    {
        get => _page;
        set
        {
            Set(ref _page, value);
            Guide.IsOpen = value == Page.Guide;
        }
    }

    public StatusPath Path
    {
        get => _path;
        private set => Set(ref _path, value);
    }

    /// <summary>What stands in place of the picture. Null while the picture is running.</summary>
    public Notice? Stage
    {
        get => _stage;
        private set => Set(ref _stage, value);
    }

    /// <summary>A problem next to the picture.</summary>
    public Notice? Bar
    {
        get => _bar;
        private set => Set(ref _bar, value);
    }

    public PairingPrompt? Pairing
    {
        get => _pairing;
        private set => Set(ref _pairing, value);
    }

    public string PairingTitle => _texts.Format("Pairing_Title", Pairing is { PhoneName: { Length: > 0 } name } ? name : _texts["Phone_Unnamed"]);

    public string PairingText => _texts[Pairing?.ConfirmHere == true ? "Pairing_TextBoth" : "Pairing_TextPhone"];

    /// <summary>In two groups, which are easier to compare.</summary>
    public string PairingCode => Pairing is { Code.Length: 6 } prompt ? $"{prompt.Code[..3]} {prompt.Code[3..]}" : "";

    /// <summary>The phone and its settings are known, so the controls make sense.</summary>
    public bool HasControls => _client.State.Settings is not null && _client.State.Cameras.Count > 0;

    /// <summary>The phone listens to changes right now.</summary>
    public bool CanControl => _client.State.Connection.Phase is ConnectionPhase.Connected or ConnectionPhase.Streaming;

    public Statistics? Statistics => _client.State.Statistics;

    public PictureDetails? Details => Statistics is { } statistics ? PictureDetails.For(statistics, _texts) : null;

    public string TrayTip => _texts.Format("Tray_Tip", $"{Path.Phone.Title}, {(CanControl ? Path.Picture.Title : Path.Phone.Detail)}");

    public Command Do { get; }

    public Command ShowPhones { get; }

    public Command ShowSettings { get; }

    public Command AddPhone { get; }

    public Command Back { get; }

    public Command ConfirmCode { get; }

    public Command RejectCode { get; }

    public Command TryCamera { get; }

    public Command ReadAdbTerms { get; }

    /// <summary>Starts the client and shows new users how to begin.</summary>
    public async Task StartAsync()
    {
        await _client.StartAsync();
        Refresh();
        if (_client.State.Phones.All(phone => !phone.IsPaired))
        {
            OpenGuide(GuideStep.App);
        }
    }

    public void Connect(string phoneId)
    {
        _lastAddress = null;
        _client.Connect(phoneId);
        Page = Page.Camera;
    }

    /// <returns>False if this is not an address.</returns>
    public bool ConnectToAddress(string address)
    {
        if (!_client.ConnectToAddress(address))
        {
            return false;
        }

        _lastAddress = address;
        Page = Page.Camera;
        return true;
    }

    /// <summary>Called by the window when it is shown, hidden, or covered by the lock screen.</summary>
    public void SetPreviewVisible(bool isVisible)
    {
        if (_isPreviewVisible != isVisible)
        {
            _isPreviewVisible = isVisible;
            _client.SetPreviewVisible(isVisible);
            Refresh();
        }
    }

    /// <summary>Called by the window for every picture on the screen.</summary>
    public void OnPictureShown()
    {
        var isFirst = !HasPicture;
        _lastPicture = _ui.Now;
        if (isFirst)
        {
            Refresh();
        }
    }

    public void Execute(UserAction action)
    {
        switch (action)
        {
            case UserAction.Connect when Notice.BestPhone(_client.State.Phones) is { } phone:
                Connect(phone.Id);
                break;
            case UserAction.Retry when _lastAddress is not null:
                ConnectToAddress(_lastAddress);
                break;
            case UserAction.Retry when _client.State.Connection.PhoneId is { } phoneId:
                Connect(phoneId);
                break;
            case UserAction.Disconnect:
                _client.Disconnect();
                break;
            case UserAction.ShowGuide:
                OpenGuide(GuideStep.App);
                break;
            case UserAction.ShowCableGuide:
                OpenGuide(GuideStep.Cable);
                break;
            case UserAction.LowerQuality:
                Camera.Quality.Value = Quality.Default;
                break;
            case UserAction.GetInstaller:
                _desktop.Open(ReleasePage);
                break;
            case UserAction.OpenCameraPrivacy:
                _desktop.Open("ms-settings:privacy-webcam");
                break;
            default:
                Page = Page.Phones;
                break;
        }
    }

    private bool HasPicture => _ui.Now - _lastPicture < PictureLifetime;

    private void OpenGuide(GuideStep step)
    {
        Guide.Step = step;
        Page = Page.Guide;
    }

    private void GoBack()
    {
        if (Page != Page.Guide || !Guide.GoBack())
        {
            Page = Page.Camera;
        }
    }

    /// <summary>Many changes at once lead to one refresh with the newest state.</summary>
    private void RefreshSoon()
    {
        if (Interlocked.Exchange(ref _isRefreshPending, 1) == 0)
        {
            _ui.Post(Refresh);
        }
    }

    private void Refresh()
    {
        Interlocked.Exchange(ref _isRefreshPending, 0);
        var state = _client.State;
        var phase = state.Connection.Phase;
        if (phase != ConnectionPhase.Streaming || state.PhoneStatus?.Problem is not null)
        {
            _lastPicture = DateTimeOffset.MinValue;
        }

        Position.Update(state);
        Camera.Update(state);
        Phones.Update(state);
        Guide.Update(state);
        Settings.Refresh();
        Adb.Update(state);
        Path = StatusPath.For(state, HasPicture, _isPreviewVisible, _texts);
        Stage = Notice.ForStage(state, HasPicture, _texts);
        Bar = Notice.ForBar(state, _texts);
        Pairing = state.Pairing;

        var isNewlyConnected = phase is ConnectionPhase.Connected or ConnectionPhase.Streaming
            && _phase is not (ConnectionPhase.Connected or ConnectionPhase.Streaming);
        if (isNewlyConnected && Page is Page.Guide)
        {
            Page = Page.Camera;
        }

        _phase = phase;
        NotifyAll();
    }
}
