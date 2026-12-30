using System.Globalization;
using PhoneWebcam.Simulator;

// Other programs read the output.
CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;

CommandLine commandLine;
try
{
    commandLine = CommandLine.Parse(args);
}
catch (FormatException exception)
{
    Console.Error.WriteLine($"{exception.Message}. Try --help.");
    return 2;
}

if (commandLine.IsHelpWanted)
{
    Console.WriteLine(CommandLine.Help);
    return 0;
}

using var time = new CancellationTokenSource(commandLine.Duration ?? Timeout.InfiniteTimeSpan);
Console.CancelKeyPress += (_, pressed) =>
{
    pressed.Cancel = true;
    time.Cancel();
};

using var folder = commandLine.IsTemporary ? new TemporaryFolder() : null;
await using var phone = new SimulatedPhone(folder is null ? commandLine.Phone : commandLine.Phone with { Folder = folder.Path });
phone.Reported += Write;
if (commandLine.Invitation is { } invitation && !phone.Scan(invitation))
{
    Console.Error.WriteLine("The text after --scan is not a QR code for pairing.");
    return 2;
}

Write($"{commandLine.Phone.Name} waits on 127.0.0.1:{phone.Port}");
await using var adb = commandLine.AdbPort is { } port ? new FakeAdbServer(port) : null;
if (adb is not null)
{
    adb.Plug(phone);
    Write($"It is on a cable. The adb server listens on port {adb.Port}");
}

var controls = new Controls(phone, Write);
if (!commandLine.HasPc)
{
    await controls.RunAsync(time.Token);
    return 0;
}

using var pcFolder = new TemporaryFolder();
await using var pc = new PcSide(pcFolder.Path, adb?.Port, Write);
try
{
    if (await pc.StartAsync(phone.Port, time.Token))
    {
        Write("Ready");
        await controls.RunAsync(time.Token);
        if (await pc.ShowsPicturesAsync(CancellationToken.None))
        {
            Write("Pictures arrived until the end");
            return 0;
        }
    }
}
catch (OperationCanceledException)
{
    // The time was over before the first picture.
}

Write("No pictures arrive on the PC");
return 1;

static void Write(string text) => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {text}");
