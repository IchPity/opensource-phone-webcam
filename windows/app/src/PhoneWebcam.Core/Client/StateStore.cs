using PhoneWebcam.Core.Storage;

namespace PhoneWebcam.Core.Client;

/// <summary>
/// Holds the state for the user interface. It is always built anew from what the parts of the client know,
/// so it cannot contradict them.
/// </summary>
/// <param name="build">Gets the last state, to take over the lists that have not changed.</param>
internal sealed class StateStore(Func<ClientState, ClientState> build, Log log)
{
    private readonly Lock _gate = new();
    private volatile ClientState _current = new();
    private bool _isTelling;

    /// <summary>Raised on a worker thread, always with the newest state. What is outdated by then is left out.</summary>
    public event Action<ClientState>? Changed;

    public ClientState Current => _current;

    /// <summary>Has to be called whenever a part of the client has changed.</summary>
    public void Refresh()
    {
        lock (_gate)
        {
            var state = build(_current);
            if (state == _current)
            {
                return;
            }

            _current = state;
            if (_isTelling)
            {
                return;
            }

            _isTelling = true;
        }

        ThreadPool.UnsafeQueueUserWorkItem(static store => store.Tell(), this, preferLocal: false);
    }

    private void Tell()
    {
        ClientState? told = null;
        while (true)
        {
            lock (_gate)
            {
                if (_current == told)
                {
                    _isTelling = false;
                    return;
                }

                told = _current;
            }

            try
            {
                Changed?.Invoke(told);
            }
            catch (Exception exception)
            {
                // A mistake in the user interface must not stop the camera.
                log.Error("A handler of StateChanged failed", exception);
            }
        }
    }
}
