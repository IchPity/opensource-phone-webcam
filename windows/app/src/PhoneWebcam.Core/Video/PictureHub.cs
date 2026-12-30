using PhoneWebcam.Core.Client;

namespace PhoneWebcam.Core.Video;

/// <summary>Holds the newest picture for everybody who wants it: the preview and the programs behind the virtual camera.</summary>
internal sealed class PictureHub
{
    private readonly Lock _gate = new();
    private readonly Signal _changed = new();
    private PictureBuffer? _picture;
    private long _sequence;
    private long _time;

    public PicturePool Pool { get; } = new();

    /// <summary>Takes the picture over from the caller.</summary>
    public void Publish(PictureBuffer picture)
    {
        PictureBuffer? last;
        lock (_gate)
        {
            (last, _picture) = (_picture, picture);
            _sequence++;
            _time = Environment.TickCount64;
        }

        last?.Release();
        _changed.Set();
    }

    /// <summary>Removes the picture.</summary>
    public void Clear() => DropOlderThan(TimeSpan.MinValue);

    /// <summary>Removes the picture if no newer one has come for this long. Nobody should see the past.</summary>
    public void DropOlderThan(TimeSpan age)
    {
        PictureBuffer? old;
        lock (_gate)
        {
            if (_picture is null || Environment.TickCount64 - _time <= age.TotalMilliseconds)
            {
                return;
            }

            (old, _picture) = (_picture, null);
        }

        old.Release();
        _changed.Set();
    }

    /// <summary>Returns the newest picture, which the caller has to release. Null if there is none.</summary>
    /// <param name="sequence">Number of the picture, which increases with every one.</param>
    /// <param name="change">Completes when there is a newer picture, or none any more.</param>
    public PictureBuffer? Look(out long sequence, out Task change)
    {
        change = _changed.Next;
        lock (_gate)
        {
            sequence = _sequence;
            _picture?.Share();
            return _picture;
        }
    }
}
