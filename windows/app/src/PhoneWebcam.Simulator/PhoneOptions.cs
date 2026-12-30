using PhoneWebcam.Core;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Session;

namespace PhoneWebcam.Simulator;

/// <summary>What the user of the phone does when a PC wants to pair by comparing a code.</summary>
internal enum PairingAnswer
{
    Allow,

    /// <summary>Waits for <see cref="SimulatedPhone.AnswerPairing"/>.</summary>
    Ask,
    Deny,
}

/// <summary>What kind of phone is simulated. What can change while it runs is in <see cref="SimulatedPhone"/>.</summary>
/// <param name="Folder">Holds the identity of the phone and the PCs it is paired with.</param>
internal sealed record PhoneOptions(string Folder)
{
    public string Name { get; init; } = "Simulated Phone";

    /// <summary>0 for any free port. Null takes the first free one of the ports that real phones use.</summary>
    public int? Port { get; init; }

    public PairingAnswer Pairing { get; init; } = PairingAnswer.Allow;

    /// <summary>What the camera is set to when the app starts.</summary>
    public StreamSettings Settings { get; init; } = PhoneCameras.Defaults;

    public bool HasSensor { get; init; } = true;

    /// <summary>Whether the user has switched the microphone on when the app starts.</summary>
    public bool HasMicrophoneOn { get; init; }

    /// <summary>The microphone hears a steady tone of this frequency instead of a voice, in hertz.</summary>
    public double? Tone { get; init; }

    public VersionRange Versions { get; init; } = VersionRange.Supported;

    public SessionLimits Limits { get; init; } = new();
}
