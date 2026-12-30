using System.Security.Authentication;
using System.Security.Cryptography;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Storage;

namespace PhoneWebcam.Core.Session;

/// <summary>What a connection is for.</summary>
internal sealed record SessionTarget(Link Link)
{
    /// <summary>The phone that has to answer. Null if the user typed in an address, where any phone may be.</summary>
    public byte[]? Fingerprint { get; init; }

    /// <summary>Whether a phone may be paired. Only if the user asked for this connection.</summary>
    public bool MayPair { get; init; }

    /// <summary>The secret of the QR code that the phone may have scanned.</summary>
    public byte[]? InvitationSecret { get; init; }
}

/// <param name="Name">Safe to show, but possibly empty.</param>
internal sealed record PhoneInfo(byte[] Fingerprint, string Name, string? Model);

/// <summary>
/// Learns what happens in a session. All calls come one after the other and must not block for long.
/// They come while the session is locked: whoever holds a lock that these methods need must not call the session.
/// </summary>
internal interface ISessionListener
{
    /// <summary>Whether this PC trusts the phone.</summary>
    bool IsPaired(byte[] fingerprint);

    /// <summary>The phone has introduced itself.</summary>
    void OnGreeting(PhoneInfo phone);

    /// <summary>The user has to compare this code with the one on the phone.</summary>
    void OnPairingCode(string code);

    /// <summary>The phone is to be trusted from now on.</summary>
    void OnPaired(PhoneInfo phone);

    /// <summary>The session is open, or something has changed on the phone.</summary>
    void OnPhoneState(Capabilities capabilities, StreamSettings settings, PhoneStatus status);

    /// <param name="captureTime">In microseconds on the clock of this PC. Null as long as the clock of the phone is unknown.</param>
    void OnVideo(VideoFrame frame, long? captureTime);

    /// <summary>Only comes while sound is wanted. Same time as for <see cref="OnVideo"/>.</summary>
    void OnSound(SoundBlock sound, long? captureTime);
}

