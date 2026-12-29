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
    private readonly string _backupPath = path + ".bak";
    private readonly string _newPath = path + ".new";

    /// <returns>Null if there is no usable file.</returns>
    public T? Load() => Load(path) ?? Load(_backupPath);

    public void Save(T value)
    {
        try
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
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            log.Warning($"Cannot save {Path.GetFileName(path)}", exception);
        }
    }

    private T? Load(string source)
    {
        try
        {
            using var file = File.OpenRead(source);
            return JsonSerializer.Deserialize(file, type);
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
