using System.Net.Sockets;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Storage;

public sealed class StorageTests : IDisposable
{
    private static readonly PairedPhone Phone = new(Fingerprint(0xAA), "Büro-Handy")
    {
        Model = "Pixel 8",
        Address = "192.0.2.7:47653",
        LastUsed = new DateTimeOffset(2026, 12, 24, 18, 0, 0, TimeSpan.FromHours(1)),
    };

    private readonly TemporaryFolder _folder = new();
    private readonly Log _log;

    public StorageTests() => _log = new Log(_folder.Path);

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Settings_survive_a_restart()
    {
        using (var store = Open())
        {
            Assert.True(store.Current.Options.ConnectAutomatically);
            store.Update(settings => settings with { Options = new ClientOptions { OnDemand = false }, Phones = [Phone] });
        }

        using var reopened = Open();
        Assert.Equal(new ClientOptions { OnDemand = false }, reopened.Current.Options);
        Assert.Equal(Phone, Assert.Single(reopened.Current.Phones));
    }

    [Fact]
    public void Phone_that_told_nothing_about_itself_survives_a_restart()
    {
        using (var store = Open())
        {
            store.Update(settings => settings with { Phones = [new PairedPhone(Fingerprint(0xAA), "")] });
        }

        using var reopened = Open();
        Assert.Equal(new PairedPhone(Fingerprint(0xAA), ""), Assert.Single(reopened.Current.Phones));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"options\":{\"connectAuto")]
    [InlineData("null")]
    [InlineData("{\"phones\":7}")]
    [InlineData("\0\0\0\0\0\0\0\0")]
    public void Previous_version_takes_over_when_the_file_is_broken(string broken)
    {
        SaveTwice();
        File.WriteAllText(_folder.File(SettingsStore.FileName), broken);

        using var store = Open();
        Assert.Equal(Phone, Assert.Single(store.Current.Phones));
    }

    /// <summary>Files that an older version has written, or that somebody has edited.</summary>
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"options":{}}""")]
    [InlineData("""{"options":null,"phones":null}""")]
    [InlineData("""{"options":{"connectAutomatically":true,"somethingElse":true},"phones":[]}""")]
    public void What_is_missing_in_the_file_gets_its_default(string text)
    {
        File.WriteAllText(_folder.File(SettingsStore.FileName), text);

        using var store = Open();

        Assert.Equal(new ClientOptions(), store.Current.Options);
        Assert.Empty(store.Current.Phones);
    }

    [Fact]
    public void What_is_of_no_use_in_the_file_is_left_out()
    {
        var phone = $$"""{"fingerprint":"{{Fingerprint(0xAA)}}"}""";
        File.WriteAllText(
            _folder.File(SettingsStore.FileName),
            $$"""{"options":{"microphoneVolume":-5},"phones":[null,{"name":"nobody"},{"fingerprint":"abc"},{"fingerprint":"{{new string('z', 64)}}"},{{phone}},{{phone}}]}""");

        using var store = Open();

        Assert.Equal(0, store.Current.Options.MicrophoneVolume);
        Assert.Equal(new PairedPhone(Fingerprint(0xAA), ""), Assert.Single(store.Current.Phones));
    }

    [Theory]
    [InlineData(200)]
    [InlineData(1300)]
    public void Change_is_saved_later_when_the_file_is_locked(int milliseconds)
    {
        SaveTwice();
        using (var store = Open())
        {
            using (LockFile(SettingsStore.FileName))
            {
                store.Update(settings => settings with { Phones = [Phone, new PairedPhone(Fingerprint(0xBB), "new")] });
                Thread.Sleep(milliseconds);
            }
        }

        using var reopened = Open();
        Assert.Equal([Fingerprint(0xAA), Fingerprint(0xBB)], reopened.Current.Phones.Select(phone => phone.Fingerprint));
    }

    [Fact]
    public async Task Newest_version_is_loaded_when_the_file_is_locked_at_the_start()
    {
        SaveTwice();
        using (var store = Open())
        {
            store.Update(settings => settings with { Phones = [Phone, new PairedPhone(Fingerprint(0xBB), "only in the newest version")] });
        }

        var locked = LockFile(SettingsStore.FileName);
        var opening = Task.Run(Open, TestContext.Current.CancellationToken);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        locked.Dispose();
        using var reopened = await opening;
        Assert.Equal(2, reopened.Current.Phones.Count);
    }

    [Fact]
    public void Starts_empty_when_nothing_is_usable_and_can_save_again()
    {
        SaveTwice();
        foreach (var file in Directory.GetFiles(_folder.Path, SettingsStore.FileName + "*"))
        {
            File.WriteAllText(file, "broken");
        }

        using (var store = Open())
        {
            Assert.Empty(store.Current.Phones);
            store.Update(settings => settings with { Phones = [Phone] });
        }

        using var reopened = Open();
        Assert.Single(reopened.Current.Phones);
    }

    [Fact]
    public void Changes_are_not_lost_when_many_arrive_at_once()
    {
        using (var store = Open())
        {
            Parallel.For(0, 200, i => store.Update(settings =>
                settings with { Phones = [.. settings.Phones, new PairedPhone(Fingerprint(i), "x")] }));
        }

        using var reopened = Open();
        Assert.Equal(200, reopened.Current.Phones.Count);
    }

    [Fact]
    public void Log_describes_exceptions_without_their_message()
    {
        var exception = new IOException("Cannot reach 192.0.2.7", new SocketException((int)SocketError.ConnectionRefused));
        _log.Warning("Connection failed", exception);

        var text = File.ReadAllText(_folder.File(Log.FileName));
        Assert.Contains("Connection failed: IOException (0x80131620) < SocketException (ConnectionRefused)", text);
        Assert.DoesNotContain("192.0.2.7", text);
    }

    [Fact]
    public void Log_does_not_grow_without_limit()
    {
        var line = new string('x', 1000);
        for (var i = 0; i < 1200; i++)
        {
            _log.Info(line);
        }

        var files = Directory.GetFiles(_folder.Path, "log*");
        Assert.Equal(2, files.Length);
        Assert.All(files, file => Assert.InRange(new FileInfo(file).Length, 1, 600 * 1024));
    }

    [Fact]
    public void Log_tolerates_a_locked_file()
    {
        _log.Info("first");
        using (File.Open(_folder.File(Log.FileName), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            _log.Info("lost");
        }

        _log.Info("last");
        Assert.Contains("last", File.ReadAllText(_folder.File(Log.FileName)));
    }

    private static string Fingerprint(int number) => $"{number:x64}";

    private SettingsStore Open() => new(_folder.Path, _log);

    private FileStream LockFile(string name) => File.Open(_folder.File(name), FileMode.Open, FileAccess.Read, FileShare.None);

    /// <summary>Leaves the current version and a backup behind, both with the phone.</summary>
    private void SaveTwice()
    {
        for (var i = 0; i < 2; i++)
        {
            using var store = Open();
            store.Update(settings => settings with { Phones = [Phone], Options = new ClientOptions { OnDemand = i == 0 } });
        }
    }
}
