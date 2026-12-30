using System.Collections.Concurrent;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Session;

/// <summary>The PC side of a connection against the simulated phone.</summary>
public sealed class SessionTests : IDisposable
{
    private readonly TemporaryFolder _pcFolder = new();
    private readonly TemporaryFolder _phoneFolder = new();
    private readonly DeviceIdentity _pc;

    public SessionTests() => _pc = DeviceIdentity.LoadOrCreate(_pcFolder.Path);

    public void Dispose()
    {
        _pc.Dispose();
        _pcFolder.Dispose();
        _phoneFolder.Dispose();
    }

    [Fact]
    public async Task Pairing_over_usb_needs_only_the_phone()
    {
        await using var phone = StartPhone();
        var pc = Connect(phone, Link.Usb);

        await pc.Reaches(() => pc.State is not null);

        Assert.True(pc.IsPaired);
        Assert.Equal(6, pc.Code?.Length);
        Assert.Equal("TEST-PC", phone.ConnectedPc);
        pc.Session.Close(ByeReason.User);
        Assert.Null(await pc.Ended);
    }

    [Fact]
    public async Task Pairing_over_wifi_also_needs_the_pc()
    {
        await using var phone = StartPhone();
        var pc = Connect(phone, Link.WiFi);
        await pc.Reaches(() => phone.ConnectedPc is not null);
        Assert.False(pc.IsPaired);
        Assert.Null(pc.State);

        pc.Session.AnswerPairing(codesMatch: true);

        await pc.Reaches(() => pc.State is not null);
        Assert.True(pc.IsPaired);
    }

    [Fact]
    public async Task Different_codes_unpair_the_phone_as_well()
    {
        await using var phone = StartPhone();
        var pc = Connect(phone, Link.WiFi);
        await pc.Reaches(() => phone.PairedPcCount == 1);

        pc.Session.AnswerPairing(codesMatch: false);

        Assert.Equal(ConnectionProblem.PairingRejected, await pc.Ended);
        Assert.False(pc.IsPaired);
        await pc.Reaches(() => phone.PairedPcCount == 0, evenAfterTheEnd: true);
    }

    [Fact]
    public async Task The_user_of_the_phone_can_refuse()
    {
        await using var phone = StartPhone(options => options with { Pairing = PairingAnswer.Deny });
        var pc = Connect(phone, Link.Usb);

        Assert.Equal(ConnectionProblem.PairingRejected, await pc.Ended);
        Assert.False(pc.IsPaired);
        Assert.Equal(0, phone.PairedPcCount);
    }

    [Fact]
    public async Task Both_show_the_same_code()
    {
        await using var phone = StartPhone(options => options with { Pairing = PairingAnswer.Ask });
        var pc = Connect(phone, Link.Usb);

        await pc.Reaches(() => pc.Code is not null && phone.PairingCode is not null);

        Assert.Equal(phone.PairingCode, pc.Code);
        phone.AnswerPairing(true);
        await pc.Reaches(() => pc.IsPaired);
    }

    [Fact]
    public async Task A_scanned_code_pairs_without_any_question()
    {
        await using var phone = StartPhone();
        var invitation = new QrInvitation("TEST-PC", _pc.Fingerprint, PairingCrypto.NewSecret());
        Assert.True(phone.Scan(invitation.ToString()));

        var pc = Connect(phone, Link.WiFi, invitation.Secret);

        await pc.Reaches(() => pc.State is not null);
        Assert.True(pc.IsPaired);
        Assert.Null(pc.Code);
    }

    [Fact]
    public async Task Without_a_scan_the_codes_are_compared_instead()
    {
        await using var phone = StartPhone();
        var pc = Connect(phone, Link.WiFi, PairingCrypto.NewSecret());

        await pc.Reaches(() => pc.Code is not null);
        pc.Session.AnswerPairing(codesMatch: true);

        await pc.Reaches(() => pc.IsPaired);
    }

    [Theory]
    [InlineData(2, 3, ConnectionProblem.ThisAppTooOld)]
    [InlineData(1, 5, null)]
    public async Task Versions_are_compared(int min, int max, ConnectionProblem? problem)
    {
        await using var phone = StartPhone(options => options with { Versions = new VersionRange(min, max) });
        var pc = Connect(phone, Link.Usb);
        if (problem is null)
        {
            await pc.Reaches(() => pc.State is not null);
        }
        else
        {
            Assert.Equal(problem, await pc.Ended);
        }
    }

    [Fact]
    public async Task Pictures_arrive_complete_and_in_order()
    {
        await using var phone = StartPhone();

        // On a busy PC, the phone leaves out pictures, like a real one. Those it has taken must all arrive.
        var taken = new ConcurrentQueue<ushort?>();
        phone.PictureTaken += (number, _) => taken.Enqueue((ushort)number);
        var pc = Connect(phone, Link.Usb);
        pc.Session.SetVideoWanted(true);

        await pc.Reaches(() => pc.Pictures.Count >= 30);

        // On a busy PC, the decoder returns the very first picture only together with the second one.
        Assert.Equal(taken.Skip(1).Take(29), pc.Pictures.Skip(1).Take(29));
        pc.Session.Close(ByeReason.User);
        Assert.Null(await pc.Ended);
    }

    [Fact]
    public async Task Sound_only_comes_while_both_sides_want_it()
    {
        await using var phone = StartPhone();
        var pc = Connect(phone, Link.Usb);
        pc.Session.SetSoundWanted(true);
        await pc.Reaches(() => pc.State is not null);
        Assert.Equal(MicrophoneState.Off, pc.State!.Microphone);

        phone.IsMicrophoneOn = true;
        await pc.Reaches(() => pc.State.Microphone == MicrophoneState.On && pc.Sounds.Count >= 10);
        phone.IsMicrophoneOn = false;

        // What comes after this state would be sound that the user has switched off.
        await pc.Reaches(() => pc.State.Microphone == MicrophoneState.Off);
        var first = pc.Sounds.ToArray();
        phone.IsMicrophoneOn = true;
        await pc.Reaches(() => pc.Sounds.Count >= first.Length + 10);

        // Each time the microphone starts, it counts from the beginning.
        Assert.Equal(Enumerable.Range(0, first.Length).Select(i => i * 960L), first.Select(sound => sound.Position));
        Assert.Equal(Enumerable.Range(0, 10).Select(i => i * 960L), pc.Sounds.Skip(first.Length).Take(10).Select(sound => sound.Position));
        Assert.All(first, sound => Assert.InRange(PhoneClock.Now - sound.Time!.Value, 0, 20_000_000));

        pc.Session.SetSoundWanted(false);
        await pc.Reaches(() => pc.State.Microphone == MicrophoneState.Ready);
    }

    private SimulatedPhone StartPhone(Func<PhoneOptions, PhoneOptions>? change = null)
    {
        var options = new PhoneOptions(_phoneFolder.Path) { Port = 0 };
        return new SimulatedPhone(change?.Invoke(options) ?? options);
    }

    private TestPc Connect(SimulatedPhone phone, Link link, byte[]? secret = null) =>
        new(phone.Port, new SessionTarget(link) { MayPair = true, InvitationSecret = secret }, _pc, new Log(_pcFolder.Path));
}
