using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Session;

namespace PhoneWebcam.Core.Client;

/// <summary>
/// Decides which phone to talk to over which route, and reconnects. A single loop makes all decisions, one after
/// the other. Everybody else only tells it what has changed, so nobody ever waits for a connection.
/// </summary>
/// <param name="invitationSecret">Of the QR code on the screen, for the next phone that is to be paired. Null if there is none.</param>
/// <param name="refresh">Tells the user interface to look at <see cref="Describe"/> again. Never called under a lock.</param>
internal sealed class ConnectionManager(
    LinkContext context, CameraUse cameraUse, Func<ClientOptions> options, Func<byte[]?> invitationSecret, Action refresh)
{
    /// <summary>What the user wants. A new object for every wish, so that a repeated wish counts as a new one.</summary>
    private abstract class Goal
    {
        /// <summary>Stay disconnected.</summary>
        public sealed class Nothing : Goal;

        /// <summary>Connect to any paired phone, as soon as one can be reached.</summary>
        public sealed class AnyPairedPhone : Goal;

        public sealed class ThisPhone(string id) : Goal
        {
            public string Id { get; } = id;
        }

        public sealed class ThisAddress(NetworkRoute route) : Goal
        {
            public NetworkRoute Route { get; } = route;
        }
    }

    /// <param name="IsAsked">The user has asked for this attempt and wants to know what becomes of it.</param>
    private sealed record Attempt(Goal Goal, PhoneRoute Route, KnownPhone? Phone, bool IsAsked);

    private static readonly TimeSpan[] ReconnectPauses =
    [
        TimeSpan.Zero, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(5),
    ];

    /// <summary>A connection that has lasted this long does not count as another failure when it breaks.</summary>
    private static readonly TimeSpan GoodConnection = TimeSpan.FromSeconds(10);

    // Protects everything below. Nothing that takes another lock may be called while this one is held.
    private readonly Lock _gate = new();
    private readonly Signal _changed = new();
    private readonly CancellationTokenSource _stopping = new();
    private readonly Dictionary<string, long> _pausedRoutes = [];
    private HashSet<string> _foundRoutes = [];
    private Goal _goal = new Goal.AnyPairedPhone();
    private Attempt? _attempt;
    private PhoneLink? _link;

    /// <summary>Whether <see cref="_phone"/> is the phone that answers. The link itself knows this a little earlier.</summary>
    private bool _isRecognized;
    private KnownPhone? _phone;
    private Link? _lastLink;
    private LinkState _lastState = new();
    private ConnectionProblem? _problem;
    private bool _isReconnecting;
    private long _reconnectingEnd;
    private int _reconnects;
    private long _notBefore;
    private Task _running = Task.CompletedTask;

    /// <summary>The connection that is in use or being made. Null if there is none.</summary>
    public PhoneLink? Current
    {
        get
        {
            lock (_gate)
            {
                return IsWanted ? _link : null;
            }
        }
    }

    private static long Now => Environment.TickCount64;

    /// <summary>False if the user has decided something else since the connection began.</summary>
    private bool IsWanted => _attempt?.Goal == _goal;

    /// <param name="identity">Nothing can be connected before this is there.</param>
    public void Start(Task<DeviceIdentity> identity) => _running = Task.Run(() => RunAsync(identity));

    /// <summary>Says good-bye to the phone and ends within about a second.</summary>
    public async Task StopAsync()
    {
        await _stopping.CancelAsync().ConfigureAwait(false);
        Wake();
        await _running.ConfigureAwait(false);
    }

    /// <summary>Something has changed that could matter for the next decision.</summary>
    public void Wake() => _changed.Set();

    public void Connect(KnownPhone phone)
    {
        lock (_gate)
        {
            if (IsWanted && _link is { State.IsEstablished: true } && _phone?.Id == phone.Id)
            {
                return;
            }
        }

        Pursue(new Goal.ThisPhone(phone.Id), phone);
    }

    public void Connect(NetworkRoute route) => Pursue(new Goal.ThisAddress(route), null);

    public void Disconnect()
    {
        KnownPhone? phone;
        lock (_gate)
        {
            phone = _phone;
        }

        Pursue(new Goal.Nothing(), phone);
    }

    /// <summary>Ends the connection to a phone that is not wanted any more, and tells the phone.</summary>
    public void Abandon(KnownPhone phone)
    {
        PhoneLink? link;
        lock (_gate)
        {
            var isBeingConnected = IsWanted && _attempt?.Phone?.Id == phone.Id;
            if (_phone?.Id != phone.Id && !isBeingConnected)
            {
                return;
            }

            link = _link;
        }

        link?.Close(ByeReason.Unpaired);
        Pursue(new Goal.Nothing(), null);
    }

    /// <summary>Looks for paired phones again after the user had disconnected.</summary>
    public void ConnectAutomatically()
    {
        KnownPhone? phone;
        lock (_gate)
        {
            if (_goal is not Goal.Nothing)
            {
                return;
            }

            phone = _phone;
        }

        Pursue(new Goal.AnyPairedPhone(), phone);
    }

    /// <summary>What the user interface shows.</summary>
    public (Connection Connection, LinkState Link) Describe()
    {
        lock (_gate)
        {
            // Whoever sees a connection also has to see to which phone.
            var state = IsWanted && _isRecognized ? _link?.State : null;
            var connection = new Connection { PhoneId = _phone?.Id, PhoneName = _phone?.Name, Link = _lastLink };
            if (state is { IsEstablished: true })
            {
                return (connection with { Phase = state.IsStreaming ? ConnectionPhase.Streaming : ConnectionPhase.Connected }, state);
            }

            if (state is { Pairing: { } pairing })
            {
                return (connection with { Phase = ConnectionPhase.Pairing, PhoneName = pairing.PhoneName }, state);
            }

            if (_isReconnecting)
            {
                // The controls stay where they are, because the phone is most likely back in a moment.
                var last = _lastState with { Status = null, Statistics = null };
                return (connection with { Phase = ConnectionPhase.Reconnecting, Problem = _problem }, last);
            }

            return _goal is Goal.ThisPhone or Goal.ThisAddress
                ? (connection with { Phase = ConnectionPhase.Connecting }, new LinkState())
                : (connection with { Problem = _problem, Link = null }, new LinkState());
        }
    }

    private void Pursue(Goal goal, KnownPhone? phone)
    {
        lock (_gate)
        {
            _goal = goal;
            _phone = phone;
            _lastLink = goal is Goal.ThisAddress ? Link.WiFi : phone?.Routes.FirstOrDefault()?.Link;
            _problem = null;
            _isReconnecting = false;
            _reconnects = 0;
            _notBefore = 0;
            _pausedRoutes.Clear();
        }

        Wake();
        refresh();
    }

    private async Task RunAsync(Task<DeviceIdentity> loading)
    {
        await ((Task)loading).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        while (loading.IsCompletedSuccessfully && !_stopping.IsCancellationRequested)
        {
            var next = _changed.Next;
            try
            {
                await TakeStepAsync(loading.Result, next).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                // Without this loop, nothing would ever be connected again.
                context.Log.Error("The connection manager failed", exception);
                LetGo();
                await Signal.WaitAsync(next, context.Setup.SearchPause).ConfigureAwait(false);
            }
        }
    }

    private void LetGo()
    {
        PhoneLink? link;
        lock (_gate)
        {
            (link, _link) = (_link, null);
        }

        link?.Close(ByeReason.Off);
    }

    private async Task TakeStepAsync(DeviceIdentity identity, Task next)
    {
        var phones = context.Directory.Phones;
        Attempt? attempt;
        TimeSpan patience;
        lock (_gate)
        {
            Welcome(phones);
            attempt = _attempt = Choose(phones, out patience);
        }

        refresh();
        if (attempt is not null)
        {
            await UseAsync(attempt, identity).ConfigureAwait(false);
        }
        else
        {
            await Signal.WaitAsync(next, patience).ConfigureAwait(false);
        }
    }

    /// <summary>A phone that has just turned up is worth a try at once, whatever went wrong before.</summary>
    private void Welcome(IReadOnlyList<KnownPhone> phones)
    {
        var routes = phones
            .SelectMany(phone => phone.Sightings)
            .Where(sighting => sighting.State == RouteState.Ready)
            .Select(sighting => sighting.Route.Address)
            .ToHashSet();
        foreach (var address in routes.Except(_foundRoutes))
        {
            _pausedRoutes.Remove(address);
            _notBefore = 0;
            _reconnects = 0;
        }

        _foundRoutes = routes;
    }

    /// <summary>Decides what to try next.</summary>
    /// <param name="patience">When to look again if there is nothing to try and nothing changes.</param>
    private Attempt? Choose(IReadOnlyList<KnownPhone> phones, out TimeSpan patience)
    {
        if (_isReconnecting && Now > _reconnectingEnd)
        {
            GiveUp(_problem);
        }

        patience = _notBefore > Now ? TimeSpan.FromMilliseconds(_notBefore - Now) : context.Setup.SearchPause;
        if (_notBefore > Now)
        {
            return null;
        }

        switch (_goal)
        {
            case Goal.ThisAddress address:
                return new Attempt(_goal, address.Route, null, IsAsked: true);

            case Goal.ThisPhone wanted:
                _phone = phones.FirstOrDefault(phone => phone.Id == wanted.Id);
                if (_phone?.Routes is not { Count: > 0 } routes)
                {
                    // A cable that has just been pulled out is often back in a moment.
                    if (!_isReconnecting)
                    {
                        GiveUp(_phone is null ? null : ReasonFor(_phone));
                    }

                    return null;
                }

                var route = routes[_reconnects % routes.Count];
                _lastLink = route.Link;
                return new Attempt(_goal, route, _phone, IsAsked: !_isReconnecting);

            case Goal.AnyPairedPhone when options().ConnectAutomatically:
                var found =
                    from phone in phones
                    where phone.Pairing is not null
                    from way in phone.Routes
                    where _pausedRoutes.GetValueOrDefault(way.Address) <= Now

                    // The last known address is only a guess, so everything that was really found comes first.
                    orderby way == phone.LastAddress, way.Link
                    select new Attempt(_goal, way, phone, IsAsked: false);
                return found.FirstOrDefault();

            default:
                return null;
        }
    }

    private static ConnectionProblem ReasonFor(KnownPhone phone) =>
        phone.Sightings.Any(sighting => sighting.State == RouteState.AppNotOn) ? ConnectionProblem.AppNotOn : ConnectionProblem.Unreachable;

    private PhoneLink Open(Attempt attempt, DeviceIdentity identity)
    {
        lock (_gate)
        {
            var target = new SessionTarget(attempt.Route.Link)
            {
                Fingerprint = attempt.Phone?.Pairing is { } pairing ? Convert.FromHexString(pairing.Fingerprint) : null,
                MayPair = attempt.IsAsked,
                InvitationSecret = invitationSecret(),
            };
            _isRecognized = false;
            return _link = new PhoneLink(attempt.Route, target, identity, context);
        }
    }

    /// <summary>Makes a connection and takes care of it until it ends.</summary>
    private async Task UseAsync(Attempt attempt, DeviceIdentity identity)
    {
        var start = Now;
        var link = Open(attempt, identity);
        while (true)
        {
            var next = _changed.Next;
            if (link.State.Phone is { } phone)
            {
                Recognize(attempt, phone, link.State.IsEstablished);
                refresh();
            }

            if (link.Completion.IsCompleted)
            {
                break;
            }

            if (_stopping.IsCancellationRequested)
            {
                link.Close(ByeReason.Off);
            }
            else if (!IsStillWanted())
            {
                link.Close(ByeReason.User);
            }
            else if (link.State is { IsEstablished: true, Phone: { } partner } && !context.Directory.IsPaired(partner.Fingerprint))
            {
                // The user has removed the phone while it was being connected.
                link.Close(ByeReason.Unpaired);
            }

            link.SetVideoWanted(cameraUse.IsWanted(out var patience));
            await Signal.WaitAsync(next, patience).ConfigureAwait(false);
        }

        var problem = await link.Completion.ConfigureAwait(false);
        if (problem == ConnectionProblem.Unpaired && link.State.Phone is { } answerer && context.Directory.Find(answerer.Fingerprint) is { } former)
        {
            // This phone does not trust the PC any more. By now the user may have picked another one, which has nothing to do with it.
            context.Directory.Forget(former);
        }

        Conclude(attempt, link.State, problem, isGood: Now - start > GoodConnection.TotalMilliseconds);
    }

    private bool IsStillWanted()
    {
        lock (_gate)
        {
            return IsWanted;
        }
    }

    /// <summary>Now it is known which phone answers.</summary>
    private void Recognize(Attempt attempt, PhoneInfo info, bool isEstablished)
    {
        var known = context.Directory.Find(info.Fingerprint)
                    ?? new KnownPhone(attempt.Phone?.Id ?? context.Directory.IdOf(info.Fingerprint), info.Name, info.Model, null, []);
        lock (_gate)
        {
            if (IsWanted)
            {
                _phone = known;
                _isRecognized = true;
                _lastLink = attempt.Route.Link;
                if (isEstablished)
                {
                    _isReconnecting = false;
                    _problem = null;
                }
            }
        }
    }

    /// <summary>Draws the conclusions from the end of a connection.</summary>
    private void Conclude(Attempt attempt, LinkState state, ConnectionProblem? problem, bool isGood)
    {
        lock (_gate)
        {
            var isWanted = IsWanted;
            _link = null;
            _pausedRoutes[attempt.Route.Address] = Now + (long)context.Setup.SearchPause.TotalMilliseconds;
            if (!isWanted)
            {
                return;
            }

            if (problem is null)
            {
                // Closed by this side because the pairing is gone.
                (_goal, _phone, _isReconnecting) = (new Goal.Nothing(), null, false);
                return;
            }

            var isBroken = problem is ConnectionProblem.LinkLost or ConnectionProblem.Internal or ConnectionProblem.Unreachable
                or ConnectionProblem.LocalNetworkBlocked or ConnectionProblem.AppNotOn;
            if (isBroken && _phone?.Pairing is not null && (state.IsEstablished || _isReconnecting))
            {
                Reconnect(state, problem.Value, isGood);
            }
            else if (problem == ConnectionProblem.DisconnectedByPhone)
            {
                _goal = new Goal.Nothing();
                (_problem, _isReconnecting) = (problem, false);
            }
            else if (attempt.IsAsked || _isReconnecting || problem is not (ConnectionProblem.Unreachable or ConnectionProblem.AppNotOn))
            {
                GiveUp(problem);
            }
        }
    }

    private void Reconnect(LinkState state, ConnectionProblem problem, bool isGood)
    {
        if (state.IsEstablished)
        {
            _lastState = state;
            _reconnects = isGood ? 0 : _reconnects;
        }

        if (!_isReconnecting)
        {
            _isReconnecting = true;
            _reconnectingEnd = Now + (long)context.Setup.ReconnectPatience.TotalMilliseconds;
            _problem = problem;
        }
        else if (problem == ConnectionProblem.LocalNetworkBlocked)
        {
            // The user can do something about this, so it is worth telling.
            _problem = problem;
        }

        _notBefore = Now + (long)ReconnectPauses[Math.Min(_reconnects, ReconnectPauses.Length - 1)].TotalMilliseconds;
        _reconnects++;
        _goal = new Goal.ThisPhone(_phone!.Id);
    }

    /// <summary>Tells the user about a problem. A little later, any paired phone that can be reached is welcome again.</summary>
    private void GiveUp(ConnectionProblem? problem)
    {
        _goal = new Goal.AnyPairedPhone();
        (_problem, _isReconnecting, _reconnects) = (problem, false, 0);
        _notBefore = Now + (long)context.Setup.SearchPause.TotalMilliseconds;
    }
}
