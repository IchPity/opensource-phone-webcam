using PhoneWebcam.App.Demo;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests.ViewModels;

public sealed class PairingTests
{
    private readonly TestApp _app = new(DemoStates.PairingOverWiFi);

    private PairingViewModel Question => _app.Model.Pairing;

    [Fact]
    public void Confirming_the_number_pairs_the_phone()
    {
        Assert.Equal("048 213", Question.Code);
        Assert.Equal("Number to compare: 0 4 8 2 1 3", Question.SpokenCode);
        Assert.Equal("Does Pixel 8 show the same number?", Question.Title);
        Read();

        Question.Confirm.Execute(null);

        Assert.Equal(ConnectionPhase.Streaming, _app.Phase);
        Assert.False(Question.IsOpen);
    }

    [Fact]
    public void Rejecting_the_number_does_not_pair()
    {
        Read();

        Question.Reject.Execute(null);

        Assert.Equal(ConnectionProblem.PairingRejected, _app.Client.State.Connection.Problem);
        Assert.False(Question.IsOpen);
    }

    [Fact]
    public void Click_in_the_moment_the_question_appears_does_not_count()
    {
        Assert.False(Question.CanAnswer);
        Question.Confirm.Execute(null);
        Question.Reject.Execute(null);

        Assert.Equal(ConnectionPhase.Pairing, _app.Phase);
    }

    [Fact]
    public void Click_aimed_at_the_number_before_does_not_count_for_a_new_one()
    {
        Read();
        ShowOtherCode("555000");

        Question.Confirm.Execute(null);
        Question.Reject.Execute(null);

        Assert.Equal(ConnectionPhase.Pairing, _app.Phase);
        Assert.True(Question.IsNewCode);
        Assert.Equal("555 000", Question.Code);

        Read();
        Assert.True(Question.IsNewCode);
        Question.Confirm.Execute(null);

        Assert.Equal(ConnectionPhase.Streaming, _app.Phase);
    }

    [Fact]
    public void Every_new_number_gets_its_own_time_to_read()
    {
        _app.Time.Advance(PairingViewModel.ReadingTime / 2);
        ShowOtherCode("555000");

        _app.Time.Advance(PairingViewModel.ReadingTime / 2);

        Assert.False(Question.CanAnswer);
        _app.Time.Advance(PairingViewModel.ReadingTime / 2);
        Assert.True(Question.CanAnswer);
    }

    [Fact]
    public void Other_news_from_the_client_do_not_make_the_number_a_new_one()
    {
        Read();

        _app.Client.Show(_app.Client.State with { Adb = AdbState.Failed });

        Assert.True(Question.CanAnswer);
        Assert.False(Question.IsNewCode);
    }

    [Fact]
    public void With_a_cable_the_phone_decides_and_the_pc_can_only_cancel()
    {
        _app.Client.Show(DemoStates.PairingByCable);
        Read();

        Assert.False(Question.AsksHere);
        Assert.Equal("Cancel", Question.RejectText);
        Question.Confirm.Execute(null);
        Assert.Equal(ConnectionPhase.Pairing, _app.Phase);

        Question.Reject.Execute(null);
        Assert.Equal(ConnectionPhase.Disconnected, _app.Phase);
    }

    private void Read() => _app.Time.Advance(PairingViewModel.ReadingTime);

    private void ShowOtherCode(string code) => _app.Client.Show(_app.Client.State with
    {
        Pairing = _app.Client.State.Pairing! with { Code = code },
    });
}
