using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

public enum GuideStep
{
    /// <summary>Get the app on the phone.</summary>
    App,

    /// <summary>Choose between cable and Wi-Fi.</summary>
    Way,
    Cable,
    WiFi,
}

/// <summary>Leads the user from nothing to the first picture.</summary>
public sealed class GuideViewModel : Observable
{
    private readonly MainViewModel _main;
    private readonly IWebcamClient _client;
    private readonly UiThread _ui;
    private readonly Texts _texts;
    private readonly ITimer _clock;
    private GuideStep _step;
    private bool _isOpen;
    private Phone? _phone;
    private Invitation? _invitation;

    public GuideViewModel(MainViewModel main, IWebcamClient client, UiThread ui, Texts texts)
    {
        (_main, _client, _ui, _texts) = (main, client, ui, texts);
        _clock = ui.CreateTimer(CheckInvitation);
        Next = new Command(() => Step = GuideStep.Way);
        ChooseCable = new Command(() => Step = GuideStep.Cable);
        ChooseWiFi = new Command(() => Step = GuideStep.WiFi);
        Connect = new Command(() => main.Connect(_phone!.Id));
    }

    /// <summary>Where people get the Android app.</summary>
    public static string DownloadAddress => MainViewModel.ReleasePage;

    public GuideStep Step
    {
        get => _step;
        set
        {
            Set(ref _step, value);
            NotifyAll();
            KeepInvitation();
        }
    }

    /// <summary>The guide is on the screen.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (Set(ref _isOpen, value))
            {
                KeepInvitation();
            }
        }
    }

    public bool IsApp => Step == GuideStep.App;

    public bool IsWay => Step == GuideStep.Way;

    public bool IsCable => Step == GuideStep.Cable;

    public bool IsWiFi => Step == GuideStep.WiFi;

    public string StepText => _texts.Format("Guide_Step", Step switch { GuideStep.App => 1, GuideStep.Way => 2, _ => 3 }, 3);

    /// <summary>The PC sees a phone on the cable, so USB debugging is on.</summary>
    public bool IsPhoneSeen => _phone is not null;

    public bool IsPhoneAllowed => Route is RouteState.AppNotOn or RouteState.Ready;

    public bool IsPhoneReady => Route == RouteState.Ready;

    public string CableStatus => Route switch
    {
        null => _texts["Guide_Cable_Waiting"],
        RouteState.AppNotOn or RouteState.Ready => _texts.Format($"Guide_Cable_{Route}", Notice.NameOf(_phone!, _texts)),
        _ => _texts[$"Guide_Cable_{Route}"],
    };

    public string? InvitationText => _invitation?.Text;

    public string InvitationValidity => _invitation is null ? "" : (_invitation.ExpiresAt - _ui.Now).TotalMinutes switch
    {
        <= 1 => _texts["Guide_WiFi_ValidOne"],
        var minutes => _texts.Format("Guide_WiFi_Valid", Math.Ceiling(minutes)),
    };

    public Command Next { get; }

    public Command ChooseCable { get; }

    public Command ChooseWiFi { get; }

    public Command Connect { get; }

    private RouteState? Route => _phone?.Routes.First(route => route.Link == Link.Usb).State;

    /// <summary>Goes one step back. False if this was the first one.</summary>
    public bool GoBack()
    {
        if (Step == GuideStep.App)
        {
            return false;
        }

        Step = Step == GuideStep.Way ? GuideStep.App : GuideStep.Way;
        return true;
    }

    public void Update(ClientState state)
    {
        _phone = state.Phones
            .Where(phone => phone.Routes.Any(route => route.Link == Link.Usb))
            .OrderBy(phone => phone.IsPaired)
            .FirstOrDefault();
        _invitation = state.Invitation;
        NotifyAll();
    }

    /// <summary>There is a valid QR code exactly as long as the page with it is open.</summary>
    private void KeepInvitation()
    {
        if (IsOpen && Step == GuideStep.WiFi)
        {
            _client.CreateInvitation();
            _clock.Change(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
        }
        else if (_invitation is not null)
        {
            _client.CancelInvitation();
            _clock.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    private void CheckInvitation()
    {
        if (IsOpen && Step == GuideStep.WiFi && (_invitation is null || _invitation.ExpiresAt <= _ui.Now))
        {
            _client.CreateInvitation();
        }

        Notify(nameof(InvitationValidity));
    }
}
