using PhoneWebcam.Core.Protocol;

namespace PhoneWebcam.Core.Tests.Protocol;

public class PhoneClockTests
{
    private const long PhoneAhead = 5_000_000;

    [Fact]
    public void Prefers_the_sample_with_the_shortest_round_trip()
    {
        var clock = new PhoneClock();
        Assert.Null(clock.Offset);

        // Answer delayed by 80 ms on the way back only, which spoils the estimate by 40 ms.
        clock.Add(new Pong(1, 1_000_000, 1_001_000 + PhoneAhead), now: 1_082_000);
        Assert.Equal(PhoneAhead - 40_000, clock.Offset);

        clock.Add(new Pong(2, 2_000_000, 2_001_000 + PhoneAhead), now: 2_002_000);
        Assert.Equal(PhoneAhead, clock.Offset);

        clock.Add(new Pong(3, 3_000_000, 3_001_000 + PhoneAhead), now: 3_082_000);
        Assert.Equal(PhoneAhead, clock.Offset);
        Assert.Equal(82, clock.RoundTripMs);
    }

    [Fact]
    public void Follows_a_phone_whose_clock_was_reset()
    {
        var clock = new PhoneClock();
        clock.Add(new Pong(0, 0, PhoneAhead), now: 100);
        for (var second = 1; second <= 20; second++)
        {
            clock.Add(new Pong(second, second * 1_000_000, second * 1_000_000 + 1_000), now: second * 1_000_000 + 2_000);
        }

        Assert.Equal(0, clock.Offset);
    }

    [Theory]
    [InlineData(2_000_000, 1_000_000)]
    [InlineData(0, 60_000_000)]
    [InlineData(long.MinValue, 1_000_000)]
    public void Ignores_answers_that_cannot_be_true(long sent, long now)
    {
        var clock = new PhoneClock();
        clock.Add(new Pong(1, sent, 0), now);
        Assert.Null(clock.Offset);
    }
}
