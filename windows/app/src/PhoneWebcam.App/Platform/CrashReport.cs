using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using PhoneWebcam.App.Text;

namespace PhoneWebcam.App.Platform;

/// <summary>Writes down why the program had to end, and tells the user. Nothing is sent anywhere.</summary>
public static class CrashReport
{
    internal const string NamePattern = "crash-*.txt";

    private const int Kept = 5;

    private static Thread? _telling;

    /// <summary>Everything that nobody else handles ends up here, no matter on which thread it happened.</summary>
    public static void WriteBeforeEnding(string folder, string[] arguments) =>
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            // The thread that failed could still show windows and fail again while it waits for the answer.
            var telling = new Thread(() => Tell(Write(folder, (Exception)e.ExceptionObject, DateTime.Now), arguments));
            telling.SetApartmentState(ApartmentState.STA);
            if (Interlocked.CompareExchange(ref _telling, telling, null) is not { } first)
            {
                telling.Start();
                telling.Join();
            }
            else if (first != Thread.CurrentThread)
            {
                // Something else fails in the meantime. The user can still answer first.
                first.Join();
            }
        };

    /// <returns>Null if the report could not be written.</returns>
    internal static string? Write(string folder, Exception exception, DateTime time)
    {
        var version = FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).ProductVersion;
        var report = $"""
            Phone Webcam {version}
            {RuntimeInformation.OSDescription}, {RuntimeInformation.OSArchitecture}, {RuntimeInformation.FrameworkDescription}

            {exception}
            """;
        try
        {
            Directory.CreateDirectory(folder);
            foreach (var old in Directory.GetFiles(folder, NamePattern).Order().SkipLast(Kept - 1))
            {
                File.Delete(old);
            }

            var file = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"crash-{time:yyyyMMdd-HHmmss}.txt"));
            File.WriteAllText(file, WithoutUser(report));
            return file;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The report may end up in public. The folder of the user often contains a real name.</summary>
    private static string WithoutUser(string report) => report.Replace(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);

    private static void Tell(string? file, string[] arguments)
    {
        var texts = Texts.Current;
        var restart = new TaskDialogButton(texts["Crash_Restart"]);
        var show = new TaskDialogButton(texts["Crash_Folder"]) { AllowCloseDialog = false, Visible = file is not null };
        show.Click += (_, _) => Process.Start("explorer.exe", $"/select,\"{file}\"").Dispose();
        var answer = TaskDialog.ShowDialog(new TaskDialogPage
        {
            Caption = texts["App_Name"],
            Heading = texts["Crash_Title"],
            Text = file is null ? null : $"{texts["Crash_Text"]}\n\n{file}",
            Icon = TaskDialogIcon.Error,
            Buttons = { restart, show, TaskDialogButton.Close },
            DefaultButton = restart,
        });
        if (answer == restart)
        {
            Process.Start(Environment.ProcessPath!, arguments).Dispose();
        }
    }
}
