using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;

namespace PhoneWebcam.Core.Usb;

/// <summary>The adb server does not answer, or refuses.</summary>
/// <param name="message">May contain the serial number of the phone, so it must not get into the log.</param>
internal sealed class AdbException(string message) : IOException(message);

/// <summary>
/// Talks to the adb server that all programs on this PC share. A new connection is made for each question, as adb wants it.
/// The program adb itself is not needed for that, and nothing here can end the server or get in the way of other programs.
/// </summary>
internal sealed class AdbServer(int port)
{
    // Everything the phone sends waits here while the decoder is busy. More would only become delay.
    private const int ReceiveBuffer = 256 * 1024;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    public int Port => port;

    /// <summary>Tells the devices, now and after each change, until the server ends.</summary>
    /// <exception cref="IOException">There is no server any more, or it is not adb.</exception>
    /// <exception cref="SocketException">There is no server.</exception>
    public async IAsyncEnumerable<IReadOnlyList<AdbDevice>> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The second one is for servers from before 2018. They do not tell the model.
        await using var stream = await AskAsync("host:track-devices-l", cancellationToken).ConfigureAwait(false)
                                 ?? await AskAsync("host:track-devices", cancellationToken).ConfigureAwait(false)
                                 ?? throw new AdbException("The adb server does not tell its devices");
        while (true)
        {
            yield return AdbDevice.ParseList(await ReadTextAsync(stream, cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>Connects to a port of a phone.</summary>
    /// <returns>Null if nobody listens there.</returns>
    /// <exception cref="IOException">The phone or the server is gone, or the phone does not allow this.</exception>
    /// <exception cref="SocketException">There is no server.</exception>
    public async Task<Stream?> OpenAsync(string serial, int phonePort, CancellationToken cancellationToken)
    {
        var stream = await AskAsync($"host:transport:{serial}", cancellationToken).ConfigureAwait(false)
                     ?? throw new AdbException("The phone is not available");
        try
        {
            var isOpen = await LimitAsync(token => RequestAsync(stream, $"tcp:{phonePort}", token), cancellationToken).ConfigureAwait(false);
            if (isOpen)
            {
                return stream;
            }
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        await stream.DisposeAsync().ConfigureAwait(false);
        return null;
    }

    /// <summary>Connects to the server and sends a request.</summary>
    /// <returns>Null if the server refuses.</returns>
    private Task<Stream?> AskAsync(string request, CancellationToken cancellationToken) => LimitAsync<Stream?>(
        async token =>
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true, ReceiveBufferSize = ReceiveBuffer };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, port), token).ConfigureAwait(false);
                var stream = new NetworkStream(socket, ownsSocket: true);
                if (await RequestAsync(stream, request, token).ConfigureAwait(false))
                {
                    return stream;
                }
            }
            catch
            {
                socket.Dispose();
                throw;
            }

            socket.Dispose();
            return null;
        },
        cancellationToken);

    /// <returns>False if the server, or the phone behind it, refuses.</returns>
    private static async Task<bool> RequestAsync(Stream stream, string request, CancellationToken cancellationToken)
    {
        await stream.WriteAsync(Encoding.UTF8.GetBytes($"{Encoding.UTF8.GetByteCount(request):x4}{request}"), cancellationToken).ConfigureAwait(false);
        var answer = new byte[4];
        await stream.ReadExactlyAsync(answer, cancellationToken).ConfigureAwait(false);
        return Encoding.ASCII.GetString(answer) switch
        {
            "OKAY" => true,
            "FAIL" => false,
            _ => throw new AdbException("This is not an adb server"),
        };
    }

    /// <summary>Reads a text with its length in front, in four hexadecimal digits.</summary>
    private static async Task<string> ReadTextAsync(Stream stream, CancellationToken cancellationToken)
    {
        var digits = new byte[4];
        await stream.ReadExactlyAsync(digits, cancellationToken).ConfigureAwait(false);
        if (!ushort.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var length))
        {
            throw new AdbException("This is not an adb server");
        }

        var text = new byte[length];
        await stream.ReadExactlyAsync(text, cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(text);
    }

    private static async Task<T> LimitAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ending.CancelAfter(Patience);
        try
        {
            return await work(ending.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AdbException("The adb server does not answer");
        }
    }
}
