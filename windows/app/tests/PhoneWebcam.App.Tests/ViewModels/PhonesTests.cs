using PhoneWebcam.App.Demo;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests.ViewModels;

public sealed class PhonesTests
{
    private static readonly Phone Other = new("ffffffffffffffff", "Galaxy", "Samsung S24", false, [DemoStates.Ready(Link.WiFi)]);

    private readonly TestApp _app = new(DemoStates.WithRoute(RouteState.Ready));

    private PhonesViewModel Phones => _app.Model.Phones;

    [Fact]
    public void Connects_and_disconnects()
    {
        var phone = Phones.Items[0];
        Assert.Equal("Ready, by cable", phone.Status);
        Assert.True(phone.CanConnect);

        phone.Connect.Execute(null);
        Assert.True(phone.IsBusy);
        Assert.Equal(Page.Camera, _app.Model.Page);

        _app.Time.Advance(FakeWebcamClient.ConnectTime);
        Assert.Equal("Connected by cable", phone.Status);
        Assert.Equal((true, false, false), (phone.IsConnected, phone.IsBusy, phone.CanConnect));

        phone.Disconnect.Execute(null);
        Assert.True(phone.CanConnect);
    }

    [Theory]
    [InlineData(RouteState.Unauthorized)]
    [InlineData(RouteState.Offline)]
    [InlineData(RouteState.AppNotOn)]
    public void Phone_that_needs_a_hand_says_so_instead_of_offering_to_connect(RouteState state)
    {
        _app.Client.Show(DemoStates.WithRoute(state));

        var phone = Assert.Single(Phones.Items);
        Assert.True(phone.NeedsAttention);
        Assert.False(phone.CanConnect);
        Assert.DoesNotContain("Route_", phone.Status);
    }

    [Fact]
    public void Forgets_a_phone_only_after_a_question()
    {
        var phone = Phones.Items[0];

        phone.AskToForget.Execute(null);
        Assert.True(phone.IsAskingToForget);
        Assert.Contains("Pixel 8", phone.ForgetQuestion);
        phone.KeepPhone.Execute(null);
        Assert.False(phone.IsAskingToForget);
        Assert.Single(_app.Client.State.Phones);

        phone.AskToForget.Execute(null);
        phone.Forget.Execute(null);
        Assert.True(Phones.IsEmpty);
    }

    [Fact]
    public void Rows_stay_the_same_while_phones_come_and_go()
    {
        var first = Phones.Items[0];
        var phone = _app.Client.State.Phones[0];

        _app.Client.Show(_app.Client.State with { Phones = [Other, phone] });
        Assert.Same(first, Phones.Items[1]);
        Assert.True(Phones.Items[0].IsNew);

        _app.Client.Show(_app.Client.State with { Phones = [phone with { Routes = [] }] });
        Assert.Same(first, Assert.Single(Phones.Items));
        Assert.StartsWith("Out of reach", first.Status);
        Assert.False(first.CanConnect);
    }

    [Fact]
    public void Wrong_address_is_pointed_out_until_it_is_changed()
    {
        Phones.Address = "my phone";
        Phones.ConnectToAddress.Execute(null);
        Assert.True(Phones.IsAddressWrong);
        Assert.Equal(ConnectionPhase.Disconnected, _app.Phase);

        Phones.Address = " 192.168.0.23:47653 ";
        Assert.False(Phones.IsAddressWrong);
        Phones.ConnectToAddress.Execute(null);
        Assert.Equal(ConnectionPhase.Connecting, _app.Phase);
    }
}
