namespace PhoneWebcam.Core.Tests.Video;

internal static class Quality
{
    /// <summary>How much two pictures are alike, in decibels. Above 35, people hardly see a difference.</summary>
    public static double Psnr(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
    {
        Assert.Equal(first.Length, second.Length);
        var sum = 0L;
        for (var i = 0; i < first.Length; i++)
        {
            var difference = first[i] - second[i];
            sum += difference * difference;
        }

        return sum == 0 ? double.PositiveInfinity : 10 * Math.Log10(255.0 * 255.0 * first.Length / sum);
    }
}
