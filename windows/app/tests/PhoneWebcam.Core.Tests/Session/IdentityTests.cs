using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Session;

public sealed class IdentityTests : IDisposable
{
    private readonly TemporaryFolder _pcFolder = new();
    private readonly TemporaryFolder _phoneFolder = new();

    public void Dispose()
    {
        _pcFolder.Dispose();
        _phoneFolder.Dispose();
    }

    [Fact]
    public void Identity_stays_the_same_after_a_restart()
    {
        using var first = DeviceIdentity.LoadOrCreate(_pcFolder.Path);
        using var second = DeviceIdentity.LoadOrCreate(_pcFolder.Path + Path.DirectorySeparatorChar);
        using var other = DeviceIdentity.LoadOrCreate(_phoneFolder.Path);

        Assert.Equal(first.Fingerprint, second.Fingerprint);
        Assert.NotEqual(first.Fingerprint, other.Fingerprint);
    }

    [Fact]
    public void Locked_certificate_does_not_cost_the_identity()
    {
        using var before = DeviceIdentity.LoadOrCreate(_pcFolder.Path);
        using (File.Open(_pcFolder.File(DeviceIdentity.FileName), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Throws<IOException>(() => DeviceIdentity.LoadOrCreate(_pcFolder.Path));
        }

        using var after = DeviceIdentity.LoadOrCreate(_pcFolder.Path);
        Assert.Equal(before.Fingerprint, after.Fingerprint);
    }

    [Fact]
    public void Broken_or_foreign_certificate_is_replaced()
    {
        using var original = DeviceIdentity.LoadOrCreate(_pcFolder.Path);

        File.WriteAllText(_pcFolder.File(DeviceIdentity.FileName), "broken");
        using var replaced = DeviceIdentity.LoadOrCreate(_pcFolder.Path);
        Assert.NotEqual(original.Fingerprint, replaced.Fingerprint);

        // The certificate of another device, for which there is no key here.
        using var foreign = DeviceIdentity.LoadOrCreate(_phoneFolder.Path);
        File.Copy(_phoneFolder.File(DeviceIdentity.FileName), _pcFolder.File(DeviceIdentity.FileName), overwrite: true);
        using var own = DeviceIdentity.LoadOrCreate(_pcFolder.Path);
        Assert.NotEqual(foreign.Fingerprint, own.Fingerprint);
        Assert.True(own.Certificate.HasPrivateKey);
    }

    [Fact]
    public async Task Both_sides_see_the_fingerprint_of_the_other()
    {
        using var pc = DeviceIdentity.LoadOrCreate(_pcFolder.Path);
        using var phone = DeviceIdentity.LoadOrCreate(_phoneFolder.Path);
        var cancellationToken = TestContext.Current.CancellationToken;

        // Twice, because a second connection could take a shortcut that skips the certificates.
        for (var i = 0; i < 2; i++)
        {
            var (client, server) = await ConnectAsync(cancellationToken);
            var accepting = SecureLink.AcceptAsync(server, phone, cancellationToken);
            await using var pcSide = await SecureLink.ConnectAsync(client, pc, cancellationToken);
            await using var phoneSide = await accepting;

            Assert.Equal(phone.Fingerprint, SecureLink.PeerFingerprint(pcSide));
            Assert.Equal(pc.Fingerprint, SecureLink.PeerFingerprint(phoneSide));
            Assert.True(pcSide.SslProtocol is SslProtocols.Tls12 or SslProtocols.Tls13);
        }
    }

    [Fact]
    public async Task Refuses_a_client_without_a_certificate()
    {
        using var phone = DeviceIdentity.LoadOrCreate(_phoneFolder.Path);
        var cancellationToken = TestContext.Current.CancellationToken;
        var (client, server) = await ConnectAsync(cancellationToken);

        var accepting = SecureLink.AcceptAsync(server, phone, cancellationToken);
        await using var stranger = new SslStream(client);
        var connecting = stranger.AuthenticateAsClientAsync(
            new SslClientAuthenticationOptions { TargetHost = "x", RemoteCertificateValidationCallback = (_, _, _, _) => true },
            cancellationToken);

        await Assert.ThrowsAsync<AuthenticationException>(() => accepting);
        await Record.ExceptionAsync(() => connecting);
    }

    private static async Task<(NetworkStream Client, NetworkStream Server)> ConnectAsync(CancellationToken cancellationToken)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var client = new Socket(SocketType.Stream, ProtocolType.Tcp);
        await client.ConnectAsync(listener.LocalEndpoint, cancellationToken);
        var server = await listener.AcceptSocketAsync(cancellationToken);
        return (new NetworkStream(client, ownsSocket: true), new NetworkStream(server, ownsSocket: true));
    }
}
