using System.Globalization;
using PhoneWebcam.Core;
using PhoneWebcam.Simulator.Video;

namespace PhoneWebcam.Simulator;

/// <summary>What the user can do with the phone while it runs, by key or by word.</summary>
internal sealed class Controls(SimulatedPhone phone, Action<string> write)
{
    private sealed record Control(string Word, ConsoleKey? Key, string Help, Action<SimulatedPhone, string> Action);

    private static readonly Control[] All =
    [
        new("left", ConsoleKey.LeftArrow, "Turn the phone to the left by 90 degrees", (phone, _) => phone.Turn(phone.Angle - 90)),
        new("right", ConsoleKey.RightArrow, "Turn it to the right", (phone, _) => phone.Turn(phone.Angle + 90)),
        new("turn", null, "Hold it at an angle, for example \"turn 20\". 0 is upright", (phone, text) => phone.Turn(Number(text))),
        new("flat", ConsoleKey.F, "Lay it on the table", (phone, _) => phone.LayFlat()),
        new("camera", ConsoleKey.C, "Next camera", (phone, _) => phone.Change(new() { Camera = Next(phone.Settings.Camera) })),
        new("mode", ConsoleKey.R, "Next resolution", (phone, _) => phone.Change(NextMode(phone.Settings))),
        new("framing", ConsoleKey.G, "Next framing", (phone, _) => phone.Change(new() { Framing = Next(phone.Settings.Framing) })),
        new("orientation", ConsoleKey.O, "Next way to turn the picture upright", (phone, _) => phone.Change(new() { Orientation = Next(phone.Settings.Orientation) })),
        new("mirror", ConsoleKey.M, "Mirror the picture, or not", (phone, _) => phone.Change(new() { Mirror = !phone.Settings.Mirror })),
        new("yes", ConsoleKey.Y, "Let the PC pair", (phone, _) => phone.AnswerPairing(true)),
        new("no", ConsoleKey.N, "Do not let it pair", (phone, _) => phone.AnswerPairing(false)),
        new("scan", null, "Scan a QR code with the content that follows", (phone, text) => Scan(phone, text)),
        new("bye", ConsoleKey.B, "Disconnect the PC on the phone", (phone, _) => phone.Disconnect()),
        new("unpair", ConsoleKey.U, "Forget all PCs", (phone, _) => phone.ForgetPcs()),
        new("drop", ConsoleKey.X, "Break the connection without a word", (phone, _) => phone.DropConnections()),
        new("vanish", ConsoleKey.V, "Leave the network: the phone is gone until it is switched on again", (phone, _) => phone.Vanish()),
        new("plug", ConsoleKey.P, "Plug in the cable, see --usb", (phone, _) => SetCable(phone, UsbCable.Allowed)),
        new("unplug", ConsoleKey.L, "Pull it out", (phone, _) => SetCable(phone, null)),
        new("forbid", null, "Plug it in, but do not allow USB debugging", (phone, _) => SetCable(phone, UsbCable.NotAllowed)),
        new("off", ConsoleKey.D0, "Switch the app off", (phone, _) => phone.SwitchOff()),
        new("on", ConsoleKey.D1, "Switch it on again", (phone, _) => phone.SwitchOn()),
        new("problem", ConsoleKey.E, "Next problem with the camera, or none", (phone, _) => phone.Problem = NextProblem(phone.Problem)),
        new("microphone", ConsoleKey.S, "Switch the microphone on, or off", (phone, _) => phone.IsMicrophoneOn = !phone.IsMicrophoneOn),
        new("trouble", ConsoleKey.T, "Next trouble with the microphone, or none", (phone, _) => phone.MicrophoneTrouble = NextTrouble(phone.MicrophoneTrouble)),
        new("info", ConsoleKey.I, "Show the state of the phone", (_, _) => { }),
    ];

    public static string Help { get; } = string.Join(
        Environment.NewLine,
        All.Select(control => $"  {KeyName(control.Key),-7}{control.Word,-12}{control.Help}").Append("  Q      quit"));

