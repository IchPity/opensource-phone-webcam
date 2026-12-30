namespace PhoneWebcam.Core.Storage;

/// <summary>What the client remembers between two starts of the program.</summary>
internal sealed record StoredSettings
{
    public ClientOptions Options { get; init; } = new();

    public IReadOnlyList<PairedPhone> Phones { get; init; } = [];
}

/// <param name="Fingerprint">SHA-256 of the certificate in lowercase hex, the identity of the phone.</param>
internal sealed record PairedPhone(string Fingerprint, string Name)
{
    public const int FingerprintLength = 64;

    public string? Model { get; init; }

    /// <summary>Address and port of the last connection over Wi-Fi, for networks where the search finds nothing.</summary>
    public string? Address { get; init; }

    /// <summary>To recognize the phone on the cable before its app is switched on.</summary>
    public string? UsbSerial { get; init; }

    public DateTimeOffset LastUsed { get; init; }
}

internal static class OptionLimits
{
    private const double MaxVolume = 4;

    /// <summary>Moves numbers that are out of range to the nearest allowed value.</summary>
    public static ClientOptions WithinLimits(this ClientOptions options) => options with
    {
        MicrophoneVolume = double.IsNaN(options.MicrophoneVolume) ? new ClientOptions().MicrophoneVolume : Math.Clamp(options.MicrophoneVolume, 0, MaxVolume),
    };
}

/// <summary>Holds the settings in memory and writes changes in the background, so that nobody waits for the disk.</summary>
internal sealed class SettingsStore : IDisposable
{
    public const string FileName = "settings.json";

    private static readonly TimeSpan RetryPause = TimeSpan.FromSeconds(5);

    private readonly Lock _gate = new();
    private readonly Lock _writing = new();
    private readonly JsonFile<SettingsFile> _file;
    private readonly Timer _saving;
    private StoredSettings _saved;

    public SettingsStore(string folder, Log log)
    {
        _file = new JsonFile<SettingsFile>(Path.Combine(folder, FileName), StorageJson.Default.SettingsFile, log);
        _saving = new Timer(_ => SaveInBackground());
        Current = _saved = _file.Load()?.ToSettings() ?? new StoredSettings();
    }

    public StoredSettings Current { get; private set; }

    public void Update(Func<StoredSettings, StoredSettings> change)
    {
        lock (_gate)
        {
            Current = change(Current);
        }

        _saving.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }

    public void Dispose()
    {
        _saving.Dispose();
        Save();
    }

    private void SaveInBackground()
    {
        if (!Save())
        {
            try
            {
                _saving.Change(RetryPause, Timeout.InfiniteTimeSpan);
            }
            catch (ObjectDisposedException)
            {
                // The program ends, and Dispose tries for the last time.
            }
        }
    }

    /// <returns>False if there still is a change that is not on the disk.</returns>
    private bool Save()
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
                if (!_file.Save(SettingsFile.From(current)))
                {
                    return false;
                }

                _saved = current;
            }

            return true;
        }
    }
}
