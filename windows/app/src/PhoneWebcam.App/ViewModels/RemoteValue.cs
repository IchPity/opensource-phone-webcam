namespace PhoneWebcam.App.ViewModels;

/// <summary>
/// A setting that changes here at once, while the phone has the last word.
/// Fast changes, for example from a slider, are sent at a steady rate. Older answers of the phone do not
/// move the value back while a newer one is on its way.
/// </summary>
public sealed class RemoteValue<T> : Observable
{
    public static readonly TimeSpan SendInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>How long the phone may take to confirm a change before its own value counts again.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(1.5);

    private readonly Action<T> _send;
    private readonly Func<T, T, bool> _same;
    private readonly ITimer _sendTimer;
    private readonly ITimer _patienceTimer;
    private T _value;
    private T _phoneValue;
    private bool _waitingForPhone;
    private bool _sentRecently;
    private bool _hasUnsentChange;

    public RemoteValue(UiThread ui, T initial, Action<T> send, Func<T, T, bool>? same = null)
    {
        _send = send;
        _same = same ?? EqualityComparer<T>.Default.Equals;
        _value = _phoneValue = initial;
        _sendTimer = ui.CreateTimer(OnSendIntervalElapsed);
        _patienceTimer = ui.CreateTimer(OnPatienceElapsed);
    }

    /// <summary>Set by the user. What the phone reports arrives through <see cref="Update"/>.</summary>
    public T Value
    {
        get => _value;
        set
        {
            if (Set(ref _value, value))
            {
                _waitingForPhone = true;
                Send();
            }
        }
    }

    public void Update(T phoneValue)
    {
        _phoneValue = phoneValue;
        if (_same(phoneValue, _value))
        {
            _waitingForPhone = false;
        }
        else if (!_waitingForPhone)
        {
            Set(ref _value, phoneValue, nameof(Value));
        }
    }

    private void Send()
    {
        if (_sentRecently)
        {
            _hasUnsentChange = true;
            return;
        }

        _sentRecently = true;
        _hasUnsentChange = false;
        _sendTimer.Change(SendInterval, Timeout.InfiniteTimeSpan);
        _patienceTimer.Change(Patience, Timeout.InfiniteTimeSpan);
        _send(_value);
    }

    private void OnSendIntervalElapsed()
    {
        _sentRecently = false;
        if (_hasUnsentChange)
        {
            Send();
        }
    }

    private void OnPatienceElapsed()
    {
        _waitingForPhone = false;
        Update(_phoneValue);
    }
}
