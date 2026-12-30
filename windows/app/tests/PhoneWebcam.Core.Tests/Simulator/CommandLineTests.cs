using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Simulator;

/// <summary>Scripts depend on these options.</summary>
public sealed class CommandLineTests
{
    [Fact]
    public void Options_reach_the_phone()
    {
        var commandLine = CommandLine.Parse(["--mode", "1920x1080@60", "--port", "0", "--pairing", "ask", "--no-sensor", "--duration", "90"]);

        var settings = commandLine.Phone.Settings;
        Assert.Equal((1920, 1080, 60), (settings.Width, settings.Height, settings.Fps));
        Assert.Equal((0, PairingAnswer.Ask, false), (commandLine.Phone.Port, commandLine.Phone.Pairing, commandLine.Phone.HasSensor));
        Assert.Equal(TimeSpan.FromSeconds(90), commandLine.Duration);
        Assert.False(commandLine.IsTemporary);
    }

    [Fact]
    public void With_a_pc_nothing_is_kept()
    {
        var commandLine = CommandLine.Parse(["--with-pc"]);

        Assert.True(commandLine.HasPc);
        Assert.True(commandLine.IsTemporary);
    }

    [Theory]
    [InlineData("--unknown")]
    [InlineData("--mode")]
    [InlineData("--mode", "1920x1080")]
    [InlineData("--mode", "1920x1080@25")]
    [InlineData("--mode", "1920@1080x30")]
    [InlineData("--port", "70000")]
    [InlineData("--pairing", "maybe")]
    [InlineData("--version-range", "3-2")]
    [InlineData("--duration", "0")]
    public void Mistakes_are_reported(params string[] args) => Assert.Throws<FormatException>(() => CommandLine.Parse(args));
}
