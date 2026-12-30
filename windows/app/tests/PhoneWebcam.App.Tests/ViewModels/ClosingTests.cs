using PhoneWebcam.App.Demo;

namespace PhoneWebcam.App.Tests.ViewModels;

public sealed class ClosingTests
{
    private readonly TestApp _app = new(DemoStates.Live);

    [Fact]
    public void Asks_the_first_time()
    {
        _app.Model.Closing.Close();

        Assert.True(_app.Model.Closing.IsOpen);
        Assert.True(_app.Desktop.IsWindowVisible);
        Assert.False(_app.Desktop.HasExited);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Does_what_the_user_says_and_remembers_it(bool keepRunning)
    {
        Close(keepRunning);

        Assert.False(_app.Model.Closing.IsOpen);
        Assert.Equal(keepRunning, _app.Store.Current.KeepRunning);
        AssertClosed(keepRunning);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Does_not_ask_again_when_the_answer_is_known(bool keepRunning)
    {
        var answer = _app.Texts[keepRunning ? "Settings_Close_Keep" : "Settings_Close_Exit"];
        _app.Model.Settings.CloseActions.Items.Single(choice => choice.Name == answer).IsSelected = true;

        _app.Model.Closing.Close();

        Assert.False(_app.Model.Closing.IsOpen);
        AssertClosed(keepRunning);
    }

    [Fact]
    public void Asks_again_if_the_answer_was_only_for_once()
    {
        _app.Model.Closing.IsRemembered = false;
        Close(keepRunning: true);
        _app.Desktop.ShowWindow();

        _app.Model.Closing.Close();

        Assert.Null(_app.Store.Current.KeepRunning);
        Assert.True(_app.Model.Closing.IsOpen);
    }

    [Fact]
    public void Cancel_changes_nothing()
    {
        _app.Model.Closing.Close();

        _app.Model.Closing.Cancel.Execute(null);

        Assert.False(_app.Model.Closing.IsOpen);
        Assert.True(_app.Desktop.IsWindowVisible);
        Assert.False(_app.Desktop.HasExited);
        Assert.Null(_app.Store.Current.KeepRunning);
    }

    private void Close(bool keepRunning)
    {
        _app.Model.Closing.Close();
        (keepRunning ? _app.Model.Closing.Keep : _app.Model.Closing.Exit).Execute(null);
    }

    private void AssertClosed(bool keepRunning)
    {
        Assert.Equal(!keepRunning, _app.Desktop.HasExited);
        Assert.Equal(!keepRunning, _app.Desktop.IsWindowVisible);
    }
}
