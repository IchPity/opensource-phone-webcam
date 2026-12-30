using System.IO.Compression;
using PhoneWebcam.Core.Platform;
using PhoneWebcam.Core.Storage;

namespace PhoneWebcam.Core.Usb;

/// <summary>Downloads adb from Google into the data folder. Its license does not allow this app to bring it along.</summary>
/// <param name="publisherOf">See <see cref="Publisher.Of"/>.</param>
internal sealed class AdbInstaller(string dataFolder, Uri source, Func<string, string?> publisherOf, Log log)
{
    /// <summary>In the certificate that Google signs its programs with.</summary>
    public const string PublisherName = "Google LLC";

    /// <summary>Several times what is expected. Whoever sends more has something else in mind.</summary>
    private const int MaxSize = 64 * 1024 * 1024;

    /// <summary>Without any data for this long, the connection counts as lost.</summary>
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(30);

    /// <summary>Always the current version.</summary>
    public static Uri Google { get; } = new("https://dl.google.com/android/repository/platform-tools-latest-windows.zip");

    /// <param name="progress">From 0 to 1.</param>
    /// <exception cref="HttpRequestException">There is no connection, or the file is not there any more.</exception>
    /// <exception cref="InvalidDataException">This is not what Google has published.</exception>
    /// <exception cref="IOException">The connection broke, or the files cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The files cannot be written.</exception>
    /// <exception cref="OperationCanceledException"/>
    public async Task InstallAsync(IProgress<double>? progress, CancellationToken cancellationToken)
    {
        using var archive = await DownloadAsync(progress, cancellationToken).ConfigureAwait(false);
        var folder = Path.Combine(dataFolder, AdbProgram.FolderName);
        var newFolder = Path.Combine(dataFolder, AdbProgram.NewFolderName);
        Remove(newFolder);
        try
        {
            Directory.CreateDirectory(newFolder);
            Unpack(archive, newFolder);
            cancellationToken.ThrowIfCancellationRequested();
            Remove(folder);
            Directory.Move(newFolder, folder);
            log.Info("adb was installed");
        }
        finally
        {
            Remove(newFolder);
        }
    }

    private async Task<MemoryStream> DownloadAsync(IProgress<double>? progress, CancellationToken cancellationToken)
    {
        using var client = new HttpClient();
        using var response = await client.GetAsync(source, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var size = response.Content.Headers.ContentLength;
        await using var content = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var archive = new MemoryStream();
        var part = new byte[64 * 1024];
        while (await ReadAsync(content, part, cancellationToken).ConfigureAwait(false) is > 0 and var count)
        {
            archive.Write(part, 0, count);
            if (archive.Length > MaxSize)
            {
                throw new InvalidDataException("The download is too large");
            }

            if (size > 0)
            {
                progress?.Report((double)archive.Length / size.Value);
            }
        }

        return archive;
    }

    private static async Task<int> ReadAsync(Stream content, byte[] part, CancellationToken cancellationToken)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        patience.CancelAfter(Silence);
        try
        {
            return await content.ReadAsync(part, patience.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IOException("The download has stopped");
        }
    }

    /// <summary>Takes out only what is needed, by name, so that the archive cannot write anywhere else.</summary>
    private void Unpack(Stream archive, string folder)
    {
        using var zip = new ZipArchive(archive, ZipArchiveMode.Read);
        foreach (var name in AdbProgram.Files)
        {
            var entry = zip.GetEntry($"{AdbProgram.FolderName}/{name}") ?? throw new InvalidDataException($"{name} is missing");
            if (entry.Length > MaxSize)
            {
                throw new InvalidDataException($"{name} is too large");
            }

            var file = Path.Combine(folder, name);
            entry.ExtractToFile(file);
            if (Path.GetExtension(name) is ".exe" or ".dll" && publisherOf(file) != PublisherName)
            {
                throw new InvalidDataException($"{name} was not signed by {PublisherName}");
            }
        }
    }

    private static void Remove(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