/// <summary>One connection to a phone, from the TLS handshake to the end. See "Session" and "Pairing" in protocol/PROTOCOL.md.</summary>
internal sealed class PhoneSession(
    SessionTarget target,
    DeviceIdentity identity,
    string pcName,
    SessionLimits limits,
    ISessionListener listener,
    Log log)
{
    private enum PairingStep
    {
        None,
        WaitingForProof,
        WaitingForChallenge,
        WaitingForPhoneUser,
        WaitingForUserHere,
    }

    /// <summary>The phone ends the conversation, or there is nothing to talk about.</summary>
    private sealed class EndException(ConnectionProblem problem) : Exception
    {
        public ConnectionProblem Problem { get; } = problem;
    }

    // Protects the fields below against the user, who acts while messages arrive.
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _reading = new();
    private readonly PhoneClock _clock = new();
    private MessageSender? _sender;
    private byte[] _fingerprint = [];

    /// <summary>Set by the hello of the phone.</summary>
    private PhoneInfo? _phone;
    private PairingStep _pairing;
    private long _pairingEnd;
    private byte[] _nonce = [];
    private bool _isConfirmedHere;

    /// <summary>The phone considers this PC to be in a session, so both sides have to give signs of life.</summary>
    private bool _isOpenOnPhone;
    private long _nextPing;

    /// <summary>The pairing is complete on both sides.</summary>
    private bool _isTrusted;
    private bool _isClosing;
    private ConnectionProblem? _closingProblem;
    private bool _hasComplained;
    private bool _isVideoWanted;
    private bool _isSoundWanted;
    private Capabilities? _capabilities;
    private StreamSettings? _settings;
    private PhoneStatus? _status;

    public double? RoundTripMs
    {
        get
        {
            lock (_gate)
            {
                return _clock.RoundTripMs;
            }
        }
    }

    /// <summary>What it means when the connection breaks. Until the phone has said hello, there may be no phone at all.</summary>
    private ConnectionProblem Breakdown =>
        _phone is not null ? ConnectionProblem.LinkLost :
        target.Link == Link.Usb ? ConnectionProblem.AppNotOn : ConnectionProblem.Unreachable;

    /// <summary>Talks to the phone until the connection ends.</summary>
    /// <returns>Why it ended. Null if the user wanted it.</returns>
    public async Task<ConnectionProblem?> RunAsync(Stream transport)
    {
        try
        {
            _reading.CancelAfter(limits.Greeting);
            await using var tls = await SecureLink.ConnectAsync(transport, identity, _reading.Token).ConfigureAwait(false);
            _fingerprint = SecureLink.PeerFingerprint(tls);
            if (target.Fingerprint is { } expected && !expected.AsSpan().SequenceEqual(_fingerprint))
            {
                log.Info("Another phone answered");
                return ConnectionProblem.Unreachable;
            }

            var sender = new MessageSender(tls, CancellationToken.None);
            using var watching = new CancellationTokenSource();
            var watch = WatchAsync(watching.Token);
            try
            {
                Open(sender);
                var reader = new MessageReader(tls);
                while (true)
                {
                    Receive(await reader.ReadAsync(_reading.Token).ConfigureAwait(false));
                }
            }
            finally
            {
                await watching.CancelAsync().ConfigureAwait(false);
                await watch.ConfigureAwait(false);
                await sender.FinishAsync(limits.Goodbye).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is EndException or ProtocolException or IOException or AuthenticationException
                                              or OperationCanceledException or ObjectDisposedException)
        {
            lock (_gate)
            {
                return _isClosing ? _closingProblem : Explain(exception);
            }
        }
    }

    /// <summary>Asks for video, or tells the phone that nobody is watching. Can be called at any time.</summary>
    public void SetVideoWanted(bool isWanted)
    {
        lock (_gate)
        {
            if (_isVideoWanted != isWanted)
            {
                _isVideoWanted = isWanted;
                SendIfTrusted(isWanted ? new StartStream() : new StopStream());
            }
        }
    }

    /// <summary>Asks for sound, or tells the phone that nobody is listening. Can be called at any time.</summary>
    public void SetSoundWanted(bool isWanted)
    {
        lock (_gate)
        {
            if (_isSoundWanted != isWanted)
            {
                _isSoundWanted = isWanted;
                SendIfTrusted(isWanted ? new StartSound() : new StopSound());
            }
        }
    }

    public void RequestKeyFrame() => SendIfTrusted(new KeyFrameRequest());

    public void ChangeSettings(SettingsChange change) => SendIfTrusted(new SettingsRequest(change));

    /// <summary>The user has compared the codes here on the PC.</summary>
    public void AnswerPairing(bool codesMatch)
    {
        lock (_gate)
        {
            if (_pairing is not (PairingStep.WaitingForPhoneUser or PairingStep.WaitingForUserHere))
            {
                return;
            }

            _isConfirmedHere = codesMatch;
            if (!codesMatch)
            {
                Close(ByeReason.Unpaired, ConnectionProblem.PairingRejected);
            }
            else if (_pairing == PairingStep.WaitingForUserHere)
            {
                Trust();
            }
        }
    }

    /// <summary>Says good-bye and ends the connection within a moment.</summary>
    /// <param name="problem">What <see cref="RunAsync"/> returns.</param>
    public void Close(string reason, ConnectionProblem? problem = null)
    {
        lock (_gate)
        {
            // The phone must not keep a pairing that was never completed here.
            HangUp(new Bye(_pairing == PairingStep.None ? reason : ByeReason.Unpaired), problem);
        }
    }

    private void HangUp(object lastMessage, ConnectionProblem? problem)
    {
        if (_isClosing)
        {
            return;
        }

        _isClosing = true;
        _closingProblem = problem;
        if (_sender is null)
        {
            _reading.Cancel();
            return;
        }

        // Reading goes on until the phone hangs up. Closing a connection with unread data destroys the last message.
        _sender.Send(lastMessage);
        _reading.CancelAfter(limits.Goodbye);
    }

    private void Open(MessageSender sender)
    {
        lock (_gate)
        {
            _reading.Token.ThrowIfCancellationRequested();
            _sender = sender;
            sender.Send(new Hello(VersionRange.Supported, pcName, AppInfo.Version));
        }
    }

    private void SendIfTrusted(object message)
    {
        lock (_gate)
        {
            if (_isTrusted && !_isClosing)
            {
                _sender!.Send(message);
            }
        }
    }

    private ConnectionProblem Explain(Exception exception)
    {
        if (exception is EndException end)
        {
            return end.Problem;
        }

        log.Info($"The connection broke: {(exception is ProtocolException ? exception.Message : Log.Describe(exception))}");
        return Breakdown;
    }

    private void Receive(RawMessage raw)
    {
        try
        {
            if (raw.Kind is MessageKind.Video or MessageKind.Audio)
            {
                HandleMedia(raw);
                return;
            }

            lock (_gate)
            {
                if (_isClosing)
                {
                    return;
                }

                if (_isOpenOnPhone)
                {
                    _reading.CancelAfter(limits.Silence);
                }

                Handle(raw);
            }
        }
        catch (ProtocolException exception)
        {
            Refuse(exception);
        }
    }

    /// <summary>Answers a message that breaks the rules. In a session the next one may be better, before that it is the end.</summary>
    private void Refuse(ProtocolException exception)
    {
        if (!_hasComplained)
        {
            _hasComplained = true;
            log.Warning($"The phone breaks the protocol: {exception.Message}");
        }

        lock (_gate)
        {
            var error = new ErrorReport(ErrorCode.BadMessage, exception.Message, Fatal: !_isTrusted);
            if (_isTrusted)
            {
                _sender!.Send(error);
            }
            else
            {
                HangUp(error, _phone is null ? Breakdown : ConnectionProblem.Internal);
            }
        }
    }

    private void HandleMedia(RawMessage raw)
    {
        lock (_gate)
        {
            if (_isClosing)
            {
                return;
            }

            if (!_isTrusted)
            {
                throw new ProtocolException("Picture or sound before the session");
            }

            _reading.CancelAfter(limits.Silence);

            // The phone may not know yet that nobody wants this any more.
            if (!(raw.Kind == MessageKind.Video ? _isVideoWanted : _isSoundWanted))
            {
                return;
            }
        }

        // Decoding takes a while, and nobody has to wait for it.
        if (raw.Kind == MessageKind.Video)
        {
            var frame = VideoFrame.Parse(raw);
            listener.OnVideo(frame, frame.CaptureTime - _clock.Offset);
        }
        else
        {
            var sound = SoundBlock.Parse(raw);
            listener.OnSound(sound, sound.CaptureTime - _clock.Offset);
        }
    }

    private void Handle(RawMessage raw)
    {
        if (raw.Kind != MessageKind.Control)
        {
            if (!_isOpenOnPhone)
            {
                throw new ProtocolException("Unknown kind of message before the session");
            }

            return;
        }

        var message = ControlCodec.Parse(raw.Payload);
        if (_phone is null)
        {
            Greet(message);
        }
        else if (message is not null)
        {
            Handle(message);
        }
    }

    private void Greet(object? message)
    {
        if (message is ErrorReport { Fatal: true } error)
        {
            throw new EndException(ProblemOf(error));
        }

        if (message is not Hello hello)
        {
            throw new ProtocolException("The first message is not hello");
        }

        if (!VersionRange.Supported.Overlaps(hello.Protocol))
        {
            throw new EndException(hello.Protocol.Max < VersionRange.Supported.Min
                ? ConnectionProblem.PhoneAppTooOld
                : ConnectionProblem.ThisAppTooOld);
        }

        var model = ForeignText.Clean(hello.Model);
        _phone = new PhoneInfo(_fingerprint, ForeignText.Clean(hello.Name), model.Length > 0 ? model : null);
        listener.OnGreeting(_phone);
        if (hello.Paired == true)
        {
            BeginSession();
        }
        else
        {
            _reading.CancelAfter(Timeout.InfiniteTimeSpan);
        }

        if (_isOpenOnPhone && listener.IsPaired(_fingerprint))
        {
            Trust();
        }
        else if (target.MayPair)
        {
            StartPairing();
        }
        else
        {
            throw new EndException(ConnectionProblem.Unpaired);
        }
    }

    private void Handle(object message)
    {
        switch (message)
        {
            case Ping ping:
                _sender!.Send(new Pong(ping.Id, ping.Time, PhoneClock.Now));
                break;
            case Pong pong:
                _clock.Add(pong, PhoneClock.Now);
                break;
            case Capabilities capabilities:
                _capabilities = capabilities;
                ReportState();
                break;
            case SettingsReport report:
                _settings = report.Settings;
                ReportState();
                break;
            case PhoneStatus status:
                _status = status;
                ReportState();
                break;
            case PairChallenge challenge:
                ShowCode(challenge);
                break;
            case PairResult result:
                FinishPairing(result);
                break;
            case ErrorReport error:
                log.Info($"The phone reports: {Known(error.Code)}{(error.Fatal ? ", and gives up" : "")}");
                if (error.Fatal)
                {
                    throw new EndException(ProblemOf(error));
                }

                break;
            case Bye bye:
                log.Info($"The phone says good-bye: {Known(bye.Reason)}");
                throw new EndException(bye.Reason switch
                {
                    ByeReason.Off => ConnectionProblem.SwitchedOff,
                    ByeReason.Unpaired => ConnectionProblem.Unpaired,

                    // This includes "replaced": another program uses the identity of this PC.
                    // Reconnecting by itself would only start a fight over the phone.
                    _ => ConnectionProblem.DisconnectedByPhone,
                });
        }
    }

    private void ReportState()
    {
        if (_isTrusted && (_capabilities, _settings, _status) is ({ } capabilities, { } settings, { } status))
        {
            listener.OnPhoneState(capabilities, settings, status);
        }
    }

    private void StartPairing()
    {
        _pairingEnd = PhoneClock.Now + (long)limits.Pairing.TotalMicroseconds;
        if (target.InvitationSecret is { } secret && _pairing == PairingStep.None)
        {
            _pairing = PairingStep.WaitingForProof;
            var proof = PairingCrypto.PcProof(secret, identity.Fingerprint, _phone!.Fingerprint);
            _sender!.Send(new PairRequest(PairMethod.Qr, Proof: proof));
        }
        else
        {
            _pairing = PairingStep.WaitingForChallenge;
            _nonce = PairingCrypto.NewSecret();
            var commitment = PairingCrypto.Commitment(identity.Fingerprint, _phone!.Fingerprint, _nonce);
            _sender!.Send(new PairRequest(PairMethod.Code, commitment));
        }
    }

    private void ShowCode(PairChallenge challenge)
    {
        if (_pairing != PairingStep.WaitingForChallenge)
        {
            throw new ProtocolException("Unexpected pair_challenge");
        }

        _pairing = PairingStep.WaitingForPhoneUser;
        _sender!.Send(new PairReveal(_nonce));
        listener.OnPairingCode(PairingCrypto.Code(identity.Fingerprint, _phone!.Fingerprint, _nonce, challenge.Nonce));
    }

    private void FinishPairing(PairResult result)
    {
        switch (_pairing)
        {
            case PairingStep.WaitingForProof when result.Ok:
                var proof = PairingCrypto.PhoneProof(target.InvitationSecret!, identity.Fingerprint, _phone!.Fingerprint);
                if (!CryptographicOperations.FixedTimeEquals(proof, result.Proof))
                {
                    throw new EndException(ConnectionProblem.PairingFailed);
                }

                BeginSession();
                Trust();
                break;

            // This phone has not scanned the code, for example because the user typed in its address instead.
            case PairingStep.WaitingForProof when result.Reason is PairFailure.Expired or PairFailure.Mismatch:
                StartPairing();
                break;

            case PairingStep.WaitingForPhoneUser when result.Ok:
                BeginSession();
                if (target.Link == Link.Usb || _isConfirmedHere)
                {
                    Trust();
                }
                else
                {
                    _pairing = PairingStep.WaitingForUserHere;
                    _pairingEnd = PhoneClock.Now + (long)limits.Pairing.TotalMicroseconds;
                }

                break;

            case PairingStep.WaitingForProof or PairingStep.WaitingForPhoneUser:
                throw new EndException(result.Reason switch
                {
                    PairFailure.Rejected => ConnectionProblem.PairingRejected,
                    PairFailure.Timeout => ConnectionProblem.PairingTimedOut,
                    _ => ConnectionProblem.PairingFailed,
                });

            default:
                throw new ProtocolException("Unexpected pair_result");
        }
    }

    /// <summary>For the phone, the session has begun. The first ping goes out at once, to know the age of the first picture.</summary>
    private void BeginSession()
    {
        _isOpenOnPhone = true;
        _reading.CancelAfter(limits.Silence);
        SendPing();
    }

    private void SendPing() => _sender!.Send(new Ping(_nextPing++, PhoneClock.Now));

    /// <summary>From here on the phone belongs to this PC: it is stored, may send video and gets our wishes.</summary>
    private void Trust()
    {
        _isTrusted = true;
        if (_pairing != PairingStep.None)
        {
            _pairing = PairingStep.None;
            listener.OnPaired(_phone!);
        }

        if (_isVideoWanted)
        {
            _sender!.Send(new StartStream());
        }

        if (_isSoundWanted)
        {
            _sender!.Send(new StartSound());
        }

        ReportState();
    }

    /// <summary>Gives signs of life and watches the time for pairing.</summary>
    private async Task WatchAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(limits.PingInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                lock (_gate)
                {
                    if (_isOpenOnPhone && !_isClosing)
                    {
                        SendPing();
                    }

                    if (_pairing != PairingStep.None && PhoneClock.Now > _pairingEnd)
                    {
                        Close(ByeReason.Unpaired, ConnectionProblem.PairingTimedOut);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The connection is over.
        }
    }

    private ConnectionProblem ProblemOf(ErrorReport error) => error.Code switch
    {
        ErrorCode.Busy => ConnectionProblem.Busy,
        ErrorCode.NotPaired => _pairing == PairingStep.None ? ConnectionProblem.Unpaired : ConnectionProblem.PhoneNotReadyForPairing,
        ErrorCode.PairingRejected => ConnectionProblem.PairingRejected,
        ErrorCode.PairingFailed => ConnectionProblem.PairingFailed,
        _ => ConnectionProblem.Internal,
    };

    // The log only gets words of the protocol. A phone could send anything, also private things.
    private static string Known(string word) =>
        word is ErrorCode.IncompatibleVersion or ErrorCode.BadMessage or ErrorCode.NotPaired or ErrorCode.PairingRejected
            or ErrorCode.PairingFailed or ErrorCode.Busy or ErrorCode.UnsupportedSetting or ErrorCode.Internal
            or ByeReason.User or ByeReason.Off or ByeReason.Replaced or ByeReason.Unpaired
            ? word
            : "an unknown word";
}
