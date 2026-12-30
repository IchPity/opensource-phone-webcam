using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

public enum StationState
{
    Off,
    On,

    /// <summary>The camera of the phone is on.</summary>
    Live,
    Problem,
}

/// <param name="Description">Everything in one sentence, for screen readers.</param>
public sealed record Station(StationState State, string Title, string Detail, string Description);

/// <summary>The way of the picture at a glance: from the phone, over cable or Wi-Fi, to this PC and into other programs.</summary>
/// <param name="Link">How the phone is connected, null if it is not.</param>
/// <param name="IsInUse">A program shows the picture right now.</param>
public sealed record StatusPath(Station Phone, Station Picture, Station Programs, Link? Link, bool IsInUse)
{
    public static StatusPath For(ClientState state, bool hasPicture, bool previewVisible, Texts texts)
    {
        var isConnected = state.Connection.Phase is ConnectionPhase.Connected or ConnectionPhase.Streaming;
        return new(
            ForPhone(state, isConnected, texts),
            ForPicture(state, isConnected, hasPicture, previewVisible, texts),
            ForPrograms(state.VirtualCamera, texts),
            isConnected ? state.Connection.Link : null,
            state.VirtualCamera is { State: VirtualCameraState.Running, Viewers: > 0 });
    }

    private static Station ForPhone(ClientState state, bool isConnected, Texts texts)
    {
        var connection = state.Connection;
        var detail = connection.Phase switch
        {
            ConnectionPhase.Connecting => texts["Path_Connecting"],
            ConnectionPhase.Pairing => texts["Path_Pairing"],
            ConnectionPhase.Reconnecting => texts["Path_Reconnecting"],
            ConnectionPhase.Disconnected => texts["Path_NotConnected"],
            _ => texts[connection.Link == Core.Link.WiFi ? "Path_WiFi" : "Path_Usb"],
        };
        if (isConnected && state.PhoneStatus is { } status)
        {
            detail = texts.Format("Path_Battery", detail, Notice.Percent(status.Battery, texts));
        }

        var phone = Notice.BestPhone(state.Phones);
        var title = connection.Phase == ConnectionPhase.Disconnected || connection.PhoneName is null
            ? phone is null ? texts["Path_NoPhone"] : Notice.NameOf(phone, texts)
            : connection.PhoneName;
        return Create(isConnected ? StationState.On : StationState.Off, title, detail, "Path_Phone", texts);
    }

    private static Station ForPicture(ClientState state, bool isConnected, bool hasPicture, bool previewVisible, Texts texts)
    {
        const string sentence = "Path_Picture";
        if (!isConnected)
        {
            var isOnTheWay = state.Connection.Phase != ConnectionPhase.Disconnected;
            return Create(StationState.Off, texts["Picture_None"],
                texts[isOnTheWay ? "Picture_None_DetailWaiting" : "Picture_None_Detail"], sentence, texts);
        }

        if (state.PhoneStatus?.Problem is { } problem)
        {
            return Create(StationState.Problem, texts["Picture_None"], texts[$"Picture_{problem}"], sentence, texts);
        }

        if (state.Connection.Phase == ConnectionPhase.Streaming && (hasPicture || !previewVisible))
        {
            var mode = state.Settings is { } settings
                ? texts.Format("Picture_Mode", Quality.NameOf(settings.Width, settings.Height), settings.Fps)
                : "";
            return Create(StationState.Live, texts["Picture_Live"], mode, sentence, texts);
        }

        return previewVisible
            ? Create(StationState.On, texts["Picture_Starting"], texts["Picture_Starting_Detail"], sentence, texts)
            : Create(StationState.On, texts["Picture_Ready"], texts["Picture_Ready_Detail"], sentence, texts);
    }

    private static Station ForPrograms(VirtualCameraStatus camera, Texts texts)
    {
        const string sentence = "Path_Programs";
        if (camera.State != VirtualCameraState.Running)
        {
            var state = camera.State == VirtualCameraState.Stopped ? StationState.Off : StationState.Problem;
            return Create(state, texts[$"Programs_{camera.State}"], texts[$"Programs_{camera.State}_Detail"], sentence, texts);
        }

        return camera.Viewers switch
        {
            0 => Create(StationState.Off, texts["Programs_None"], texts["Programs_UsesCamera"], sentence, texts),
            1 => Create(StationState.On, texts["Programs_One"], texts["Programs_UsesCamera"], sentence, texts),
            _ => Create(StationState.On, texts.Format("Programs_Many", camera.Viewers), texts["Programs_UseCamera"], sentence, texts),
        };
    }

    private static Station Create(StationState state, string title, string detail, string sentence, Texts texts) =>
        new(state, title, detail, texts.Format(sentence, title, detail));
}
