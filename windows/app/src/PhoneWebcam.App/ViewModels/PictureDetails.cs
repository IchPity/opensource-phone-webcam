using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.ViewModels;

/// <summary>The numbers behind the picture, ready to be shown.</summary>
public sealed record PictureDetails(string Size, string Fps, string Rate, string Latency, string RoundTrip, string Lost)
{
    public static PictureDetails For(Statistics statistics, Texts texts)
    {
        string Milliseconds(double? value) => value is { } known ? string.Create(texts.Culture, $"{known:0} ms") : "–";
        return new(
            $"{statistics.Width} × {statistics.Height}",
            string.Create(texts.Culture, $"{statistics.FramesPerSecond:0.0}"),
            string.Create(texts.Culture, $"{statistics.KilobitsPerSecond / 1000:0.0} Mbit/s"),
            Milliseconds(statistics.LatencyMs),
            Milliseconds(statistics.RoundTripMs),
            string.Create(texts.Culture, $"{statistics.LostFrames:N0}"));
    }
}
