using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using PhoneWebcam.Core.Platform;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Core.Usb;
using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Usb;

public sealed class AdbInstallerTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();
    private readonly TcpListener _website = new(IPAddress.Loopback, 0);
    private readonly Progress _progress = new();

    public AdbInstallerTests() => _website.Start();

    private string Installed => _folder.File(AdbProgram.FolderName);

    public void Dispose()
    {
        _website.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task Only_the_needed_files_are_kept()
    {
        Directory.CreateDirectory(Installed);
        File.WriteAllText(Path.Combine(Installed, "old.dll"), "");
        var archive = Pack([.. AdbProgram.Files, "fastboot.exe", "../../outside.exe"]);

        await InstallAsync(Answer(archive));

        Assert.Equal(AdbProgram.Files.Order(), Directory.EnumerateFiles(Installed).Select(Path.GetFileName).Order());
        Assert.Equal(AdbProgram.FileName, File.ReadAllText(Path.Combine(Installed, AdbProgram.FileName)));
        Assert.Equal([Installed], Directory.EnumerateDirectories(_folder.Path));
        Assert.Equal(1, _progress.Values[^1]);
        Assert.Equal(_progress.Values.Order(), _progress.Values);
    }

    [Fact]
    public async Task Without_the_right_signature_nothing_is_installed()
    {
        await FailsAsync<InvalidDataException>(Answer(Pack(AdbProgram.Files)), file => file.EndsWith("AdbWinUsbApi.dll", StringComparison.Ordinal) ? "Somebody LLC" : AdbInstaller.PublisherName);
        await FailsAsync<InvalidDataException>(Answer(Pack(AdbProgram.Files)), _ => null);
    }

    [Fact]
    public async Task A_bad_download_is_an_error_and_changes_nothing()
    {
        Directory.CreateDirectory(Installed);
        var old = Path.Combine(Installed, "old.dll");
        File.WriteAllText(old, "");
        var archive = Pack(AdbProgram.Files);
        await FailsAsync<InvalidDataException>(Answer("<html>Please log in to this Wi-Fi</html>"u8.ToArray()));
        await FailsAsync<InvalidDataException>(Answer(Pack(AdbProgram.Files[1..])));
        await FailsAsync<HttpRequestException>("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\n\r\n"u8.ToArray());
        await FailsAsync<IOException>(Answer(archive)[..^10]);
        Assert.True(File.Exists(old));
    }

    [Fact]
    public async Task Without_a_connection_it_fails()
    {
        var installing = InstallAsync(null);
        _website.Stop();
        await Assert.ThrowsAsync<HttpRequestException>(() => installing);
    }

    [Fact]
    public async Task It_can_be_cancelled()
    {
        using var cancelling = new CancellationTokenSource();
        var installing = Installer(_ => AdbInstaller.PublisherName).InstallAsync(_progress, cancelling.Token);
        using var visitor = await _website.AcceptSocketAsync(TestContext.Current.CancellationToken);
        await visitor.SendAsync(Answer(Pack(AdbProgram.Files))[..^10]);
        await _progress.HasStarted.WaitAsync(TestContext.Current.CancellationToken);

        await cancelling.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => installing);
        Assert.Empty(Directory.EnumerateDirectories(_folder.Path));
    }

    /// <summary>Only when asked for, because it needs the internet: dotnet test ... -explicit only</summary>
    [Fact(Explicit = true)]
    public async Task Google_has_what_is_expected()
    {
        await new AdbInstaller(_folder.Path, AdbInstaller.Google, Publisher.Of, new Log(_folder.Path)).InstallAsync(_progress, TestContext.Current.CancellationToken);
        Assert.Equal(AdbProgram.Files.Order(), Directory.EnumerateFiles(Installed).Select(Path.GetFileName).Order());
    }

    private static byte[] Pack(IEnumerable<string> names)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in names)
            {
                using var file = zip.CreateEntry($"{AdbProgram.FolderName}/{name}").Open();
                file.Write(Encoding.ASCII.GetBytes(name));
            }
        }

        return stream.ToArray();
    }

    private static byte[] Answer(byte[] content) => [.. Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {content.Length}\r\n\r\n"), .. content];

    private AdbInstaller Installer(Func<string, string?> publisherOf) =>
        new(_folder.Path, new Uri($"http://127.0.0.1:{((IPEndPoint)_website.LocalEndpoint).Port}/adb.zip"), publisherOf, new Log(_folder.Path));

    private async Task FailsAsync<T>(byte[] answer, Func<string, string?>? publisherOf = null)
        where T : Exception
    {
        await Assert.ThrowsAnyAsync<T>(() => InstallAsync(answer, publisherOf));
        Assert.False(Directory.Exists(_folder.File(AdbProgram.NewFolderName)));
        Assert.False(File.Exists(Path.Combine(Installed, AdbProgram.FileName)));
    }

    private async Task InstallAsync(byte[]? answer, Func<string, string?>? publisherOf = null)
    {
        var installing = Installer(publisherOf ?? (_ => AdbInstaller.PublisherName)).InstallAsync(_progress, TestContext.Current.CancellationToken);
        if (answer is not null)
        {
            using var visitor = await _website.AcceptSocketAsync(TestContext.Current.CancellationToken);
            await visitor.ReceiveAsync(new byte[4096]);
            await visitor.SendAsync(answer);
            visitor.Shutdown(SocketShutdown.Send);
        }

        await installing;
    }

    /// <summary>Unlike the one of .NET, it tells everything in order and at once.</summary>
    private sealed class Progress : IProgress<double>
    {
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<double> Values { get; } = [];

        public Task HasStarted => _started.Task;

        public void Report(double value)
        {
            Values.Add(value);
            _started.TrySetResult();
        }
    }
}
