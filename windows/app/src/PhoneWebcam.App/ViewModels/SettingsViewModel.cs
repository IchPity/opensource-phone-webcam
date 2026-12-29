using System.Reflection;
using PhoneWebcam.App.Platform;
using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

/// <summary>The settings of the program itself.</summary>
public sealed class SettingsViewModel : Observable
{
    private readonly IWebcamClient _client;
    private readonly SettingsStore _store;
    private readonly IDesktop _desktop;
    private readonly Texts _texts;

    public SettingsViewModel(IWebcamClient client, SettingsStore store, IDesktop desktop, Texts texts)
    {
        (_client, _store, _desktop, _texts) = (client, store, desktop, texts);
        Languages = new(language =>
        {
            store.Change(settings => settings with { Language = language == "" ? null : language });
            texts.Choose(store.Current.Language);
        });
        CloseActions = new(action =>
        {
            store.Change(settings => settings with { KeepRunning = action switch { "Keep" => true, "Exit" => false, _ => null } });
            Refresh();
        });
        OpenSource = new Command(() => desktop.Open("https://github.com/IchPity/opensource-phone-webcam"));
        OpenFiles = new Command(() => desktop.Open(SettingsStore.Folder));
        Refresh();
    }

    public ChoiceList<string> Languages { get; }

    public ChoiceList<string> CloseActions { get; }

    public bool StartsWithWindows
    {
        get => _desktop.StartsWithWindows;
        set
        {
            _desktop.StartsWithWindows = value;
            Notify();
        }
    }

    public bool ConnectsAutomatically
    {
        get => _client.State.Options.ConnectAutomatically;
        set => _client.ChangeOptions(_client.State.Options with { ConnectAutomatically = value });
    }

    public bool UsesCameraOnDemand
    {
        get => _client.State.Options.CameraOnDemand;
        set => _client.ChangeOptions(_client.State.Options with { CameraOnDemand = value });
    }

    public string Version => _texts.Format("Settings_Version",
        typeof(SettingsViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0]);

    public Command OpenSource { get; }

    public Command OpenFiles { get; }

    public void Refresh()
    {
        Languages.Offer(
        [
            ("", _texts["Settings_Language_System"], ""),
            ("de", _texts["Settings_Language_German"], ""),
            ("en", _texts["Settings_Language_English"], ""),
        ]);
        Languages.Select(_store.Current.Language ?? "");
        CloseActions.Offer(new[] { "Ask", "Keep", "Exit" }.Select(action => (action, _texts[$"Settings_Close_{action}"], "")));
        CloseActions.Select(_store.Current.KeepRunning switch { null => "Ask", true => "Keep", false => "Exit" });
        NotifyAll();
    }
}
