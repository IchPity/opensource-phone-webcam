using System.Net;
using System.Net.Sockets;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Core.Usb;
using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Usb;

public sealed class AdbTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void List_is_read()
    {
        // The words after the state come in any order, and old servers leave them out.
        const string List = """
            R58N12ABCDE            device usb:1-4 product:a52qnsxx model:SM_A525F device:a52q transport_id:1
            0123456789ABCDEF       unauthorized usb:1-3 transport_id:2
            192.168.0.23:5555      device product:x model:Not_On_A_Cable device:x transport_id:3
            adb-R58N12ABCDE-x1y2z3._adb-tls-connect._tcp device product:x model:Not_On_A_Cable transport_id:4
            """ + "\nemulator-5554\toffline\r\n????????????\tno permissions\nR58N12ABCDE device\nnonsense\n\n";

        Assert.Equal(
            [
                new AdbDevice("R58N12ABCDE", "device", "SM A525F"),
                new AdbDevice("0123456789ABCDEF", "unauthorized", ""),
                new AdbDevice("emulator-5554", "offline", ""),
                new AdbDevice("????????????", "no", ""),
            ],
            AdbDevice.ParseList(List));
    }

    [Theory]
    [InlineData("")]
    [InlineData("HTTP/1.1 400 Bad Request\r\n\r\n")]
    [InlineData("OKAYzzzz")]
    [InlineData("OKAY00")]
    [InlineData("FAIL0004nope")]
    public async Task Another_program_at_the_port_of_adb_is_an_error(string answer)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var serving = ServeAsync();
        var server = new AdbServer(((IPEndPoint)listener.LocalEndpoint).Port);

        await Assert.ThrowsAnyAsync<IOException>(async () =>
        {
            await foreach (var devices in server.WatchAsync(TestContext.Current.CancellationToken))
            {
                Assert.Fail($"{devices.Count} devices");
            }
        });
        listener.Stop();
        await serving;

        async Task ServeAsync()
        {
            try
            {
                while (true)
                {
                    using var socket = await listener.AcceptSocketAsync();
                    await socket.ReceiveAsync(new byte[100]);
                    await socket.SendAsync(System.Text.Encoding.ASCII.GetBytes(answer));
                    socket.Shutdown(SocketShutdown.Send);
                }
            }
            catch (Exception exception) when (exception is SocketException or InvalidOperationException)
            {
                // The end. The listener throws the last one when it was stopped between two connections.
            }
        }
    }

    [Fact]
    public void The_first_folder_with_adb_counts()
    {
        var (empty, first, second) = (_folder.File("empty"), _folder.File("first"), _folder.File("second"));
        foreach (var folder in new[] { empty, first, second })
        {
            Directory.CreateDirectory(folder);
        }

        File.WriteAllText(Path.Combine(first, "adb.exe"), "");
        File.WriteAllText(Path.Combine(second, "adb.exe"), "");
        var log = new Log(_folder.Path);

        Assert.Equal(Path.Combine(first, "adb.exe"), new AdbProgram([".", "", @"\", empty, first, second], log).Find());
        Assert.Null(new AdbProgram([".", empty], log).Find());
    }

    [Fact]
    public async Task A_program_that_is_not_adb_does_not_start_a_server()
    {
        var log = new Log(_folder.Path);
        var program = _folder.File("adb.exe");
        File.WriteAllText(program, "not a program");
        Assert.False(await new AdbProgram([_folder.Path], log).StartServerAsync(program, 0, TestContext.Current.CancellationToken));

        // This one runs, but does not know the word.
        var other = Path.Combine(Environment.SystemDirectory, "where.exe");
        Assert.False(await new AdbProgram([], log).StartServerAsync(other, 0, TestContext.Current.CancellationToken));
    }

    /// <summary>Only at GitHub, because a second server on the PC of a developer would take the phones away from the first one.</summary>
    [Fact]
    public async Task The_real_adb_is_started_understood_and_ended()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true", "Real adb only runs at GitHub, where no phone can be connected");
        var log = new Log(_folder.Path);
        var original = new AdbProgram(AdbProgram.UsualFolders, log).Find();
        Assert.SkipWhen(original is null, "This PC has no adb");
        var folder = Directory.CreateDirectory(_folder.File(AdbProgram.FolderName)).FullName;
        foreach (var name in AdbProgram.Files)
        {
            File.Copy(Path.Combine(Path.GetDirectoryName(original)!, name), Path.Combine(folder, name));
        }

        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var program = new AdbProgram([folder], log);
        Assert.True(await program.StartServerAsync(program.Find()!, port, TestContext.Current.CancellationToken));
        try
        {
            var server = new AdbServer(port);
            await foreach (var devices in server.WatchAsync(TestContext.Current.CancellationToken))
            {
                Assert.Empty(devices);
                break;
            }

            await Assert.ThrowsAsync<AdbException>(() => server.OpenAsync("no-such-phone", 47653, TestContext.Current.CancellationToken));
        }
        finally
        {
            WebcamClient.RemoveUserData(_folder.Path);
        }

        Assert.False(Directory.Exists(folder));
        await Assert.ThrowsAsync<SocketException>(() => new AdbServer(port).OpenAsync("no-such-phone", 47653, TestContext.Current.CancellationToken));
    }
}
