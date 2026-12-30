namespace PhoneWebcam.Simulator;

/// <summary>The cable between a simulated phone and the PC. It starts plugged in.</summary>
/// <param name="phonePort">The port that the PC sees on the phone. In reality, the phone listens wherever this PC had a free port.</param>
/// <param name="changed">Called when the adb server has something new to tell.</param>
internal sealed class UsbCable(string serial, SimulatedPhone phone, int phonePort, Action changed)
{
    public const string Allowed = "device";
    public const string NotAllowed = "unauthorized";

    private volatile CancellationTokenSource _connections = new();
    private volatile string? _state = Allowed;

    public string Serial => serial;

    public SimulatedPhone Phone => phone;

    public int PhonePort => phonePort;

    /// <summary>What adb calls the state of the phone. Null if the cable is not plugged in.</summary>
    public string? State
    {
        get => _state;
        set
        {
            _state = value;
            Interlocked.Exchange(ref _connections, new CancellationTokenSource()).Cancel();
            changed();
        }
    }

    /// <summary>Ends all connections through the cable as soon as its state changes.</summary>
    public CancellationToken Broken => _connections.Token;
}
