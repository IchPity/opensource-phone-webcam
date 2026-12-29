namespace PhoneWebcam.Core.Session;

/// <summary>How long each side waits for the other, see "Session" in protocol/PROTOCOL.md. Tests use shorter times.</summary>
internal sealed record SessionLimits
{
    /// <summary>TLS handshake and hello.</summary>
    public TimeSpan Greeting { get; init; } = TimeSpan.FromSeconds(10);

    public TimeSpan Pairing { get; init; } = TimeSpan.FromSeconds(90);

    /// <summary>Without any message for this long, the connection is lost.</summary>
    public TimeSpan Silence { get; init; } = TimeSpan.FromSeconds(6);

    public TimeSpan PingInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>For the last message to reach the other side.</summary>
    public TimeSpan Goodbye { get; init; } = TimeSpan.FromSeconds(1);
}
