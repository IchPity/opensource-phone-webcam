using System.Globalization;
using PhoneWebcam.Core;
using PhoneWebcam.Core.Protocol;

namespace PhoneWebcam.Simulator;

/// <summary>The options of the command line.</summary>
internal sealed record CommandLine
{
    private const string DefaultFolderName = "OpenSourcePhoneWebcam.Simulator";

    public static readonly string Help = $"""
        Plays the phone for OpenSource Phone Webcam, so that the Windows program can be developed
        and tested without one. It sends a moving test picture and can only be reached from this PC.
        In the Windows program, connect to the address 127.0.0.1.

        Usage: PhoneWebcam.Simulator [options]

          --name <text>         Name of the phone (default: Simulated Phone)
          --port <number>       TCP port, 0 for any free one (default: the first free one of 47653 to 47657)
          --pairing <answer>    What the user of the phone says when a PC wants to pair:
                                allow (default), deny, or ask to decide with the keys y and n
          --mode <mode>         Resolution and frame rate at the start, for example 1920x1080@60 (default: 1280x720@30)
          --scan <text>         Act as if the phone had scanned the QR code with this content
          --data <folder>       Where the phone keeps its identity and its PCs. Several phones at the same
                                time need different folders (default: %LOCALAPPDATA%\{DefaultFolderName})
          --temporary           Be a new phone that forgets everything at the end
          --microphone          The microphone is switched on. It hears a made-up voice, and once per second a beep
                                together with a white flash in the picture
          --tone <hertz>        The same, but it hears a steady tone and nothing else
          --no-sensor           The phone cannot tell how it is held
          --version-range <n-m> Protocol versions of the phone, for example 2-3 (default: 1-1)
          --usb <port>          Put the phone on a cable: play the adb server on this port, 0 for any free one.
                                The Windows program uses it if ANDROID_ADB_SERVER_PORT is set to the same number
          --with-pc             Play the PC as well, without a window: a new phone and a new PC pair by themselves,
                                and the virtual camera appears if its DLL is registered. Writes Ready as soon as
                                pictures arrive. From then on the phone only films while a program uses the camera.
                                The exit code is 0 only if pictures still arrive at the end
          --duration <seconds>  Quit after this time
          --help                Show this text

        While it runs, press a key, or write the word to the standard input if that is not a keyboard:

        {Controls.Help}
        """;

    public bool IsHelpWanted { get; private init; }

    public bool IsTemporary { get; private init; }

    public bool HasPc { get; private init; }

    /// <summary>Where to play the adb server. Null if there is no cable.</summary>
    public int? AdbPort { get; private init; }

    public string? Invitation { get; private init; }

    public TimeSpan? Duration { get; private init; }

    public PhoneOptions Phone { get; private init; } = new(DefaultFolder);

    private static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), DefaultFolderName);

    /// <exception cref="FormatException">The message tells the user what is wrong.</exception>
    public static CommandLine Parse(string[] args)
    {
        var result = new CommandLine();
        for (var i = 0; i < args.Length; i++)
        {
            var name = args[i];
            string Value() => ++i < args.Length ? args[i] : throw new FormatException($"{name} needs a value");

            result = name switch
            {
                "--name" => result with { Phone = result.Phone with { Name = Value() } },
                "--port" => result with { Phone = result.Phone with { Port = Number(name, Value(), 0, 65535) } },
                "--pairing" => result with { Phone = result.Phone with { Pairing = Answer(Value()) } },
                "--scan" => result with { Invitation = Value() },
                "--data" => result with { Phone = result.Phone with { Folder = Path.GetFullPath(Value()) } },
                "--temporary" => result with { IsTemporary = true },
                "--usb" => result with { AdbPort = Number(name, Value(), 0, 65535) },
                "--with-pc" => result with { IsTemporary = true, HasPc = true },
                "--mode" => result with { Phone = result.Phone with { Settings = Mode(Value()) } },
                "--microphone" => result with { Phone = result.Phone with { HasMicrophoneOn = true } },
                "--tone" => result with { Phone = result.Phone with { HasMicrophoneOn = true, Tone = Number(name, Value(), 20, 20_000) } },
                "--no-sensor" => result with { Phone = result.Phone with { HasSensor = false } },
                "--version-range" => result with { Phone = result.Phone with { Versions = Versions(Value()) } },
                "--duration" => result with { Duration = TimeSpan.FromSeconds(Number(name, Value(), 1, 1_000_000)) },
                "--help" or "-h" or "-?" or "/?" => result with { IsHelpWanted = true },
                _ => throw new FormatException($"Unknown option {name}"),
            };
        }

        return result;
    }

    private static int Number(string name, string text, int min, int max) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= min && number <= max
            ? number
            : throw new FormatException($"{name} needs a number from {min} to {max}");

    private static PairingAnswer Answer(string text) => text switch
    {
        "allow" => PairingAnswer.Allow,
        "deny" => PairingAnswer.Deny,
        "ask" => PairingAnswer.Ask,
        _ => throw new FormatException("--pairing needs allow, deny or ask"),
    };

    private static StreamSettings Mode(string text)
    {
        var modes = PhoneCameras.Find(PhoneCameras.Defaults.Camera).Modes
            .SelectMany(mode => mode.Fps.Select(fps => PhoneCameras.Defaults with { Width = mode.Width, Height = mode.Height, Fps = fps }))
            .ToDictionary(settings => $"{settings.Width}x{settings.Height}@{settings.Fps}");
        return modes.GetValueOrDefault(text) ?? throw new FormatException($"--mode needs one of {string.Join(", ", modes.Keys)}");
    }

    private static VersionRange Versions(string text)
    {
        var parts = text.Split('-');
        return parts.Length == 2
               && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var min)
               && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var max)
               && min >= 1 && max >= min
            ? new VersionRange(min, max)
            : throw new FormatException("--version-range needs two numbers, for example 2-3");
    }
}
