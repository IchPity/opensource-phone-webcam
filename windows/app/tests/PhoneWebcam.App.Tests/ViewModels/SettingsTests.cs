using System.IO;
using PhoneWebcam.App.Demo;
using PhoneWebcam.App.Platform;
using PhoneWebcam.App.ViewModels;

namespace PhoneWebcam.App.Tests.ViewModels;

public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("PhoneWebcam.App.Tests-").FullName;
    private readonly TestApp _app = new(DemoStates.Live);

    private SettingsViewModel Settings => _app.Model.Settings;

    private string File => Path.Combine(_folder, "ui.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Language_changes_at_once()
    {
        Settings.Languages.Items.Single(item => item.Name == "Deutsch").IsSelected = true;

        Assert.Equal("de", _app.Store.Current.Language);
        Assert.Equal("Handy: Pixel 8, Per Kabel, Akku 81 %", _app.Model.Path.Phone.Description.Replace('\u00a0', ' '));

        Settings.Languages.Items[0].IsSelected = true;
        Assert.Null(_app.Store.Current.Language);
    }

    [Fact]
    public void Switches_reach_Windows_and_the_client()
    {
        Assert.False(Settings.StartsWithWindows);

        Settings.StartsWithWindows = true;
        Settings.ConnectsAutomatically = !Settings.ConnectsAutomatically;
        Settings.WorksOnDemand = !Settings.WorksOnDemand;

        Assert.True(_app.Desktop.StartsWithWindows);
        var normal = new Core.ClientOptions();
        Assert.Equal(!normal.ConnectAutomatically, _app.Client.State.Options.ConnectAutomatically);
        Assert.Equal(!normal.OnDemand, _app.Client.State.Options.OnDemand);
    }

    [Fact]
    public void Are_still_there_after_a_restart()
    {
        var settings = new UserSettings { Language = "de", KeepRunning = true, Window = new WindowPlacement(10, 20, 900, 600, 1.25, false) };
        new SettingsStore(File).Change(_ => settings);

        Assert.Equal(settings, new SettingsStore(File).Current);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{ \"Language\": 7 }")]
    [InlineData("{ \"Language\": \"de\"")]
    public void Damaged_file_leads_to_a_fresh_start(string content)
    {
        System.IO.File.WriteAllText(File, content);

        var store = new SettingsStore(File);
        Assert.Equal(new UserSettings(), store.Current);

        store.Change(settings => settings with { Language = "en" });
        Assert.Equal("en", new SettingsStore(File).Current.Language);
    }
}
