using PhoneWebcam.Simulator;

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
await new Controls(phone, Write).RunAsync(time.Token);
return 0;

static void Write(string text) => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {text}");
