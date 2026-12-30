using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using PhoneWebcam.Core.Storage;

namespace PhoneWebcam.Core.Usb;

/// <summary>The program adb. It is only needed to start a server if none is running.</summary>
/// <param name="folders">Where to look for it, best place first.</param>
internal sealed class AdbProgram(IReadOnlyList<string> folders, Log log)
{
    public const string PortVariable = "ANDROID_ADB_SERVER_PORT";
    public const string FolderName = "platform-tools";

    /// <summary>Gets the files first, so that there never is half an adb.</summary>
    public const string NewFolderName = FolderName + ".new";

    public const string FileName = "adb.exe";

    /// <summary>What this app keeps of the download.</summary>
    public static readonly string[] Files = [FileName, "AdbWinApi.dll", "AdbWinUsbApi.dll", "NOTICE.txt"];

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    /// <summary>Next to this program, and where adb is on the PCs of people who already use it.</summary>
    public static IReadOnlyList<string> UsualFolders
    {
        get
        {
            var programs = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string?[] kits =
            [
                Environment.GetEnvironmentVariable("ANDROID_HOME"),
                Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
                Path.Combine(programs, "Android", "Sdk"),
            ];
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            return
            [
                Path.Combine(AppContext.BaseDirectory, FolderName),
                .. kits.Where(kit => !string.IsNullOrWhiteSpace(kit)).Select(kit => Path.Combine(kit!, FolderName)),
                .. path.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(folder => folder.Trim('"')),
            ];
        }
    }

    /// <returns>Null if there is none.</returns>
    public string? Find() => folders
        .Where(Path.IsPathFullyQualified) // "." in the PATH must not start a program from any folder.
        .Select(folder => Path.Combine(folder, FileName))
        .FirstOrDefault(File.Exists);

    /// <summary>Starts a server that outlives this app, because other programs may use it by then.</summary>
    /// <returns>False if that does not work.</returns>
    public async Task<bool> StartServerAsync(string program, int port, CancellationToken cancellationToken)
    {
        // The output is not redirected, because the server would inherit it, and then its end would never come.
        var start = new ProcessStartInfo(program, "start-server")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Environment.SystemDirectory,
            Environment = { [PortVariable] = port.ToString(CultureInfo.InvariantCulture) },
        };
        try
        {
            using var process = Process.Start(start)!;
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            patience.CancelAfter(Patience);
            await process.WaitForExitAsync(patience.Token).ConfigureAwait(false);
            log.Info($"Starting adb ended with {process.ExitCode}");
            return process.ExitCode == 0;
        }
        catch (Win32Exception exception)
        {
            log.Warning("Cannot start adb", exception);
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            log.Warning("adb does not get its server started");
            return false;
        }
    }
}
