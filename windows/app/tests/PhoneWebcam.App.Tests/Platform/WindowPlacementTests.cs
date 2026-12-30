using System.Drawing;
using PhoneWebcam.App.Platform;

namespace PhoneWebcam.App.Tests.Platform;

public sealed class WindowPlacementTests
{
    private static readonly Rectangle Screen = new(0, 0, 1920, 1040);

    [Fact]
    public void Stays_where_it_was() =>
        Assert.Equal(new Rectangle(100, 50, 1400, 865), Placed(100, 50, 1400, 865).FitInto(Screen, 1.25));

    [Fact]
    public void Comes_back_from_a_screen_that_is_gone() =>
        Assert.Equal(new Rectangle(520, 175, 1400, 865), Placed(2400, 700, 1400, 865).FitInto(Screen, 1.25));

    [Fact]
    public void Shrinks_to_a_smaller_screen() =>
        Assert.Equal(new Rectangle(-1280, 0, 1280, 680), Placed(-1900, -40, 1800, 1000).FitInto(new(-1280, 0, 1280, 680), 1.25));

    [Fact]
    public void Looks_equally_large_on_a_screen_with_another_scale() =>
        Assert.Equal(new Rectangle(10, 20, 2000, 1500), Placed(10, 20, 1000, 750).FitInto(new(0, 0, 3840, 2100), 2.5));

    /// <summary>Somebody may have edited the file with the settings.</summary>
    [Theory]
    [InlineData(int.MaxValue, int.MinValue, -5, int.MaxValue, 1.25)]
    [InlineData(0, 0, 0, 0, 0)]
    [InlineData(0, 0, 100, 100, double.Epsilon)]
    [InlineData(0, 0, 100, 100, -1)]
    [InlineData(0, 0, 100, 100, double.NaN)]
    public void Is_on_the_screen_whatever_was_stored(int left, int top, int width, int height, double scale)
    {
        var place = new WindowPlacement(left, top, width, height, scale, false).FitInto(Screen, 1.25);

        Assert.True(Screen.Contains(place), place.ToString());
        Assert.True(place is { Width: > 0, Height: > 0 }, place.ToString());
    }

    private static WindowPlacement Placed(int left, int top, int width, int height) => new(left, top, width, height, 1.25, false);
}