    /// <summary>Works until the user quits or the time is over.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (Console.IsInputRedirected)
            {
                await ReadWordsAsync(cancellationToken);
            }
            else
            {
                await ReadKeysAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // The time is over.
        }
    }

    private async Task ReadKeysAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            while (!Console.KeyAvailable)
            {
                await Task.Delay(30, cancellationToken);
            }

            var key = Console.ReadKey(intercept: true).Key;
            if (key == ConsoleKey.Q)
            {
                return;
            }

            if (All.FirstOrDefault(control => control.Key == key) is { } control)
            {
                Do(control, "");
            }
        }
    }

    private async Task ReadWordsAsync(CancellationToken cancellationToken)
    {
        while (await Console.In.ReadLineAsync(cancellationToken) is { } line)
        {
            var words = line.Trim().Split(' ', 2);
            if (words[0] == "quit")
            {
                return;
            }

            if (All.FirstOrDefault(control => control.Word == words[0]) is { } control)
            {
                Do(control, words.Length > 1 ? words[1] : "");
            }
            else if (words[0].Length > 0)
            {
                write($"Unknown word: {words[0]}");
            }
        }

        // Started without an input, for example by another program.
        await Task.Delay(Timeout.Infinite, cancellationToken);
    }

    private void Do(Control control, string text)
    {
        try
        {
            control.Action(phone, text);
            write($"{control.Word}: {Describe()}");
        }
        catch (FormatException exception)
        {
            write(exception.Message);
        }
    }

    private string Describe()
    {
        var (settings, status) = (phone.Settings, phone.Status);
        var angle = status.Angle is { } value ? $" {value:0} degrees" : "";
        var turning = Math.Abs(Geometry.Difference(status.Angle ?? phone.Angle, phone.Angle)) > 1 ? $", turning to {phone.Angle:0}" : "";
        return $"held {status.Position}{angle}{turning}, camera {settings.Camera}, {settings.Width} x {settings.Height} at {settings.Fps} fps, "
               + $"{settings.Orientation}, {settings.Framing}{(settings.Mirror ? ", mirrored" : "")}, "
               + (phone.Problem is { } problem ? problem.ToString() : status.Streaming ? $"streaming {status.MeasuredFps} fps, {status.Dropped} dropped" : "camera closed")
               + $", microphone {status.Microphone}"
               + (phone.ConnectedPc is { } pc ? $", connected to {pc}" : ", no PC");
    }

    private static string KeyName(ConsoleKey? key) => key switch
    {
        null => "",
        ConsoleKey.LeftArrow => "Left",
        ConsoleKey.RightArrow => "Right",
        ConsoleKey.D0 => "0",
        ConsoleKey.D1 => "1",
        _ => key.ToString()!,
    };

    private static double Number(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? number
            : throw new FormatException("This needs a number of degrees");

    private static void SetCable(SimulatedPhone phone, string? state) =>
        (phone.Cable ?? throw new FormatException("There is only a cable with --usb")).State = state;

    private static void Scan(SimulatedPhone phone, string text)
    {
        if (!phone.Scan(text))
        {
            throw new FormatException("This is not a QR code for pairing");
        }
    }

    private static T Next<T>(T value)
        where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        return values[(Array.IndexOf(values, value) + 1) % values.Length];
    }

    private static StreamProblem? NextProblem(StreamProblem? problem) =>
        problem is null ? StreamProblem.CameraInUse : problem == Enum.GetValues<StreamProblem>()[^1] ? null : Next(problem.Value);

    private static MicrophoneState? NextTrouble(MicrophoneState? trouble) => trouble switch
    {
        null => MicrophoneState.Silenced,
        MicrophoneState.Silenced => MicrophoneState.Failed,
        _ => null,
    };

    private static string Next(string camera)
    {
        var ids = PhoneCameras.All.Select(info => info.Id).ToList();
        return ids[(ids.IndexOf(camera) + 1) % ids.Count];
    }

    private static SettingsChange NextMode(StreamSettings settings)
    {
        var modes = PhoneCameras.Find(settings.Camera).Modes
            .SelectMany(mode => mode.Fps.Select(fps => (mode.Width, mode.Height, Fps: fps)))
            .ToList();
        var (width, height, rate) = modes[(modes.IndexOf((settings.Width, settings.Height, settings.Fps)) + 1) % modes.Count];
        return new SettingsChange { Width = width, Height = height, Fps = rate };
    }
}
