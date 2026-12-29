using PhoneWebcam.Core.Protocol;

namespace PhoneWebcam.Core.Tests.Protocol;

public class ForeignTextTests
{
    [Theory]
    [InlineData("Pixel 8", "Pixel 8")]
    [InlineData("  Büro 电脑 👋 ", "Büro 电脑 👋")]
    [InlineData("a\r\nb\tc\0d\u001b[31m", "abcd[31m")]
    [InlineData("safe\u202Egnp.exe", "safegnp.exe")]
    [InlineData("a\u2028b\u200Bc", "abc")]
    [InlineData("half a pair \ud83d", "half a pair")]
    [InlineData("\u0007\u0007", "")]
    [InlineData(null, "")]
    public void Keeps_only_what_can_be_shown(string? text, string expected) =>
        Assert.Equal(expected, ForeignText.Clean(text));

    [Fact]
    public void Shortens_long_text_without_cutting_a_character_in_half()
    {
        Assert.Equal(new string('x', 64), ForeignText.Clean(new string('x', 1000)));
        Assert.Equal(new string('x', 63), ForeignText.Clean(new string('x', 63) + "👋👋"));
    }
}
