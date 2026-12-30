using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

public enum NoticeKind
{
    /// <summary>Waits for the user, nothing is wrong.</summary>
    Waiting,

    /// <summary>The program is working on it.</summary>
    Busy,
    Warning,
    Error,
}

/// <summary>What a button in the user interface does.</summary>
public enum UserAction
{
    Connect,
    Retry,
    Disconnect,
    ShowPhones,
    ShowGuide,
    ShowCableGuide,
    LowerQuality,
    GetInstaller,
    OpenCameraPrivacy,
}

public sealed record NoticeButton(string Label, UserAction Action);

/// <summary>Says what is going on and what to do about it.</summary>
/// <param name="Button">The best next step.</param>
/// <param name="SecondButton">Another way, which does not stand out.</param>
public sealed record Notice(NoticeKind Kind, string Title, string Text = "", NoticeButton? Button = null, NoticeButton? SecondButton = null)
{
    /// <summary>What stands in place of the picture, or null if there is a picture.</summary>
    public static Notice? ForStage(ClientState state, bool hasPicture, Texts texts)
    {
        var connection = state.Connection;
        var name = NameOf(connection, texts);
        var cancel = new NoticeButton(texts["Cancel"], UserAction.Disconnect);
        return connection.Phase switch
        {
            ConnectionPhase.Connecting => new(
                NoticeKind.Busy,
                name is null ? texts["Stage_Connecting_TitleAddress"] : texts.Format("Stage_Connecting_Title", name),
                SecondButton: cancel),
            ConnectionPhase.Pairing => new(
                NoticeKind.Busy,
                name is null ? texts["Path_Pairing"] : texts.Format("Stage_Pairing_Title", name),
                texts["Stage_Pairing_Text"],
                SecondButton: cancel),
            ConnectionPhase.Reconnecting => new(
                NoticeKind.Busy,
                texts["Stage_Reconnecting_Title"],
                texts[connection.Link == Link.WiFi ? "Stage_Reconnecting_TextWiFi" : "Stage_Reconnecting_TextUsb"],
                SecondButton: cancel),
            ConnectionPhase.Connected or ConnectionPhase.Streaming when state.PhoneStatus?.Problem is { } problem => For(problem, state, texts),
            ConnectionPhase.Connected or ConnectionPhase.Streaming => hasPicture ? null : new(NoticeKind.Busy, texts["Stage_Starting_Title"]),
            _ => connection.Problem is { } problem ? For(problem, texts) : ForWaiting(state, texts),
        };
    }

    /// <summary>A problem next to the picture, for the bar above it.</summary>
    public static Notice? ForBar(ClientState state, Texts texts)
    {
        switch (state.VirtualCamera.State)
        {
            case VirtualCameraState.NotInstalled:
                return new(NoticeKind.Warning, texts["Camera_NotInstalled_Title"], texts["Camera_NotInstalled_Text"],
                    new(texts["Camera_NotInstalled_Button"], UserAction.GetInstaller));
            case VirtualCameraState.Unsupported:
                return new(NoticeKind.Warning, texts["Camera_Unsupported_Title"], texts["Camera_Unsupported_Text"]);
            case VirtualCameraState.NotAllowed:
                return new(NoticeKind.Warning, texts["Camera_NotAllowed_Title"], texts["Camera_NotAllowed_Text"],
                    new(texts["Camera_NotAllowed_Button"], UserAction.OpenCameraPrivacy));
            case VirtualCameraState.Failed:
                return new(NoticeKind.Error, texts["Camera_Failed_Title"], texts["Camera_Failed_Text"]);
        }

        if (state.PhoneStatus is { Thermal: Thermal.Hot, Problem: null })
        {
            return new(NoticeKind.Warning, texts["Hot_Title"], texts["Hot_Text"], LowerQualityButton(state, texts));
        }

        if (state.PhoneStatus is { Battery: <= 15, Charging: false } status)
        {
            return new(NoticeKind.Warning, texts["BatteryLow_Title"], texts.Format("BatteryLow_Text", Percent(status.Battery, texts)));
        }

        return null;
    }

    public static string Percent(int percent, Texts texts) => (percent / 100.0).ToString("P0", texts.Culture);

