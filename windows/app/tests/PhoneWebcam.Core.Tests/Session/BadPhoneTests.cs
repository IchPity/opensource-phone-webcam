using System.Net;
using System.Net.Sockets;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Session;

/// <summary>The PC side against phones that are broken, malicious, or just at an inconvenient moment.</summary>
public sealed class BadPhoneTests : IDisposable
{
    private static readonly string AnyProof = new('A', 43);
    private static readonly SessionLimits Impatient = new()
    {
        Greeting = TimeSpan.FromSeconds(1),
        Pairing = TimeSpan.FromSeconds(1),
        Silence = TimeSpan.FromSeconds(1),
        PingInterval = TimeSpan.FromMilliseconds(100),
    };

    private readonly TemporaryFolder _pcFolder = new();
    private readonly TemporaryFolder _phoneFolder = new();
    private readonly DeviceIdentity _pcIdentity;
    private readonly DeviceIdentity _phoneIdentity;
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    public BadPhoneTests()
    {
        _pcIdentity = DeviceIdentity.LoadOrCreate(_pcFolder.Path);
        _phoneIdentity = DeviceIdentity.LoadOrCreate(_phoneFolder.Path);
        _listener.Start();
    }

    public void Dispose()
    {
        _listener.Dispose();
        _pcIdentity.Dispose();
        _phoneIdentity.Dispose();
        _pcFolder.Dispose();
        _phoneFolder.Dispose();
    }

