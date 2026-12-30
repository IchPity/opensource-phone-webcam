using System.IO;
using PhoneWebcam.App.Platform;

namespace PhoneWebcam.App.Tests.Platform;

public sealed class UserDataTests : RegistryFixture
{
    private readonly string _parent = Directory.CreateTempSubdirectory("PhoneWebcam.App.Tests-").FullName;

    [Fact]
    public void Removes_all_files_and_the_autostart()
    {
        var folder = CreateData();
        var autostart = new Autostart(User, "PhoneWebcam.exe") { IsOn = true };

        UserData.Remove(folder, autostart);

        Assert.False(Directory.Exists(folder));
        Assert.True(Directory.Exists(_parent));
        Assert.False(autostart.IsOn);
    }

    [Fact]
    public void File_in_use_does_not_keep_the_others()
    {
        var folder = CreateData();
        using (File.Open(Path.Combine(folder, "log.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            UserData.Remove(folder, new Autostart(User, "PhoneWebcam.exe"));

            Assert.Equal(["log.txt"], Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(Path.GetFileName));
        }
    }

    [Fact]
    public void Leaves_files_that_do_not_come_from_here()
    {
        var folder = CreateData();
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "");

        UserData.Remove(folder, new Autostart(User, "PhoneWebcam.exe"));

        Assert.Equal(["notes.txt"], Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName));
    }

    [Fact]
    public void Nothing_to_remove_is_fine()
    {
        UserData.Remove(Path.Combine(_parent, "missing"), new Autostart(User, "PhoneWebcam.exe"));
    }

    [Fact]
    public void Does_not_follow_a_link_out_of_the_folder()
    {
        var folder = CreateData();
        var outside = Directory.CreateDirectory(Path.Combine(_parent, "outside")).FullName;
        File.WriteAllText(Path.Combine(outside, "precious.txt"), "");
        var link = Path.Combine(folder, "link");
        using var junction = System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, outside]) { CreateNoWindow = true, RedirectStandardOutput = true })!;
        junction.WaitForExit();
        Assert.True(File.Exists(Path.Combine(link, "precious.txt")));

        UserData.Remove(folder, new Autostart(User, "PhoneWebcam.exe"));

        Assert.True(File.Exists(Path.Combine(outside, "precious.txt")));
        Assert.False(File.Exists(Path.Combine(folder, "ui.json")));

        // .NET cannot remove a folder with a link in it.
        Directory.Delete(link);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Directory.Delete(_parent, recursive: true);
        }

        base.Dispose(disposing);
    }

    private string CreateData()
    {
        var folder = Path.Combine(_parent, "OpenSourcePhoneWebcam");
        Directory.CreateDirectory(Path.Combine(folder, "platform-tools"));
        File.WriteAllText(Path.Combine(folder, "ui.json"), "{}");
        File.WriteAllText(Path.Combine(folder, "crash-20261230-120000.txt"), "");
        File.WriteAllText(Path.Combine(folder, "log.txt"), "");
        File.WriteAllText(Path.Combine(folder, "platform-tools", "adb.exe"), "");
        return folder;
    }
}
