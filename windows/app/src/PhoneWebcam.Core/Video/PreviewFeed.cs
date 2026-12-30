using PhoneWebcam.Core.Storage;

namespace PhoneWebcam.Core.Video;

/// <summary>Hands the newest picture to the preview. If the preview is slow, it misses pictures, but nobody else waits for it.</summary>
internal sealed class PreviewFeed(PictureHub pictures, Log log)
{
    public event PictureHandler? PictureReady;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var last = 0L;
        while (!cancellationToken.IsCancellationRequested)
        {
            var picture = pictures.Look(out var sequence, out var change);
            if (picture is not null)
            {
                if (sequence != last)
                {
                    last = sequence;
                    Show(picture, sequence);
                }

                picture.Release();
            }

            await change.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private void Show(PictureBuffer picture, long sequence)
    {
        try
        {
            PictureReady?.Invoke(picture.ToPicture(sequence));
        }
        catch (Exception exception)
        {
            // A mistake in the user interface must not stop the camera.
            log.Error("A handler of PictureReady failed", exception);
        }
    }
}
