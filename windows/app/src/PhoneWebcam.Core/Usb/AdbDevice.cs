using PhoneWebcam.Core.Protocol;

namespace PhoneWebcam.Core.Usb;

/// <summary>A line in the list of adb.</summary>
/// <param name="Serial">Identifies the phone of the user, so it must not get into the log.</param>
/// <param name="State">As adb calls it, for example "device" if everything is fine.</param>
/// <param name="Model">Safe to show, but possibly empty.</param>
internal sealed record AdbDevice(string Serial, string State, string Model)
{
    private const string ModelKey = "model:";

    /// <summary>Everything on a cable. adb can also reach phones through the network, but then this app does better without it.</summary>
    public static IReadOnlyList<AdbDevice> ParseList(string text) =>
    [
        .. text.Split('\n')
            .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(words => words.Length >= 2 && !IsInNetwork(words[0]))
            .Select(words => new AdbDevice(words[0], words[1], ModelIn(words)))
            .DistinctBy(device => device.Serial),
    ];

    private static bool IsInNetwork(string serial) => serial.Contains(':') || serial.Contains("._tcp");

    private static string ModelIn(string[] words)
    {
        var word = words.FirstOrDefault(word => word.StartsWith(ModelKey, StringComparison.Ordinal));
        return word is null ? "" : ForeignText.Clean(word[ModelKey.Length..].Replace('_', ' '));
    }
}
