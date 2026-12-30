using System.Windows.Media;
using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

/// <summary>The microphone of the phone, as far as this PC decides about it. Only the phone can switch it on.</summary>
public sealed class MicrophoneViewModel : Observable
{
    private readonly Texts _texts;
    private ClientState _state = new();

    public MicrophoneViewModel(IWebcamClient client, UiThread ui, Texts texts)
    {
        _texts = texts;
        ReadLevel = () => client.MicrophoneLevel;
        IsOn = new(ui, true, value => client.ChangeOptions(client.State.Options with { Microphone = value }));
        Volume = new(ui, 1, value => client.ChangeOptions(client.State.Options with { MicrophoneVolume = value }));
        ResetVolume = new Command(() => Volume.Value = 1);
        IsOn.PropertyChanged += (_, _) => NotifyAll();
        Volume.PropertyChanged += (_, _) => NotifyAll();
    }

    /// <summary>Use the sound of the phone on this PC.</summary>
    public RemoteValue<bool> IsOn { get; }

    /// <summary>Factor for the loudness.</summary>
    public RemoteValue<double> Volume { get; }

    public Command ResetVolume { get; }

    public Func<double> ReadLevel { get; }

    /// <summary>False as long as nobody knows whether this PC has a virtual microphone.</summary>
    public bool IsKnown => _state.VirtualMicrophone.State != VirtualMicrophoneState.Unknown;

    /// <summary>Without the driver there is nothing to switch on, only something to set up.</summary>
    public bool NeedsSetup => _state.VirtualMicrophone.State is
        VirtualMicrophoneState.NotInstalled or VirtualMicrophoneState.RestartNeeded or VirtualMicrophoneState.Failed;

    /// <summary>Sound from the phone arrives.</summary>
    public bool IsLive => IsOn.Value && _state.PhoneStatus?.Microphone == MicrophoneState.On;

    /// <summary>The user has to do something on the phone.</summary>
    public bool HasProblem => !NeedsSetup && IsOn.Value
        && _state.PhoneStatus?.Microphone is MicrophoneState.Off or MicrophoneState.Silenced or MicrophoneState.Failed;

    /// <summary>What is going on, or who has to do what next.</summary>
    public string Text => (_state.VirtualMicrophone.State, IsOn.Value, _state.PhoneStatus?.Microphone) switch
    {
        (VirtualMicrophoneState.NotInstalled, _, _) => _texts["Microphone_NotInstalled"],
        (VirtualMicrophoneState.RestartNeeded, _, _) => _texts["Microphone_RestartNeeded"],
        (VirtualMicrophoneState.Failed, _, _) => _texts["Microphone_Failed"],
        (_, false, _) => _texts["Microphone_Muted"],
        (_, _, null) => _texts["Microphone_Waiting"],
        (_, _, MicrophoneState.Off) => _texts["Microphone_PhoneOff"],
        (_, _, MicrophoneState.Silenced) => _texts["Microphone_Silenced"],
        (_, _, MicrophoneState.Failed) => _texts["Microphone_PhoneFailed"],
        _ => _state.VirtualMicrophone.Listeners switch
        {
            0 => _texts.Format("Microphone_Unused", ShortName),
            1 => _texts["Microphone_Listener"],
            var listeners => _texts.Format("Microphone_Listeners", listeners),
        },
    };

    /// <summary>What to look for in other programs.</summary>
    public string Name => _state.VirtualMicrophone.Name ?? "";

    /// <summary>The name without the driver in brackets, which many programs cut off anyway.</summary>
    public string ShortName => Name.Split(" (")[0];

    public string NameHint => _texts.Format("Microphone_Name", Name);

    /// <summary>
    /// From 0 to 1, with the unchanged loudness in the middle. The ear hears equal steps of the slider as about equal.
    /// </summary>
    public double VolumePosition
    {
        get => Math.Sqrt(Volume.Value / 4);
        set
        {
            if (Math.Abs(value - VolumePosition) > 0.001)
            {
                Volume.Value = Math.Abs(value - 0.5) < 0.02 ? 1 : Math.Round(4 * value * value, 2);
            }
        }
    }

    public DoubleCollection VolumeMarks { get; } = [0, 0.5, 1];

    public string VolumeText => Notice.Percent((int)Math.Round(Volume.Value * 100), _texts);

    public bool IsVolumeChanged => Volume.Value != 1;

    public void Update(ClientState state)
    {
        _state = state;
        IsOn.Update(state.Options.Microphone);
        Volume.Update(state.Options.MicrophoneVolume);
        NotifyAll();
    }
}
