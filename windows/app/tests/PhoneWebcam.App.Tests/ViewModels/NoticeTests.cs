using PhoneWebcam.App.Demo;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests.ViewModels;

/// <summary>What the user reads in every state, and whether the button next to it helps.</summary>
public sealed class NoticeTests
{
    private readonly TestApp _app = new(DemoStates.Live);

    private Notice Stage => _app.Model.Stage ?? throw new InvalidOperationException("The picture is running");

    public static TheoryData<ConnectionProblem> ConnectionProblems => [.. Enum.GetValues<ConnectionProblem>()];

    public static TheoryData<StreamProblem> StreamProblems => [.. Enum.GetValues<StreamProblem>()];

    public static TheoryData<RouteState> RouteStates => [.. Enum.GetValues<RouteState>()];

    [Theory]
    [MemberData(nameof(ConnectionProblems))]
    public void Every_problem_with_the_connection_is_explained_and_has_a_way_out(ConnectionProblem problem)
    {
        _app.Client.Show(DemoStates.With(problem));

        AssertIsExplained(Stage);
        Press(Stage.Button);
        Assert.True(_app.Phase == ConnectionPhase.Connecting || _app.Model.Page == Page.Guide || _app.Desktop.Opened.Count == 1);
    }

    [Theory]
    [MemberData(nameof(StreamProblems))]
    public void Every_problem_with_the_picture_is_explained(StreamProblem problem)
    {
        _app.Client.Show(DemoStates.With(problem));

        AssertIsExplained(Stage);
        Assert.Equal(StationState.Problem, _app.Model.Path.Picture.State);
        Assert.Equal(StationState.On, _app.Model.Path.Phone.State);
    }

    [Theory]
    [MemberData(nameof(RouteStates))]
    public void Every_state_of_a_phone_says_what_to_do_next(RouteState state)
    {
        _app.Client.Show(DemoStates.WithRoute(state));

        AssertIsExplained(Stage);
        if (state == RouteState.Ready)
        {
            Press(Stage.Button);
            Assert.Equal(ConnectionPhase.Connecting, _app.Phase);
        }
    }

    [Fact]
    public void Quality_the_phone_cannot_deliver_can_be_lowered()
    {
        var tooHigh = DemoStates.With(StreamProblem.EncoderFailed);
        _app.Client.Show(tooHigh with { Settings = DemoStates.Settings with { Width = 1920, Height = 1080, Fps = 60 } });

        Press(Stage.Button);
        _app.Time.Advance(FakeWebcamClient.AnswerTime);

        Assert.Equal((720, 30), (_app.Client.State.Settings!.Height, _app.Client.State.Settings.Fps));
        Assert.Null(Stage.Button);
    }

    [Theory]
    [InlineData(VirtualCameraState.NotInstalled, MainViewModel.ReleasePage)]
    [InlineData(VirtualCameraState.NotAllowed, "ms-settings:privacy-webcam")]
    [InlineData(VirtualCameraState.Failed, null)]
    [InlineData(VirtualCameraState.Unsupported, null)]
    public void Every_problem_with_the_webcam_in_Windows_is_explained_next_to_the_picture(VirtualCameraState state, string? opens)
    {
        _app.Client.Show(DemoStates.With(state));

        AssertIsExplained(_app.Model.Bar);
        Assert.Equal(StationState.Problem, _app.Model.Path.Programs.State);
        if (opens is not null)
        {
            Press(_app.Model.Bar!.Button);
            Assert.Equal([opens], _app.Desktop.Opened);
        }
    }

    [Theory]
    [InlineData(VirtualCameraState.Running)]
    [InlineData(VirtualCameraState.Stopped)]
    public void Webcam_that_works_or_starts_needs_no_words(VirtualCameraState state)
    {
        _app.Client.Show(DemoStates.With(state));

        Assert.Null(_app.Model.Bar);
    }

    [Fact]
    public void Warns_about_heat_and_an_empty_battery()
    {
        _app.Client.Show(DemoStates.Live with { PhoneStatus = DemoStates.Status with { Thermal = Thermal.Hot } });
        AssertIsExplained(_app.Model.Bar);

        _app.Client.Show(DemoStates.Live with { PhoneStatus = DemoStates.Status with { Charging = false, Battery = 15 } });
        Assert.Contains("15", _app.Model.Bar!.Text);

        _app.Client.Show(DemoStates.Live with { PhoneStatus = DemoStates.Status with { Charging = true, Battery = 15 } });
        Assert.Null(_app.Model.Bar);
    }

    [Fact]
    public void Missing_adb_leads_to_the_cable_only_if_nothing_else_works()
    {
        _app.Client.Show(DemoStates.AdbMissing);
        Press(Stage.Button);
        Assert.Equal((Page.Guide, GuideStep.Cable), (_app.Model.Page, _app.Model.Guide.Step));

        _app.Client.Show(DemoStates.WithRoute(RouteState.Ready) with { Adb = AdbState.Missing });
        Assert.Equal(UserAction.Connect, Stage.Button!.Action);
    }

    [Theory]
    [InlineData(ConnectionPhase.Connecting)]
    [InlineData(ConnectionPhase.Pairing)]
    [InlineData(ConnectionPhase.Reconnecting)]
    public void Waiting_can_be_cancelled(ConnectionPhase phase)
    {
        _app.Client.Show(DemoStates.Waiting with { Connection = DemoStates.Live.Connection with { Phase = phase } });
        Assert.Equal(NoticeKind.Busy, Stage.Kind);

        Press(Stage.SecondButton);

        Assert.Equal(ConnectionPhase.Disconnected, _app.Phase);
    }

    [Fact]
    public void Retry_uses_the_address_that_was_typed_in()
    {
        Assert.True(_app.Model.ConnectToAddress("192.168.0.23:47653"));
        _app.Time.Advance(FakeWebcamClient.ConnectTime);
        Assert.Equal(ConnectionProblem.Unreachable, _app.Client.State.Connection.Problem);

        Press(Stage.Button);

        Assert.Equal(ConnectionPhase.Connecting, _app.Phase);
    }

    [Fact]
    public void Old_picture_does_not_count_as_live()
    {
        Assert.Equal(StationState.On, _app.Model.Path.Picture.State);
        Assert.NotNull(_app.Model.Stage);

        _app.Model.OnPictureShown();
        Assert.Null(_app.Model.Stage);
        Assert.Equal(StationState.Live, _app.Model.Path.Picture.State);

        _app.Client.Show(DemoStates.Reconnecting);
        _app.Client.Show(DemoStates.Live);
        Assert.NotNull(_app.Model.Stage);
    }

    /// <summary>A key without a text would show up as itself.</summary>
    private static void AssertIsExplained(Notice? notice)
    {
        Assert.NotNull(notice);
        Assert.All([notice.Title, notice.Text], text => Assert.Matches("^[A-Z0-9].+ .+[.?!]?$", text));
        Assert.DoesNotContain("_", notice.Title + notice.Text + notice.Button?.Label + notice.SecondButton?.Label);
    }

    private void Press(NoticeButton? button)
    {
        Assert.NotNull(button);
        _app.Model.Do.Execute(button.Action);
    }
}
