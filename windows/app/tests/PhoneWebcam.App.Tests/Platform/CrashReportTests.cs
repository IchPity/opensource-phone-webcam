using System.IO;
using PhoneWebcam.App.Platform;

namespace PhoneWebcam.App.Tests.Platform;

public sealed class CrashReportTests : IDisposable
{
    private static readonly DateTime Time = new(2030, 1, 2, 3, 4, 5);

    private readonly string _folder = Directory.CreateTempSubdirectory("PhoneWebcam.Tests.").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Says_what_happened_but_not_who_the_user_is()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var error = new InvalidOperationException("Outer", new IOException($@"Cannot open {profile.ToUpperInvariant()}\secret.txt"));

        var file = CrashReport.Write(_folder, error, Time);

        Assert.Equal(Path.Combine(_folder, "crash-20300102-030405.txt"), file);
        var report = File.ReadAllText(file!);
        Assert.Contains("InvalidOperationException: Outer", report);
        Assert.Contains(@"Cannot open %USERPROFILE%\secret.txt", report);
        Assert.DoesNotContain(profile, report, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Keeps_only_the_newest_reports()
    {
        File.WriteAllText(Path.Combine(_folder, "log.txt"), "");
        for (var day = 0; day < 8; day++)
        {
            CrashReport.Write(_folder, new InvalidOperationException(), Time.AddDays(day));
        }

        Assert.Equal(
            ["crash-20300105-030405.txt", "crash-20300106-030405.txt", "crash-20300107-030405.txt", "crash-20300108-030405.txt",
                "crash-20300109-030405.txt", "log.txt"],
            Directory.GetFiles(_folder).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void Does_not_fail_itself()
    {
        var file = Path.Combine(_folder, "file");
        File.WriteAllText(file, "");

        Assert.Null(CrashReport.Write(Path.Combine(file, "folder"), new InvalidOperationException(), Time));
    }
}
