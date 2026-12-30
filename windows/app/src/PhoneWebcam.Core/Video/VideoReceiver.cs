using System.Runtime.InteropServices;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Storage;

namespace PhoneWebcam.Core.Video;

/// <summary>Turns the video of one connection into pictures. After any gap or damage it waits for the next key frame.</summary>
internal sealed class VideoReceiver(PicturePool pool, Log log) : IDisposable
{
    // A decoder that swallows this many frames in a row has lost its way without saying so.
    private const int MaxSilentFrames = 5;

    private H264Decoder? _decoder;
    private uint _nextSequence;
    private int _silentFrames;

    /// <summary>Nothing can be shown before the next key frame.</summary>
    public bool IsWaitingForKeyFrame { get; private set; } = true;

    /// <summary>Frames that the phone has captured since the start of the stream, but left out.</summary>
    public long Lost { get; private set; }

    /// <param name="captureTime">See <see cref="PictureBuffer.CaptureTime"/>.</param>
    /// <returns>The next picture, which the caller has to release. Null if there is none.</returns>
    public PictureBuffer? Receive(VideoFrame frame, long captureTime)
    {
        // The numbers start at zero with every stream.
        var isComplete = frame.Sequence == _nextSequence;
        Lost = frame.Sequence < _nextSequence ? frame.Sequence : Lost + (frame.Sequence - _nextSequence);
        _nextSequence = frame.Sequence + 1;
        if (!frame.IsKeyFrame && (!isComplete || IsWaitingForKeyFrame))
        {
            IsWaitingForKeyFrame = true;
            return null;
        }

        IsWaitingForKeyFrame = false;
        var picture = Decode(frame, captureTime, out var isDamaged);
        _silentFrames = picture is null ? _silentFrames + 1 : 0;
        if (isDamaged || _silentFrames > MaxSilentFrames)
        {
            // Only a new decoder does not remember anything of the damage.
            picture?.Release();
            _decoder?.Dispose();
            _decoder = null;
            _silentFrames = 0;
            IsWaitingForKeyFrame = true;
            return null;
        }

        return picture;
    }

    public void Dispose() => _decoder?.Dispose();

    private PictureBuffer? Decode(VideoFrame frame, long captureTime, out bool isDamaged)
    {
        try
        {
            _decoder ??= new H264Decoder(pool);
            return _decoder.Decode(frame.Data.Span, captureTime, out isDamaged);
        }
        catch (Exception exception) when (exception is COMException or DllNotFoundException)
        {
            // Some editions of Windows come without Media Foundation.
            log.Warning("The decoder failed", exception);
            isDamaged = true;
            return null;
        }
    }
}
