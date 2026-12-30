using System.Diagnostics;
using System.Security.Cryptography;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Core.Tests.Client;
using PhoneWebcam.Core.Usb;
using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Storage;

public sealed class StoredDataTests : IDisposable
{
    private readonly TemporaryFolder _parent = new();
    private readonly string _data;

    public StoredDataTests() => _data = _parent.File("data");

    public void Dispose()
    {
        DeviceIdentity.DeleteKey(_data);
        _parent.Dispose();
    }

    /// <summary>Uses what a real client leaves behind, so that a new kind of file cannot be forgotten.</summary>
    [Fact]
    public async Task Nothing_of_the_app_is_left()
    {
        using var phoneFolder = new TemporaryFolder();
        await using (var phone = new SimulatedPhone(new PhoneOptions(phoneFolder.Path) { Port = 0, Pairing = PairingAnswer.Allow }))
        await using (var pc = new TestClient(_data))
        {
            await pc.StartAndPairAsync(phone);
            pc.Client.ChangeOptions(pc.State.Options with { OnDemand = !pc.State.Options.OnDemand });
        }

        CreateFiles(AdbProgram.FolderName, AdbProgram.Files);
        CreateFiles(AdbProgram.NewFolderName, AdbProgram.Files[..2]);
        Assert.True(CngKey.Exists(DeviceIdentity.KeyName(_data)));
        Assert.True(File.Exists(Path.Combine(_data, SettingsStore.FileName)));

        WebcamClient.RemoveUserData(_data);

        Assert.False(CngKey.Exists(DeviceIdentity.KeyName(_data)));
        Assert.False(Directory.Exists(_data), string.Join(", ", Directory.Exists(_data) ? Directory.EnumerateFileSystemEntries(_data) : []));
        WebcamClient.RemoveUserData(_data);
    }

    [Fact]
    public void The_key_goes_even_if_the_folder_is_gone()
    {
        DeviceIdentity.LoadOrCreate(_data).Dispose();
        Directory.Delete(_data, recursive: true);

        WebcamClient.RemoveUserData(_data);

        Assert.False(CngKey.Exists(DeviceIdentity.KeyName(_data)));
    }

    [Fact]
    public void What_others_have_put_there_stays()
    {
        CreateFiles("", [SettingsStore.FileName, "ui.json"]);
        CreateFiles(AdbProgram.FolderName, [AdbProgram.FileName, "fastboot.exe"]);

        WebcamClient.RemoveUserData(_data);

        Assert.Equal(["fastboot.exe", "ui.json"], Directory.EnumerateFiles(_data, "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void A_file_in_use_does_not_keep_the_others()
    {
        CreateFiles("", [SettingsStore.FileName, Log.FileName]);
        using (File.Open(Path.Combine(_data, Log.FileName), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            WebcamClient.RemoveUserData(_data);
        }

        Assert.Equal([Log.FileName], Directory.EnumerateFiles(_data).Select(Path.GetFileName));
    }

    [Fact]
    public void A_link_is_not_followed()
    {
        var elsewhere = Directory.CreateDirectory(_parent.File("elsewhere")).FullName;
        File.WriteAllText(Path.Combine(elsewhere, AdbProgram.FileName), "");
        CreateFiles("", [SettingsStore.FileName]);
        var link = Path.Combine(_data, AdbProgram.FolderName);
        using (var linking = Start("cmd.exe", "/c", "mklink", "/J", link, elsewhere))
        {
            linking.WaitForExit();
        }

        Assert.True(File.Exists(Path.Combine(link, AdbProgram.FileName)));

        WebcamClient.RemoveUserData(_data);

        Assert.True(File.Exists(Path.Combine(elsewhere, AdbProgram.FileName)));
        Assert.False(File.Exists(Path.Combine(_data, SettingsStore.FileName)));
        Directory.Delete(link);
    }

    /// <summary>A harmless program with the name of adb plays the server.</summary>
    [Fact]
    public void Only_the_adb_server_in_the_folder_of_the_app_is_ended()
    {
        using var own = StartPlayedAdb(_data, AdbProgram.FolderName);
        using var similar = StartPlayedAdb(_data, AdbProgram.FolderName + "-old");
        using var foreign = StartPlayedAdb(_parent.File("sdk"), AdbProgram.FolderName);
        try
        {
            WebcamClient.RemoveUserData(_data);

            Assert.True(own.WaitForExit(TimeSpan.FromSeconds(10)));
            Assert.False(Directory.Exists(Path.Combine(_data, AdbProgram.FolderName)));
            Assert.False(similar.HasExited);
            Assert.False(foreign.HasExited);
        }
        finally
        {
            foreach (var process in new[] { own, similar, foreign })
            {
                // It waits for a command, and leaves when none can come any more.
                process.StandardInput.Close();
                process.WaitForExit();
            }
        }
    }

    private static Process StartPlayedAdb(string folder, string name)
    {
        var program = Path.Combine(Directory.CreateDirectory(Path.Combine(folder, name)).FullName, AdbProgram.FileName);
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), program);
        return Start(program, "/q", "/k");
    }

    private static Process Start(string program, params string[] arguments) => Process.Start(
        new ProcessStartInfo(program, arguments) { CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })!;

    private void CreateFiles(string folder, IEnumerable<string> names)
    {
        var path = Directory.CreateDirectory(Path.Combine(_data, folder)).FullName;
        foreach (var name in names)
        {
            File.WriteAllText(Path.Combine(path, name), "");
        }
    }
}
