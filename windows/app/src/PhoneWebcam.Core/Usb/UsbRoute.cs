using System.Net.Sockets;
using PhoneWebcam.Core.Client;

namespace PhoneWebcam.Core.Usb;

/// <summary>Through the cable. The adb server passes everything on to a port of the phone.</summary>
/// <param name="Port">Where the app was listening when the phone was found.</param>
internal sealed record UsbRoute(AdbServer Server, string Serial, int Port) : PhoneRoute(Link.Usb, Serial)
{
    public override async Task<Stream> OpenAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await Server.OpenAsync(Serial, Port, cancellationToken).ConfigureAwait(false)
                   ?? throw new RouteException(ConnectionProblem.AppNotOn);
        }
        catch (Exception exception) when (exception is IOException or SocketException)
        {
            throw new RouteException(ConnectionProblem.Unreachable, exception);
        }
    }
}
