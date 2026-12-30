using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Core.Usb;

namespace PhoneWebcam.Core.Client;

/// <summary>A phone that was found on a cable or in the network.</summary>
internal sealed record Sighting(PhoneRoute Route, RouteState State)
{
    /// <summary>See <see cref="PairingCrypto.DiscoveryId"/>. Null as long as the phone has not told who it is.</summary>
    public string? DiscoveryId { get; init; }

    /// <summary>Safe to show, but possibly empty.</summary>
    public string Name { get; init; } = "";

    public string? Model { get; init; }

    public string? UsbSerial { get; init; }

    /// <summary>Set while the phone waits for the PC whose QR code it has scanned.</summary>
    public string? PairingTag { get; init; }
}

/// <summary>A phone that this PC is paired with or can reach.</summary>
/// <param name="Sightings">Best route first.</param>
internal sealed record KnownPhone(string Id, string Name, string? Model, PairedPhone? Pairing, IReadOnlyList<Sighting> Sightings)
{
    /// <summary>Where the phone was the last time, for networks where the search finds nothing.</summary>
    public NetworkRoute? LastAddress => Pairing?.Address is { } address ? NetworkRoute.Parse(address) : null;

    /// <summary>Everything worth a try, best route first.</summary>
    public IReadOnlyList<PhoneRoute> Routes
    {
        get
        {
            var routes = Sightings.Where(sighting => sighting.State == RouteState.Ready).Select(sighting => sighting.Route).ToList();
            if (LastAddress is { } last && !routes.OfType<NetworkRoute>().Any(route => route.Host.Equals(last.Host)))
            {
                routes.Add(last);
            }

            return routes;
        }
    }
}

/// <summary>Knows all phones: puts together the paired ones and those that can be reached right now.</summary>
internal sealed class PhoneDirectory(SettingsStore settings, Action changed)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Link, IReadOnlyList<Sighting>> _sightings = [];

    /// <summary>Phones on a cable that were in the list before they told who they are, by discovery ID.</summary>
    private readonly Dictionary<string, string> _earlyIds = [];

    /// <summary>All phones, the most recently used ones first.</summary>
    public IReadOnlyList<KnownPhone> Phones
    {
        get
        {
            lock (_gate)
            {
                return Merge();
            }
        }
    }

    /// <summary>Replaces everything that was found over this kind of link.</summary>
    public void Report(Link link, IReadOnlyList<Sighting> sightings)
    {
        lock (_gate)
        {
            _sightings[link] = sightings;
        }

        changed();
    }

    public KnownPhone? Find(string id) => Phones.FirstOrDefault(phone => phone.Id == id);

    public KnownPhone? Find(byte[] fingerprint)
    {
        var hex = Convert.ToHexStringLower(fingerprint);
        return Phones.FirstOrDefault(phone => phone.Pairing?.Fingerprint == hex);
    }

    public bool IsPaired(byte[] fingerprint) => Find(fingerprint) is not null;

    /// <summary>How the phone is called in the list, whether it is in there or not.</summary>
    public string IdOf(byte[] fingerprint)
    {
        lock (_gate)
        {
            return IdOf(PairingCrypto.DiscoveryId(fingerprint));
        }
    }

    public void Pair(PhoneInfo phone)
    {
        var hex = Convert.ToHexStringLower(phone.Fingerprint);
        Change(phones => [.. phones.Where(other => other.Fingerprint != hex), new PairedPhone(hex, phone.Name) { Model = phone.Model }]);
    }

    /// <summary>Remembers how the phone was reached, and what it is called now.</summary>
    public void Used(PhoneInfo phone, PhoneRoute route)
    {
        var hex = Convert.ToHexStringLower(phone.Fingerprint);
        Change(phones =>
        [
            .. phones.Select(other => other.Fingerprint != hex ? other : other with
            {
                Name = phone.Name,
                Model = phone.Model,
                Address = (route as NetworkRoute)?.Lasting.Address ?? other.Address,
                UsbSerial = (route as UsbRoute)?.Serial ?? other.UsbSerial,
                LastUsed = DateTimeOffset.UtcNow,
            }),
        ]);
    }

    public void Forget(KnownPhone phone) =>
        Change(phones => [.. phones.Where(other => other.Fingerprint != phone.Pairing?.Fingerprint)]);

    private void Change(Func<IReadOnlyList<PairedPhone>, IReadOnlyList<PairedPhone>> change)
    {
        settings.Update(stored => stored with { Phones = change(stored.Phones) });
        changed();
    }

    private string IdOf(string discoveryId) => _earlyIds.GetValueOrDefault(discoveryId, discoveryId);

    private List<KnownPhone> Merge()
    {
        var phones = settings.Current.Phones
            .OrderByDescending(phone => phone.LastUsed)
            .Select(phone => new KnownPhone(IdOf(phone.Fingerprint[..16]), phone.Name, phone.Model, phone, []))
            .ToList();
        foreach (var sighting in _sightings.OrderBy(entry => entry.Key).SelectMany(entry => entry.Value))
        {
            var index = phones.FindIndex(phone => IsSame(phone, sighting));
            if (index < 0)
            {
                phones.Add(new KnownPhone(NewId(sighting), sighting.Name, sighting.Model, null, [sighting]));
                continue;
            }

            var phone = phones[index];
            phones[index] = phone with
            {
                Name = phone.Name.Length > 0 ? phone.Name : sighting.Name,
                Model = phone.Model ?? sighting.Model,
                Sightings = [.. phone.Sightings, sighting],
            };
        }

        return phones;
    }

    private bool IsSame(KnownPhone phone, Sighting sighting) =>
        sighting.DiscoveryId is { } id
            ? phone.Id == IdOf(id)
            : sighting.UsbSerial is { } serial && phone.Pairing?.UsbSerial == serial;

    /// <summary>A phone keeps its ID while it is in the list, also when it only tells later who it is.</summary>
    private string NewId(Sighting sighting)
    {
        if (sighting.UsbSerial is not { } serial)
        {
            return sighting.DiscoveryId is { } known ? IdOf(known) : sighting.Route.Address;
        }

        var early = $"usb-{serial}";
        if (sighting.DiscoveryId is { } id)
        {
            _earlyIds.TryAdd(id, early);
        }

        return early;
    }
}
