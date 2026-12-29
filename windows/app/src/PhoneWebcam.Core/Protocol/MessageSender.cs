using System.Threading.Channels;

namespace PhoneWebcam.Core.Protocol;

/// <summary>Sends messages one after the other in the background, so that nobody has to wait for a slow connection.</summary>
internal sealed class MessageSender
{
    // Far more than ever wait on a working connection. When it is full, the connection is dead.
    private const int MaxWaiting = 1000;

    private readonly Channel<byte[]> _queue = Channel.CreateBounded<byte[]>(
        new BoundedChannelOptions(MaxWaiting) { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });

    private readonly Stream _stream;
    private readonly Task _sending;

    public MessageSender(Stream stream, CancellationToken cancellationToken)
    {
        _stream = stream;
        _sending = SendAllAsync(cancellationToken);
    }

    /// <summary>Messages that still wait, without the one that is on its way.</summary>
    public int Waiting => _queue.Reader.Count;

    /// <param name="message">One of the records from Messages.cs.</param>
    public void Send(object message) => Send(ControlCodec.ToMessage(message));

    /// <param name="message">A complete message with its header.</param>
    public void Send(byte[] message) => _queue.Writer.TryWrite(message);

    /// <summary>Sends what is still waiting and accepts nothing more. Gives up when the time is over.</summary>
    public async Task FinishAsync(TimeSpan patience)
    {
        _queue.Writer.TryComplete();
        await Task.WhenAny(_sending, Task.Delay(patience)).ConfigureAwait(false);
    }

    private async Task SendAllAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var message in _queue.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                await _stream.WriteAsync(message, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException)
        {
            // Whoever reads from this connection learns about its end as well and handles it.
            _queue.Writer.TryComplete();
        }
    }
}
