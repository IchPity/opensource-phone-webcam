using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Storage;

namespace PhoneWebcam.Simulator;

/// <summary>The connection to one PC: first the greeting, then pairing if necessary, then the session.</summary>
internal sealed class PcConnection(Socket socket, SimulatedPhone phone, DeviceIdentity identity, PhoneOptions options)
{
    private enum Phase
    {
        Greeting,
        Pairing,
        Session,
        Ended,
    }

    private readonly CancellationTokenSource _reading = new();
    private MessageSender? _sender;
    private volatile Phase _phase = Phase.Greeting;
    private byte[] _commitment = [];
    private byte[]? _phoneNonce;

    public byte[] Fingerprint { get; private set; } = [];

    public string PcName { get; private set; } = "";

    public bool IsSession => _phase == Phase.Session;

    /// <summary>Messages that the link has not taken yet.</summary>
    public int Waiting => _sender?.Waiting ?? 0;

    public void Send(object message) => _sender?.Send(message);

    public void Send(VideoFrame frame) => _sender?.Send(frame.ToMessage());

    public void Send(SoundBlock sound) => _sender?.Send(sound.ToMessage());

    /// <summary>Says good-bye with a last message.</summary>
    public void End(object lastMessage)
    {
        if (_phase != Phase.Ended)
        {
            _phase = Phase.Ended;
            Send(lastMessage);
            _reading.Cancel();
        }
    }

    /// <summary>Cuts the connection without a word.</summary>
    public void Drop()
    {
        _phase = Phase.Ended;
        socket.Close(0);
    }

    public void StartSession()
    {
        _phase = Phase.Session;
        _reading.CancelAfter(options.Limits.Silence);
    }

    public async Task RunAsync()
    {
        try
        {
            await using var transport = new NetworkStream(socket, ownsSocket: true);
            _reading.CancelAfter(options.Limits.Greeting);
            await using var tls = await SecureLink.AcceptAsync(transport, identity, _reading.Token);
            await TalkAsync(tls);
        }
        catch (Exception exception) when (exception is IOException or SocketException or AuthenticationException
                                              or OperationCanceledException or ProtocolException or ObjectDisposedException)
        {
            // Over USB, the PC looks now and then which phone is there, and leaves without a word.
            if (PcName.Length > 0 || exception is not IOException)
            {
                phone.Report(exception is ProtocolException
                    ? $"Connection closed: {exception.Message}"
                    : $"Connection closed: {Log.Describe(exception)}");
            }
        }
        finally
        {
            _phase = Phase.Ended;
            phone.OnClosed(this);
        }
    }

    private async Task TalkAsync(SslStream tls)
    {
        Fingerprint = SecureLink.PeerFingerprint(tls);
        _sender = new MessageSender(tls, CancellationToken.None);
        var reader = new MessageReader(tls);
        try
        {
            Greet(ControlCodec.Parse((await reader.ReadAsync(_reading.Token)).Payload) as Hello
                  ?? throw new ProtocolException("The PC did not say hello"));
            while (_phase != Phase.Ended)
            {
                Handle(await reader.ReadAsync(_reading.Token));
            }
        }
        catch (OperationCanceledException) when (_phase is Phase.Pairing or Phase.Ended)
        {
            // Only pairing has an answer for a PC, or a user, that took too long.
            End(new PairResult(false, PairFailure.Timeout));
        }
        finally
        {
            phone.OnClosed(this);
            await FinishAsync();
        }
    }

    /// <summary>Waits until the PC has read everything. Closing the connection earlier could destroy the last message.</summary>
    private async Task FinishAsync()
    {
        await _sender!.FinishAsync(options.Limits.Goodbye);
        if (socket.Connected)
        {
            socket.Shutdown(SocketShutdown.Send);
            using var patience = new CancellationTokenSource(options.Limits.Goodbye);
            var rest = new byte[4096];
            while (await socket.ReceiveAsync(rest, patience.Token) > 0)
            {
            }
        }
    }

    private void Greet(Hello hello)
    {
        PcName = ForeignText.Clean(hello.Name);
        var isPaired = phone.IsPaired(this);
        Send(new Hello(options.Versions, options.Name, "1.0.0", "Simulator", "Windows", isPaired));
        if (!options.Versions.Overlaps(hello.Protocol))
        {
            Fail(ErrorCode.IncompatibleVersion, "No common version");
        }
        else if (phone.IsBusy(this))
        {
            Fail(ErrorCode.Busy, "Another PC is connected");
        }
        else if (isPaired)
        {
            phone.StartSession(this);
        }
        else
        {
            _phase = Phase.Pairing;
            _reading.CancelAfter(options.Limits.Pairing);
        }
    }

    private void Handle(RawMessage raw)
    {
        if (IsSession)
        {
            _reading.CancelAfter(options.Limits.Silence);
        }

        if (raw.Kind != MessageKind.Control)
        {
            return;
        }

        object? message;
        try
        {
            message = ControlCodec.Parse(raw.Payload);
        }
        catch (ProtocolException exception)
        {
            var error = new ErrorReport(ErrorCode.BadMessage, exception.Message, Fatal: !IsSession);
            if (IsSession)
            {
                Send(error);
            }
            else
            {
                End(error);
            }

            return;
        }

        switch (message)
        {
            case Ping ping:
                Send(new Pong(ping.Id, ping.Time, PhoneClock.Now + SimulatedPhone.ClockOffset));
                break;
            case Bye bye:
                _phase = Phase.Ended;
                phone.OnBye(this, bye.Reason);
                break;
            case PairRequest request:
                RequestPairing(request);
                break;
            case PairReveal reveal:
                Reveal(reveal);
                break;
            case null or Pong or ErrorReport:
                break;
            default:
                if (IsSession)
                {
                    phone.OnRequest(this, message);
                }
                else
                {
                    Fail(ErrorCode.NotPaired, "Pair this PC first");
                }

                break;
        }
    }

    private void Fail(string code, string text)
    {
        phone.Report($"Refused {PcName}: {code}");
        End(new ErrorReport(code, text, Fatal: true));
    }

    private void RequestPairing(PairRequest request)
    {
        if (!phone.EnterPairing(this))
        {
            Fail(ErrorCode.NotPaired, "Open the app on the phone for pairing");
        }
        else if (request is { Method: PairMethod.Code, Commitment: { } commitment })
        {
            _commitment = commitment;
            _phoneNonce = PairingCrypto.NewSecret();
            Send(new PairChallenge(_phoneNonce));
        }
        else if (request is { Method: PairMethod.Qr, Proof: { } proof })
        {
            phone.CheckInvitation(this, proof);
        }
        else
        {
            Fail(ErrorCode.BadMessage, "Malformed pair_request");
        }
    }

    private void Reveal(PairReveal reveal)
    {
        if (_phoneNonce is not { } phoneNonce)
        {
            Fail(ErrorCode.BadMessage, "pair_reveal without pair_request");
            return;
        }

        _phoneNonce = null;
        var commitment = PairingCrypto.Commitment(Fingerprint, identity.Fingerprint, reveal.Nonce);
        if (!CryptographicOperations.FixedTimeEquals(commitment, _commitment))
        {
            Fail(ErrorCode.PairingFailed, "The nonce does not match the commitment");
            return;
        }

        phone.AskUser(this, PairingCrypto.Code(Fingerprint, identity.Fingerprint, reveal.Nonce, phoneNonce));
    }
}
