using PhoneWebcam.App.Demo;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests.ViewModels;

public sealed class GuideTests
{
    private readonly TestApp _app = new(DemoStates.FirstStart);

    private GuideViewModel Guide => _app.Model.Guide;

    [Fact]
    public async Task Greets_new_users_but_nobody_with_a_paired_phone()
    {
        await _app.Model.StartAsync();
        Assert.Equal((Page.Guide, GuideStep.App), (_app.Model.Page, Guide.Step));

        var known = new TestApp(DemoStates.Waiting);
        await known.Model.StartAsync();
        Assert.Equal(Page.Camera, known.Model.Page);
    }

    [Fact]
    public void Goes_back_step_by_step()
    {
        _app.Model.AddPhone.Execute(null);
        Guide.Next.Execute(null);
        Guide.ChooseCable.Execute(null);
        Assert.Equal("Step 3 of 3", Guide.StepText);

        _app.Model.Back.Execute(null);
        Assert.Equal(GuideStep.Way, Guide.Step);
        _app.Model.Back.Execute(null);
        Assert.Equal(GuideStep.App, Guide.Step);
        _app.Model.Back.Execute(null);
        Assert.Equal(Page.Camera, _app.Model.Page);
    }

    [Fact]
    public void Cable_page_follows_what_the_user_does_on_the_phone()
    {
        _app.Model.AddPhone.Execute(null);
        Guide.ChooseCable.Execute(null);
        Assert.Equal((false, false, false), (Guide.IsPhoneSeen, Guide.IsPhoneAllowed, Guide.IsPhoneReady));

        _app.Client.Show(DemoStates.WithRoute(RouteState.Unauthorized, isPaired: false));
        Assert.Equal((true, false, false), (Guide.IsPhoneSeen, Guide.IsPhoneAllowed, Guide.IsPhoneReady));

        _app.Client.Show(DemoStates.WithRoute(RouteState.AppNotOn, isPaired: false));
        Assert.Equal((true, true, false), (Guide.IsPhoneSeen, Guide.IsPhoneAllowed, Guide.IsPhoneReady));

        _app.Client.Show(DemoStates.WithRoute(RouteState.Ready, isPaired: false));
        Assert.Equal((true, true, true), (Guide.IsPhoneSeen, Guide.IsPhoneAllowed, Guide.IsPhoneReady));
        Assert.Equal("Pixel 8 is ready.", Guide.CableStatus);

        Guide.Connect.Execute(null);
        _app.Time.Advance(FakeWebcamClient.ConnectTime);
        Assert.Equal(ConnectionPhase.Pairing, _app.Phase);
    }

    [Fact]
    public void QR_code_is_only_valid_while_it_is_on_the_screen()
    {
        _app.Model.AddPhone.Execute(null);
        Assert.Null(Guide.InvitationText);

        Guide.ChooseWiFi.Execute(null);
        Assert.StartsWith("phonewebcam://pair", Guide.InvitationText);

        _app.Model.Back.Execute(null);
        Assert.Null(_app.Client.State.Invitation);

        Guide.ChooseWiFi.Execute(null);
        _app.Model.ShowSettings.Execute(null);
        Assert.Null(_app.Client.State.Invitation);
    }

    [Fact]
    public void QR_code_says_how_long_it_is_valid_and_is_renewed_in_time()
    {
        _app.Model.AddPhone.Execute(null);
        Guide.ChooseWiFi.Execute(null);
        Assert.Equal("Valid for 5 minutes", Guide.InvitationValidity);

        Pass(TimeSpan.FromMinutes(4.5));
        Assert.Equal("Valid for 1 minute", Guide.InvitationValidity);

        Pass(TimeSpan.FromMinutes(1));
        Assert.Equal("Valid for 5 minutes", Guide.InvitationValidity);
    }

    [Fact]
    public void Closes_once_the_phone_is_connected()
    {
        _app.Model.AddPhone.Execute(null);

        _app.Client.Show(DemoStates.Live);

        Assert.Equal(Page.Camera, _app.Model.Page);
    }

    private void Pass(TimeSpan time)
    {
        for (var passed = TimeSpan.Zero; passed < time; passed += TimeSpan.FromSeconds(5))
        {
            _app.Time.Advance(TimeSpan.FromSeconds(5));
        }
    }
}
