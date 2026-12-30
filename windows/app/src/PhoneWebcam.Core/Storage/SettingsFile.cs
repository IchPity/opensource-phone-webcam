using System.Text.Json.Serialization;

namespace PhoneWebcam.Core.Storage;

/// <summary>
/// The settings as they are on the disk. The file may come from another version of the program or be damaged, so here
/// everything can be missing. What is missing gets its default, and what is of no use is left out.
/// </summary>
internal sealed record SettingsFile(StoredOptions? Options, IReadOnlyList<StoredPhone?>? Phones)
{
    public static SettingsFile From(StoredSettings settings) => new(
        new StoredOptions(
            settings.Options.ConnectAutomatically,
            settings.Options.OnDemand,
            settings.Options.Microphone,
            settings.Options.MicrophoneVolume),
        [.. settings.Phones.Select(phone => new StoredPhone(
            phone.Fingerprint, phone.Name, phone.Model, phone.Address, phone.UsbSerial, phone.LastUsed))]);

    public StoredSettings ToSettings()
    {
        var defaults = new ClientOptions();
        return new StoredSettings
        {
            Options = new ClientOptions
            {
                ConnectAutomatically = Options?.ConnectAutomatically ?? defaults.ConnectAutomatically,
                OnDemand = Options?.OnDemand ?? defaults.OnDemand,
                Microphone = Options?.Microphone ?? defaults.Microphone,
                MicrophoneVolume = Options?.MicrophoneVolume ?? defaults.MicrophoneVolume,
            }.WithinLimits(),
            Phones = [.. (Phones ?? []).Select(ToPhone).OfType<PairedPhone>().DistinctBy(phone => phone.Fingerprint)],
        };
    }

    private static PairedPhone? ToPhone(StoredPhone? phone) =>
        phone?.Fingerprint is { Length: PairedPhone.FingerprintLength } fingerprint && fingerprint.All(char.IsAsciiHexDigitLower)
            ? new PairedPhone(fingerprint, phone.Name ?? "")
            {
                Model = phone.Model,
                Address = phone.Address,
                UsbSerial = phone.UsbSerial,
                LastUsed = phone.LastUsed ?? default,
            }
            : null;
}

internal sealed record StoredOptions(bool? ConnectAutomatically, bool? OnDemand, bool? Microphone, double? MicrophoneVolume);

internal sealed record StoredPhone(
    string? Fingerprint, string? Name, string? Model, string? Address, string? UsbSerial, DateTimeOffset? LastUsed);

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SettingsFile))]
internal sealed partial class StorageJson : JsonSerializerContext;
