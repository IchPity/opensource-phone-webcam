using System.IO;
using System.Text.Json;

namespace PhoneWebcam.App;

/// <summary>What the user has chosen for the program itself. Everything about the phone is stored by the client or the phone.</summary>
public sealed record UserSettings
{
    /// <summary>"en", "de", or null to follow Windows.</summary>
    public string? Language { get; init; }

    /// <summary>What closing the window does. Null as long as the user has not decided.</summary>
    public bool? KeepRunning { get; init; }

    public Platform.WindowPlacement? Window { get; init; }
}

/// <summary>Keeps the <see cref="UserSettings"/> in a file.</summary>
public sealed class SettingsStore
{
    public const string FileName = "ui.json";
    internal const string NewSuffix = ".new";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string? _path;

    /// <param name="path">Null keeps the settings in memory only.</param>
    public SettingsStore(string? path)
    {
        _path = path;
        Current = Load(path);
    }

    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenSourcePhoneWebcam");

    public UserSettings Current { get; private set; }

    public void Change(Func<UserSettings, UserSettings> change)
    {
        Current = change(Current);
        if (_path is null)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var newFile = _path + NewSuffix;
            File.WriteAllText(newFile, JsonSerializer.Serialize(Current, Options));
            File.Move(newFile, _path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The settings then only last until the program ends, which is better than an error message.
        }
    }

    private static UserSettings Load(string? path)
    {
        try
        {
            return path is not null && File.Exists(path)
                ? JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(path)) ?? new()
                : new();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }
}
