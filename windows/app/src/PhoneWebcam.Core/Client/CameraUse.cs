namespace PhoneWebcam.Core.Client;

/// <summary>Decides whether the camera of the phone has to run.</summary>
/// <param name="grace">How long it stays on after its last use, so that switching between programs is quick.</param>
internal sealed class CameraUse(Func<bool> isOnDemand, Func<bool> isInUse, TimeSpan grace)
{
    /// <summary>When nothing changes, somebody still looks again after this time.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(10);

    private readonly Lock _gate = new();
    private bool _wasInUse;
    private long _lastUse = -1;

    /// <param name="patience">When to ask again, even if nothing changes.</param>
    public bool IsWanted(out TimeSpan patience)
    {
        var isNeeded = !isOnDemand() || isInUse();
        lock (_gate)
        {
            patience = Pause;
            if (isNeeded)
            {
                _wasInUse = true;
                return true;
            }

            if (_wasInUse)
            {
                _wasInUse = false;
                _lastUse = Environment.TickCount64;
            }

            var rest = grace - TimeSpan.FromMilliseconds(Environment.TickCount64 - _lastUse);
            if (_lastUse < 0 || rest <= TimeSpan.Zero)
            {
                return false;
            }

            patience = rest;
            return true;
        }
    }
}
