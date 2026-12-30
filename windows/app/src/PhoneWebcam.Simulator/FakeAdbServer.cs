using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using PhoneWebcam.Core.Client;

namespace PhoneWebcam.Simulator;

/// <summary>
/// Plays the adb server with simulated phones on a cable. It understands what this app asks the real one,
/// and passes the connections on to the phones.
/// </summary>
internal sealed class FakeAdbServer : IAsyncDisposable
{
    private readonly Lock _gate = new();
    private readonly List<UsbCable> _cables = [];
    private readonly HashSet<Task> _talks = [];
    private readonly Signal _changed = new();
    private readonly CancellationTokenSource _stopping = new();
    private readonly TcpListener _listener;
    private readonly Task _listening;

    /// <param name="port">0 for any free one.</param>
    public FakeAdbServer(int port = 0)
    {
        _listener = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _listening = ListenAsync();
    }

    public int Port { get; }

    /// <summary>Servers from before 2018 do not know the long list with the models.</summary>
    public bool IsOld { get; init; }

    /// <param name="phonePort">Where the PC finds the app on the phone.</param>
    public UsbCable Plug(SimulatedPhone phone, string serial = "SIMULATED", int phonePort = PhoneRoute.FirstPort)
    {
        var cable = new UsbCable(serial, phone, phonePort, _changed.Set);
        phone.Cable = cable;
        lock (_gate)
        {
            _cables.Add(cable);
        }

        _changed.Set();
        return cable;
    }

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();
        _listener.Stop();
        await _listening;
        Task[] talks;
        lock (_gate)
        {
            talks = [.. _talks];
        }

        await Task.WhenAll(talks);
    }

    private async Task ListenAsync()
    {
        try
        {
            while (true)
            {
                var talk = TalkAsync(await _listener.AcceptSocketAsync(_stopping.Token));
                lock (_gate)
                {
                    _talks.RemoveWhere(other => other.IsCompleted);
                    _talks.Add(talk);
                }
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or SocketException or InvalidOperationException)
        {
            // The end. The listener throws the last one when it was stopped between two connections.
        }
    }

    private async Task TalkAsync(Socket socket)
    {
        await Task.Yield();
        try
        {
            await using var pc = new NetworkStream(socket, ownsSocket: true);
            var request = await ReadAsync(pc);
            const string Transport = "host:transport:";
            if (request == "host:track-devices" || (request == "host:track-devices-l" && !IsOld))
            {
                await pc.WriteAsync("OKAY"u8.ToArray(), _stopping.Token);
                await TellDevicesAsync(pc, isLong: request.EndsWith("-l", StringComparison.Ordinal));
            }
            else if (request.StartsWith(Transport, StringComparison.Ordinal) && Find(request[Transport.Length..]) is { State: UsbCable.Allowed } cable)
            {
                await pc.WriteAsync("OKAY"u8.ToArray(), _stopping.Token);
                await OpenAsync(pc, cable, await ReadAsync(pc));
            }
            else
            {
                await RefuseAsync(pc, "not possible");
            }
        }
        catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // One side has left.
        }
    }

    private UsbCable? Find(string serial)
    {
        lock (_gate)
        {
            return _cables.Find(cable => cable.Serial == serial);
        }
    }

    private async Task TellDevicesAsync(NetworkStream pc, bool isLong)
    {
        while (true)
        {
            var next = _changed.Next;
            string list;
            lock (_gate)
            {
                list = string.Concat(_cables.Where(cable => cable.State is not null).Select(cable => isLong
                    ? $"{cable.Serial,-22} {cable.State} product:simulator model:Simulated_Phone device:simulator transport_id:1\n"
                    : $"{cable.Serial}\t{cable.State}\n"));
            }

            await pc.WriteAsync(Encoding.UTF8.GetBytes($"{list.Length:x4}{list}"), _stopping.Token);
            await next.WaitAsync(_stopping.Token);
        }
    }

    private async Task OpenAsync(NetworkStream pc, UsbCable cable, string service)
    {
        if (service != $"tcp:{cable.PhonePort}" || !cable.Phone.IsOn)
        {
            await RefuseAsync(pc, "closed");
            return;
        }

        using var ending = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token, cable.Broken);
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        await socket.ConnectAsync(IPAddress.Loopback, cable.Phone.Port, ending.Token);
        await using var phone = new NetworkStream(socket);
        await pc.WriteAsync("OKAY"u8.ToArray(), ending.Token);
        await Task.WhenAll(PassOnAsync(pc, phone, ending), PassOnAsync(phone, pc, ending));
    }

    private static async Task PassOnAsync(NetworkStream from, NetworkStream to, CancellationTokenSource ending)
    {
        try
        {
            await from.CopyToAsync(to, ending.Token);
            to.Socket.Shutdown(SocketShutdown.Send);
        }
        catch
        {
            await ending.CancelAsync();
            throw;
        }
    }

    private async Task<string> ReadAsync(NetworkStream pc)
    {
        var length = new byte[4];
        await pc.ReadExactlyAsync(length, _stopping.Token);
        var text = new byte[int.Parse(length, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)];
        await pc.ReadExactlyAsync(text, _stopping.Token);
        return Encoding.UTF8.GetString(text);
    }

    private async Task RefuseAsync(NetworkStream pc, string reason) =>
        await pc.WriteAsync(Encoding.UTF8.GetBytes($"FAIL{reason.Length:x4}{reason}"), _stopping.Token);
}