    [Fact]
    public async Task Leaving_before_the_phone_has_answered_does_not_cost_the_pairing()
    {
        var pc = Connect(Link.WiFi, isPaired: true);
        await using var phone = await AcceptAsync();
        await phone.HearAsync("hello");

        pc.Session.Close(ByeReason.User);
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: true) + "\n" + ScriptedPhone.State);

        Assert.Contains("\"reason\":\"user\"", await phone.HearAsync("bye"));
        await phone.DisposeAsync();
        Assert.Null(await pc.Ended);
        Assert.DoesNotContain(phone.Heard, text => text.Contains("\"start\""));
    }

    [Fact]
    public async Task Leaving_while_pairing_takes_the_pairing_back()
    {
        var pc = Connect(Link.Usb, isPaired: false);
        await using var phone = await AcceptAsync();
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: false));
        await phone.HearAsync("pair_request");

        pc.Session.Close(ByeReason.User);

        Assert.Contains("\"reason\":\"unpaired\"", await phone.HearAsync("bye"));
    }

    [Fact]
    public async Task A_malformed_message_in_a_session_is_answered_and_forgiven()
    {
        var pc = Connect(Link.Usb, isPaired: true);
        await using var phone = await AcceptAsync();
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: true) + "\n" + ScriptedPhone.State + "\n" + """{"type":"status"}""");

        var error = await phone.HearAsync("error");

        Assert.Contains("\"code\":\"bad_message\"", error);
        Assert.Contains("\"fatal\":false", error);
        Assert.False(pc.Ended.IsCompleted);
    }

    [Theory]
    [InlineData("""{"type":"status"}""")]
    [InlineData("""{"type":"hello"}""")]
    [InlineData("HTTP/1.1 400 Bad Request")]
    public async Task Whoever_does_not_say_hello_is_no_phone(string message)
    {
        var pc = Connect(Link.WiFi, isPaired: true);
        await using var phone = await AcceptAsync();
        await phone.SayAsync(message);

        Assert.Contains("\"code\":\"bad_message\"", await phone.HearAsync("error"));
        await phone.DisposeAsync();
        Assert.Equal(ConnectionProblem.Unreachable, await pc.Ended);
    }

    [Theory]
    [InlineData("""{"type":"error","code":"busy","message":"Another PC is connected","fatal":true}""", ConnectionProblem.Busy)]
    [InlineData("""{"type":"error","code":"not_paired","fatal":true}""", ConnectionProblem.PhoneNotReadyForPairing)]
    [InlineData("""{"type":"error","code":"something new","fatal":true}""", ConnectionProblem.Internal)]
    public async Task A_phone_can_refuse(string error, ConnectionProblem expected)
    {
        var pc = Connect(Link.WiFi, isPaired: false);
        await using var phone = await AcceptAsync();
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: false) + "\n" + error);

        Assert.Equal(expected, await pc.Ended);
    }

    [Fact]
    public async Task A_message_that_is_too_long_ends_the_connection_at_once()
    {
        var pc = Connect(Link.Usb, isPaired: true);
        await using var phone = await AcceptAsync();
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: true) + "\n" + ScriptedPhone.State);
        var header = new byte[MessageReader.HeaderSize];
        MessageReader.WriteHeader(header, MessageKind.Video, 0, MessageReader.MaxPayload + 1);

        await phone.WriteAsync(header);

        Assert.Equal(ConnectionProblem.LinkLost, await pc.Ended);
    }

    [Theory]
    [InlineData((byte)MessageKind.Video)]
    [InlineData((byte)MessageKind.Audio)]
    public async Task Media_before_the_pairing_is_not_accepted(byte kind)
    {
        var pc = Connect(Link.Usb, isPaired: false);
        await using var phone = await AcceptAsync();
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: false));
        await phone.SendAsync((MessageKind)kind, new byte[100]);

        Assert.Contains("\"fatal\":true", await phone.HearAsync("error"));
        await phone.DisposeAsync();
        Assert.Equal(ConnectionProblem.Internal, await pc.Ended);
        Assert.Empty(pc.Pictures);
    }

    [Fact]
    public async Task Sound_nobody_asked_for_is_thrown_away()
    {
        var pc = Connect(Link.Usb, isPaired: true);
        await using var phone = await AcceptAsync();
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: true) + "\n" + ScriptedPhone.State);
        await phone.SendAsync(MessageKind.Audio, new byte[SoundBlock.HeaderSize + 2]);
        await pc.Reaches(() => pc.State is not null);

        pc.Session.SetSoundWanted(true);
        await phone.HearAsync("start_audio");
        await phone.SendAsync(MessageKind.Audio, new byte[SoundBlock.HeaderSize + 4]);
        await phone.SendAsync(MessageKind.Audio, new byte[SoundBlock.HeaderSize + 1]);
        Assert.Contains("\"fatal\":false", await phone.HearAsync("error"));
        await phone.SendAsync(MessageKind.Audio, new byte[SoundBlock.HeaderSize + 6]);

        await pc.Reaches(() => pc.Sounds.Count == 2);
        Assert.Equal([2, 3], pc.Sounds.Select(sound => sound.Samples.Length));
    }

    [Fact]
    public async Task A_phone_that_never_finishes_pairing_is_given_up()
    {
        var pc = Connect(Link.Usb, isPaired: false, Impatient);
        await using var phone = await AcceptAsync();
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: false));
        await phone.HearAsync("pair_request");
        await phone.SayAsync($$"""{"type":"pair_challenge","nonce":"{{AnyProof}}"}""");

        Assert.Contains("\"reason\":\"unpaired\"", await phone.HearAsync("bye"));
        Assert.Equal(ConnectionProblem.PairingTimedOut, await pc.Ended);
        Assert.False(pc.IsPaired);
    }

    [Fact]
    public async Task A_phone_without_the_right_proof_is_not_paired()
    {
        var pc = Connect(Link.WiFi, isPaired: false, secret: PairingCrypto.NewSecret());
        await using var phone = await AcceptAsync();
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: false));
        await phone.HearAsync("pair_request");
        await phone.SayAsync($$"""{"type":"pair_result","ok":true,"proof":"{{AnyProof}}"}""" + "\n" + ScriptedPhone.State);

        Assert.Equal(ConnectionProblem.PairingFailed, await pc.Ended);
        Assert.False(pc.IsPaired);
        Assert.Null(pc.State);
    }

    [Theory]
    [InlineData("""{"type":"pair_result","ok":true}""")]
    [InlineData(ScriptedPhone.State)]
    [InlineData(ScriptedPhone.State + "\n" + """{"type":"pair_result","ok":true}""")]
    public async Task A_phone_cannot_skip_the_code(string messages)
    {
        var pc = Connect(Link.WiFi, isPaired: false, Impatient);
        pc.Session.SetVideoWanted(true);
        await using var phone = await AcceptAsync();
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: true));
        await phone.HearAsync("pair_request");
        await phone.SayAsync(messages);

        Assert.NotNull(await pc.Ended);
        Assert.False(pc.IsPaired);
        Assert.Null(pc.State);
        Assert.DoesNotContain(phone.Heard, text => text.Contains("\"start\""));
    }

    [Fact]
    public async Task The_user_of_the_pc_has_to_answer_in_time()
    {
        var pc = Connect(Link.WiFi, isPaired: false, Impatient with { Silence = TimeSpan.FromSeconds(20) });
        await using var phone = await AcceptAsync();
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: false));
        await phone.HearAsync("pair_request");
        await phone.SayAsync($$"""{"type":"pair_challenge","nonce":"{{AnyProof}}"}""" + "\n" + """{"type":"pair_result","ok":true}""" + "\n" + ScriptedPhone.State);

        Assert.Contains("\"reason\":\"unpaired\"", await phone.HearAsync("bye"));
        Assert.Equal(ConnectionProblem.PairingTimedOut, await pc.Ended);
        Assert.False(pc.IsPaired);
        Assert.Null(pc.State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_silent_phone_is_lost(bool hasGreeted)
    {
        var pc = Connect(Link.WiFi, isPaired: true, Impatient);
        await using var phone = await AcceptAsync();
        if (hasGreeted)
        {
            await phone.SayAsync(ScriptedPhone.Hello(isPaired: true) + "\n" + ScriptedPhone.State);
        }

        Assert.Equal(hasGreeted ? ConnectionProblem.LinkLost : ConnectionProblem.Unreachable, await pc.Ended);
    }

    [Theory]
    [InlineData("user", ConnectionProblem.DisconnectedByPhone)]
    [InlineData("off", ConnectionProblem.SwitchedOff)]
    [InlineData("unpaired", ConnectionProblem.Unpaired)]
    [InlineData("replaced", ConnectionProblem.DisconnectedByPhone)]
    public async Task Each_goodbye_has_its_meaning(string reason, ConnectionProblem expected)
    {
        var pc = Connect(Link.Usb, isPaired: true);
        await using var phone = await AcceptAsync();
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: true) + "\n" + $$"""{"type":"bye","reason":"{{reason}}"}""");

        Assert.Equal(expected, await pc.Ended);
    }

    [Fact]
    public async Task A_phone_that_has_forgotten_the_pc_is_unpaired()
    {
        var pc = Connect(Link.Usb, isPaired: true, mayPair: false);
        await using var phone = await AcceptAsync();
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: false));

        Assert.Equal(ConnectionProblem.Unpaired, await pc.Ended);
    }

    [Theory]
    [InlineData(2, 2, ConnectionProblem.ThisAppTooOld)]
    public async Task The_program_that_is_too_old_is_named(int min, int max, ConnectionProblem expected)
    {
        var pc = Connect(Link.Usb, isPaired: true);
        await using var phone = await AcceptAsync();
        await phone.SayAsync(ScriptedPhone.Hello(isPaired: true, min, max));

        Assert.Equal(expected, await pc.Ended);
    }

    private TestPc Connect(Link link, bool isPaired, SessionLimits? limits = null, byte[]? secret = null, bool mayPair = true) => new(
        ((IPEndPoint)_listener.LocalEndpoint).Port,
        new SessionTarget(link) { MayPair = mayPair, InvitationSecret = secret },
        _pcIdentity,
        new Log(_pcFolder.Path),
        limits,
        isPaired);

    private Task<ScriptedPhone> AcceptAsync() => ScriptedPhone.AcceptAsync(_listener, _phoneIdentity);
}
