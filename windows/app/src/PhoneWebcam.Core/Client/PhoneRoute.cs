using System.Net;
using System.Net.Sockets;

namespace PhoneWebcam.Core.Client;

/// <summary>The phone cannot be reached this way.</summary>
internal sealed class RouteException(ConnectionProblem problem, Exception? cause = null) : Exception(problem.ToString(), cause)
{
    public ConnectionProblem Problem => problem;
}

/// <summary>A way to reach a phone.</summary>
/// <param name="Address">For the user interface.</param>
internal abstract record PhoneRoute(Link Link, string Address)
{
    /// <summary>A phone listens on the first free one of these ports.</summary>
    public const int FirstPort = 47653;
    public const int LastPort = 47657;

    /// <exception cref="RouteException"/>
    /// <exception cref="OperationCanceledException">The caller has lost interest.</exception>
    public abstract Task<Stream> OpenAsync(CancellationToken cancellationToken);
}

/// <summary>Straight through the network.</summary>
/// <param name="Port">Null if the user did not type one in.</param>
internal sealed record NetworkRoute(IPAddress Host, int? Port)
    : PhoneRoute(Link.WiFi, Port is { } port ? new IPEndPoint(Host, port).ToString() : Host.ToString())
{
    // Everything the phone sends waits here while the decoder is busy. More would only become delay.
    private const int ReceiveBuffer = 256 * 1024;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(4);

    /// <summary>The same phone may listen on another port the next time, so only an unusual port is worth remembering.</summary>
    public NetworkRoute Lasting => Port is >= FirstPort and <= LastPort ? this with { Port = null, Address = Host.ToString() } : this;

    /// <summary>Reads an address like "192.168.0.23" or "192.168.0.23:47654".</summary>
    /// <returns>Null if this is not an address.</returns>
    public static NetworkRoute? Parse(string text)
    {
        if (!IPEndPoint.TryParse(text.Trim(), out var endPoint))
        {
            return null;
        }

        // Windows would also take "1" or "192.168.1" for an address.
        var isShortened = endPoint.AddressFamily == AddressFamily.InterNetwork && text.Count(character => character == '.') != 3;
        return isShortened ? null : new NetworkRoute(endPoint.Address, endPoint.Port == 0 ? null : endPoint.Port);
    }

    public override async Task<Stream> OpenAsync(CancellationToken cancellationToken)
    {
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ending.CancelAfter(Patience);

        // Windows needs two seconds to accept that a port is closed, so all of them are tried at once.
        var ports = Port is { } port ? [port] : Enumerable.Range(FirstPort, LastPort - FirstPort + 1);
        var attempts = ports.Select(port => ConnectAsync(port, ending.Token)).ToList();
        SocketException? problem = null;
        for (var i = 0; i < attempts.Count; i++)
        {
            try
            {
                var socket = await attempts[i].ConfigureAwait(false);
                await ending.CancelAsync().ConfigureAwait(false);
                DisposeLater(attempts.Skip(i + 1));
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException exception)
            {
                problem = exception;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                problem = new SocketException((int)SocketError.TimedOut);
            }
        }

        throw new RouteException(
            problem!.SocketErrorCode == SocketError.AccessDenied ? ConnectionProblem.LocalNetworkBlocked : ConnectionProblem.Unreachable, problem);
    }

    private static void DisposeLater(IEnumerable<Task<Socket>> attempts)
    {
        foreach (var attempt in attempts)
        {
            _ = attempt.ContinueWith(
                finished =>
                {
                    if (finished.IsCompletedSuccessfully)
                    {
                        finished.Result.Dispose();
                    }
                    else
                    {
                        _ = finished.Exception;
                    }
                },
                TaskScheduler.Default);
        }
    }

    private async Task<Socket> ConnectAsync(int port, CancellationToken cancellationToken)
    {
        var socket = new Socket(Host.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true, ReceiveBufferSize = ReceiveBuffer };
        try
        {
            await socket.ConnectAsync(new IPEndPoint(Host, port), cancellationToken).ConfigureAwait(false);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