    private static Notice For(StreamProblem problem, ClientState state, Texts texts)
    {
        var lowerQuality = problem == StreamProblem.EncoderFailed ? LowerQualityButton(state, texts) : null;
        var text = problem == StreamProblem.EncoderFailed && lowerQuality is null
            ? texts["Stream_EncoderFailed_TextLowest"]
            : texts[$"Stream_{problem}_Text"];
        return new(NoticeKind.Warning, texts[$"Stream_{problem}_Title"], text, lowerQuality);
    }

    private static Notice For(ConnectionProblem problem, Texts texts)
    {
        var button = problem switch
        {
            ConnectionProblem.PhoneAppTooOld => new NoticeButton(texts["ShowDownload"], UserAction.ShowGuide),
            ConnectionProblem.ThisAppTooOld => new(texts["GetNewVersion"], UserAction.GetInstaller),
            ConnectionProblem.Unpaired or ConnectionProblem.PairingRejected or ConnectionProblem.PairingTimedOut
                or ConnectionProblem.PairingFailed => new(texts["PairAgain"], UserAction.Retry),
            ConnectionProblem.LinkLost or ConnectionProblem.SwitchedOff
                or ConnectionProblem.DisconnectedByPhone => new(texts["Reconnect"], UserAction.Retry),
            _ => new(texts["Retry"], UserAction.Retry),
        };
        var kind = problem is ConnectionProblem.DisconnectedByPhone or ConnectionProblem.SwitchedOff
            ? NoticeKind.Waiting
            : NoticeKind.Warning;
        return new(kind, texts[$"Problem_{problem}_Title"], texts[$"Problem_{problem}_Text"], button,
            new(texts["Wait_Away_Button"], UserAction.ShowPhones));
    }

    private static Notice ForWaiting(ClientState state, Texts texts)
    {
        var otherPhone = new NoticeButton(texts["Wait_Away_Button"], UserAction.ShowPhones);
        if (BestPhone(state.Phones) is not { } phone)
        {
            return new(NoticeKind.Waiting, texts["Wait_None_Title"], texts["Wait_None_Text"],
                new(texts["Wait_None_Button"], UserAction.ShowGuide));
        }

        var name = NameOf(phone, texts);
        switch (phone.Routes.FirstOrDefault()?.State)
        {
            case RouteState.Ready when phone.IsPaired:
                return new(NoticeKind.Waiting, texts.Format("Wait_Ready_Title", name), texts["Wait_Ready_Text"],
                    new(texts["Connect"], UserAction.Connect), otherPhone);
            case RouteState.Ready:
                return new(NoticeKind.Waiting, texts.Format("Wait_New_Title", name), texts["Wait_New_Text"],
                    new(texts["Pair"], UserAction.Connect), otherPhone);
            case { } route:
                return new(NoticeKind.Waiting, texts[$"Route_{route}_Title"], texts.Format($"Route_{route}_Text", name),
                    SecondButton: otherPhone);
            case null when state.Adb is AdbState.Missing or AdbState.Failed:
                return new(NoticeKind.Waiting, texts.Format("Wait_Away_Title", name), texts["Wait_Away_TextWiFi"],
                    new(texts["Wait_Cable_Button"], UserAction.ShowCableGuide), otherPhone);
            default:
                return new(NoticeKind.Waiting, texts.Format("Wait_Away_Title", name), texts["Wait_Away_Text"],
                    SecondButton: otherPhone);
        }
    }

    /// <summary>The phone that is closest to a picture: plugged in or reachable first, then paired.</summary>
    public static Phone? BestPhone(IReadOnlyList<Phone> phones) => phones
        .OrderBy(phone => phone.Routes.Count == 0 ? int.MaxValue : (int)phone.Routes[0].State)
        .ThenByDescending(phone => phone.IsPaired)
        .FirstOrDefault();

    public static string NameOf(Phone phone, Texts texts) =>
        string.IsNullOrWhiteSpace(phone.Name) ? texts["Phone_Unnamed"] : phone.Name;

    private static string? NameOf(Connection connection, Texts texts) => connection.PhoneName switch
    {
        null => null,
        "" => texts["Phone_Unnamed"],
        var name => name,
    };

    private static NoticeButton? LowerQualityButton(ClientState state, Texts texts) =>
        state.Settings is { } settings && (settings.Height > 720 || settings.Fps > 30)
            ? new(texts["LowerQuality"], UserAction.LowerQuality)
            : null;
}
