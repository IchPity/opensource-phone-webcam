using System.Text.Json.Serialization;

namespace PhoneWebcam.Core.Storage;

/// <summary>What the client remembers between two starts of the program.</summary>
internal sealed record StoredSettings
{
    public ClientOptions Options { get; init; } = new();

    public IReadOnlyList<PairedPhone> Phones { get; init; } = [];
}

/// <param name="Fingerprint">SHA-256 of the certificate in hex, the identity of the phone.</param>
internal sealed record PairedPhone(string Fingerprint, string Name)
{
    // Everything that may be missing has to be a property: a missing parameter makes the whole file unreadable.
    public string? Model { get; init; }

    /// <summary>Address and port of the last connection over Wi-Fi, for networks where the search finds nothing.</summary>
    public string? Address { get; init; }

    /// <summary>To recognize the phone on the cable before its app is switched on.</summary>
    public string? UsbSerial { get; init; }

    public DateTimeOffset LastUsed { get; init; }
}

/// <summary>Holds the settings in memory and writes changes in the background, so that nobody waits for the disk.</summary>
internal sealed class SettingsStore : IDisposable
{
    public const string FileName = "settings.json";

    private readonly Lock _gate = new();
    private readonly Lock _writing = new();
    private readonly JsonFile<StoredSettings> _file;
    private StoredSettings _saved;

    public SettingsStore(string folder, Log log)
    {
        _file = new JsonFile<StoredSettings>(Path.Combine(folder, FileName), StorageJson.Default.StoredSettings, log);
        Current = _saved = _file.Load() ?? new StoredSettings();
    }

    public StoredSettings Current { get; private set; }

    public void Update(Func<StoredSettings, StoredSettings> change)
    {
        lock (_gate)
        {
            Current = change(Current);
        }

        ThreadPool.QueueUserWorkItem(_ => Save());
    }

    public void Dispose() => Save();

    private void Save()
    {
        lock (_writing)
        {
            StoredSettings current;
            lock (_gate)
            {
                current = Current;
            }

            if (current != _saved)
            {
                _file.Save(current);
                _saved = current;
            }
        }
    }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(StoredSettings))]
internal sealed partial class StorageJson : JsonSerializerContext;
