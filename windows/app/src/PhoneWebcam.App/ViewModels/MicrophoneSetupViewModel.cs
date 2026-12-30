using PhoneWebcam.App.Platform;
using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

public enum MicrophoneSetupStep
{
    /// <summary>Explains why a driver is needed, who makes it and what will happen.</summary>
    Offer,
    Downloading,

    /// <summary>The setup of the maker is open.</summary>
    Running,

    /// <summary>The setup has ended, but there is no driver.</summary>
    Cancelled,

    /// <summary>The setup could not be downloaded, checked or started.</summary>
    Failed,
    RestartNeeded,

    /// <summary>The driver is there, but it does not work.</summary>
    Broken,

    /// <summary>Tells how to use the microphone.</summary>
    Done,
}

/// <summary>Leads through the installation of the audio driver. Nothing is downloaded before the user has pressed the button.</summary>
public sealed class MicrophoneSetupViewModel : Observable
{
    public const string MakerPage = "https://www.vb-cable.com";

    private readonly IWebcamClient _client;
    private readonly UiThread _ui;
    private readonly Texts _texts;
    private CancellationTokenSource? _installing;
    private MicrophoneSetupStep _lastResult = MicrophoneSetupStep.Offer;
    private VirtualMicrophoneStatus _microphone = new(VirtualMicrophoneState.Unknown);
    private double _progress;

    public MicrophoneSetupViewModel(IWebcamClient client, IDesktop desktop, UiThread ui, Texts texts)
    {
        (_client, _ui, _texts) = (client, ui, texts);
        Install = new Command(() => _ = InstallAsync());
        Cancel = new Command(() => _installing?.Cancel());
        OpenMakerPage = new Command(() => desktop.Open(MakerPage));
        OpenSoundSettings = new Command(() => desktop.Open("ms-settings:sound"));
    }

    public MicrophoneSetupStep Step => (_installing, _microphone.State) switch
    {
        (not null, _) => _progress < 1 ? MicrophoneSetupStep.Downloading : MicrophoneSetupStep.Running,
        (_, VirtualMicrophoneState.Ready) => MicrophoneSetupStep.Done,
        (_, VirtualMicrophoneState.RestartNeeded) => MicrophoneSetupStep.RestartNeeded,
        (_, VirtualMicrophoneState.Failed) => MicrophoneSetupStep.Broken,
        _ => _lastResult,
    };

    public string Title => _texts[$"MicrophoneSetup_{Step}_Title"];

    public string Text => _texts[$"MicrophoneSetup_{Step}_Text"];

    /// <summary>The button that starts the setup makes sense.</summary>
    public bool CanInstall => Step is MicrophoneSetupStep.Offer or MicrophoneSetupStep.Cancelled or MicrophoneSetupStep.Failed or MicrophoneSetupStep.Broken;

    public string InstallText => _texts[Step == MicrophoneSetupStep.Offer ? "MicrophoneSetup_Install" : "MicrophoneSetup_Again"];

    public string PickText => _texts.Format("MicrophoneSetup_Done_Pick", _microphone.Name ?? "");

    /// <summary>From 0 to 1.</summary>
    public double Progress
    {
        get => _progress;
        private set
        {
            _progress = value;
            NotifyAll();
        }
    }

    public Command Install { get; }

    public Command Cancel { get; }

    public Command OpenMakerPage { get; }

    public Command OpenSoundSettings { get; }

    /// <summary>The user opens the page. What came of an earlier try does not matter any more.</summary>
    public void Open()
    {
        _lastResult = MicrophoneSetupStep.Offer;
        NotifyAll();
    }

    public void Update(ClientState state)
    {
        _microphone = state.VirtualMicrophone;
        NotifyAll();
    }

    private async Task InstallAsync()
    {
        if (_installing is not null)
        {
            return;
        }

        using var installing = new CancellationTokenSource();
        _installing = installing;
        Progress = 0;
        try
        {
            await _client.InstallVirtualMicrophoneAsync(new ProgressOn(_ui, value => Progress = value), installing.Token);
            _lastResult = MicrophoneSetupStep.Cancelled;
        }
        catch (OperationCanceledException) when (installing.IsCancellationRequested)
        {
            _lastResult = MicrophoneSetupStep.Offer;
        }
        catch (Exception)
        {
            // Whatever went wrong between the download and the start of the setup, the way out is the same.
            _lastResult = MicrophoneSetupStep.Failed;
        }
        finally
        {
            _installing = null;
            NotifyAll();
        }
    }
}
