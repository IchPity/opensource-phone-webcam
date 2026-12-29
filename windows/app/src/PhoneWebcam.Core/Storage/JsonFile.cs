using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace PhoneWebcam.Core.Storage;

/// <summary>
/// A JSON file that is either the old or the new version after a crash, never half of one.
/// The previous version is kept and takes over if the file is broken.
/// </summary>
internal sealed class JsonFile<T>(string path, JsonTypeInfo<T> type, Log log)
    where T : class
{
    public const string BackupSuffix = ".bak";
    public const string NewSuffix = ".new";

    // Reading waits longer: with the previous version instead, the last change would be lost.
    private static readonly TimeSpan ReadPatience = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan WritePatience = TimeSpan.FromSeconds(1);

    private readonly string _backupPath = path + BackupSuffix;
    private readonly string _newPath = path + NewSuffix;

    /// <returns>Null if there is no usable file.</returns>
    public T? Load() => Load(path) ?? Load(_backupPath);

    /// <returns>False if the file could not be written.</returns>
    public bool Save(T value)
    {
        try
        {
            return Patience.Try(WritePatience, () =>
            {
                Write(value);
                return true;
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Warning($"Cannot save {Path.GetFileName(path)}", exception);
            return false;
        }
    }

    private void Write(T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var file = new FileStream(_newPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, value, type);
            file.Flush(flushToDisk: true);
        }

        if (File.Exists(path))
        {
            File.Replace(_newPath, path, _backupPath, ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(_newPath, path);
        }
    }

    private T? Load(string source)
    {
        try
        {
            return JsonSerializer.Deserialize(Patience.Try(ReadPatience, () => File.ReadAllBytes(source)), type);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Warning($"Cannot read {Path.GetFileName(source)}", exception);
            return null;
        }
    }
}
