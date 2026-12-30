using System.Net.Sockets;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Core.Video;

namespace PhoneWebcam.Core.Client;

/// <summary>What is known about a connection. Replaced as a whole on every change.</summary>
internal sealed record LinkState
{
    /// <summary>Set as soon as a phone has answered.</summary>
    public PhoneInfo? Phone { get; init; }

    public PairingPrompt? Pairing { get; init; }

    public Capabilities? Capabilities { get; init; }

    public StreamSettings? Settings { get; init; }

    public PhoneStatus? Status { get; init; }

    /// <summary>Numbers for the last second. Null if no picture has arrived in it.</summary>
    public Statistics? Statistics { get; init; }

    /// <summary>Pictures are arriving.</summary>
    public bool IsStreaming { get; init; }

    /// <summary>The phone has accepted this PC and told everything about itself.</summary>
    public bool IsEstablished => Status is not null;
}

/// <summary>What all connections of a client have in common.</summary>
/// <param name="Paired">Called when a new phone has been paired.</param>
internal sealed record LinkContext(
    ClientSetup Setup,
    PictureHub Pictures,
    PhoneDirectory Directory,
    Log Log,
    Action Changed,
    Action Paired);

/// <summary>One connection to a phone, from opening the route to the end, with everything that arrives through it.</summary>
internal sealed class PhoneLink : ISessionListener
{
    private static readonly TimeSpan KeyFramePause = TimeSpan.FromMilliseconds(500);

    /// <summary>Without a picture for this long, the video does not count as running any more.</summary>
    private static readonly TimeSpan PictureTimeout = TimeSpan.FromSeconds(3);

    private readonly LinkContext _context;
    private readonly PhoneSession _session;
    private readonly VideoReceiver _video;
    private readonly VideoStatistics _statistics = new();
    private readonly CancellationTokenSource _opening = new();
    private readonly Lock _gate = new();
    private readonly Lock _showing = new();
    private volatile LinkState _state = new();
    private bool _isVideoWanted;
    private long _lastKeyFrameRequest;
    private long _lastPicture;

    public PhoneLink(PhoneRoute route, SessionTarget target, DeviceIdentity identity, LinkContext context)
    {
        _context = context;
        Route = route;
        _video = new VideoReceiver(context.Pictures.Pool, context.Log);
        _session = new PhoneSession(target, identity, Environment.MachineName, context.Setup.Limits, this, context.Log);
        Completion = Task.Run(RunAsync);
        _ = Completion.ContinueWith(_ => context.Changed(), TaskScheduler.Default);
    }

    public PhoneRoute Route { get; }

    public LinkState State => _state;

    /// <summary>Why the connection has ended. Null if this side wanted it.</summary>
    public Task<ConnectionProblem?> Completion { get; }

    public void SetVideoWanted(bool isWanted)
    {
        lock (_showing)
        {
            if (_isVideoWanted && !isWanted)
            {
                // Whoever opens the camera next must not see the last picture of this time.
                _context.Pictures.Clear();
            }

            _isVideoWanted = isWanted;
        }

        _session.SetVideoWanted(isWanted);
    }

    public void ChangeSettings(SettingsChange change) => _session.ChangeSettings(change);

    public void AnswerPairing(bool codesMatch) => _session.AnswerPairing(codesMatch);

    /// <param name="reason">One of <see cref="ByeReason"/>.</param>
    public void Close(string reason)
    {
        _opening.Cancel();
        _session.Close(reason);
    }

    /// <summary>Has to be called about once per second.</summary>
    public void UpdateStatistics()
    {
        var roundTrip = _session.RoundTripMs;
        Statistics? statistics;
        lock (_statistics)
        {
            statistics = _statistics.Summarize(roundTrip);
        }

        var isStreaming = Environment.TickCount64 - Interlocked.Read(ref _lastPicture) < PictureTimeout.TotalMilliseconds;
        Change(state => state with { Statistics = statistics, IsStreaming = state.IsStreaming && isStreaming });
    }

    bool ISessionListener.IsPaired(byte[] fingerprint) => _context.Directory.IsPaired(fingerprint);

    void ISessionListener.OnGreeting(PhoneInfo phone) => Change(state => state with { Phone = phone });

    void ISessionListener.OnPairingCode(string code) => Change(state => state with
    {
        Pairing = new PairingPrompt(state.Phone!.Name, code, Route.Link, ConfirmHere: Route.Link == Link.WiFi),
    });

    void ISessionListener.OnPaired(PhoneInfo phone)
    {
        _context.Directory.Pair(phone);
        _context.Paired();
    }

    void ISessionListener.OnPhoneState(Capabilities capabilities, StreamSettings settings, PhoneStatus status)
    {
        if (!_state.IsEstablished)
        {
            _context.Directory.Used(_state.Phone!, Route);
        }

        Change(state => state with { Pairing = null, Capabilities = capabilities, Settings = settings, Status = status });
    }

    void ISessionListener.OnVideo(VideoFrame frame, long? captureTime)
    {
        var picture = _video.Receive(frame, captureTime ?? 0);
        if (_video.IsWaitingForKeyFrame && Environment.TickCount64 - _lastKeyFrameRequest > KeyFramePause.TotalMilliseconds)
        {
            _lastKeyFrameRequest = Environment.TickCount64;
            _session.RequestKeyFrame();
        }

        lock (_statistics)
        {
            _statistics.Add(frame, picture, _video.Lost);
        }

        if (picture is not null && Show(picture))
        {
            Interlocked.Exchange(ref _lastPicture, Environment.TickCount64);
            if (!_state.IsStreaming)
            {
                Change(state => state with { IsStreaming = true });
            }
        }
    }

    /// <returns>False if nobody wants pictures any more. This one was still on its way then.</returns>
    private bool Show(PictureBuffer picture)
    {
        lock (_showing)
        {
            if (_isVideoWanted)
            {
                _context.Pictures.Publish(picture);
                return true;
            }
        }

        picture.Release();
        return false;
    }

    private async Task<ConnectionProblem?> RunAsync()
    {
        try
        {
            await using var transport = await Route.OpenAsync(_opening.Token).ConfigureAwait(false);
            return await _session.RunAsync(transport).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (SocketException exception)
        {
            _context.Log.Info($"Cannot connect over {Route.Link}: {Log.Describe(exception)}");
            return exception.SocketErrorCode == SocketError.AccessDenied
                ? ConnectionProblem.LocalNetworkBlocked
                : ConnectionProblem.Unreachable;
        }
        catch (Exception exception)
        {
            // Whatever happens in here must not end the program. The next attempt starts from scratch.
            _context.Log.Error("A connection failed", exception);
            return ConnectionProblem.Internal;
        }
        finally
        {
            _video.Dispose();
        }
    }

    private void Change(Func<LinkState, LinkState> change)
    {
        lock (_gate)
        {
            _state = change(_state);
        }

        _context.Changed();
    }
}
