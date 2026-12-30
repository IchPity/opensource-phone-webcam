using System.Windows.Controls.Primitives;
using PhoneWebcam.App.Demo;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests.Demo;

public sealed class DemoWindowTests
{
    [Fact]
    public Task Shows_every_state_and_turns_the_phone() => Wpf.Run(async () =>
    {
        await using var client = new FakeWebcamClient(DemoStates.Live, hasCamera: false);
        var window = new DemoWindow(client);
        window.Show();

        Assert.True(window.States.Items.Count > 30);
        foreach (DemoState state in window.States.Items)
        {
            window.States.SelectedItem = state;
            Assert.Equal(state.State.Connection, client.State.Connection);
            Assert.Equal(state.State.VirtualMicrophone, client.State.VirtualMicrophone);
        }

        window.States.SelectedIndex = 0;
        window.Angle.Value = 180;
        Assert.Equal((Position.Down, 180), (client.State.PhoneStatus!.Position, client.State.PhoneStatus.Angle));

        window.Flat.IsChecked = true;
        window.Flat.RaiseEvent(new(ButtonBase.ClickEvent));
        Assert.Equal(Position.Flat, client.State.PhoneStatus!.Position);
        window.Close();
    });
}
