using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Transport;

/// <summary>What a datagram or poll did.</summary>
public enum ConnectionEvent
{
    /// <summary>Handshake handled; see the handshake event.</summary>
    Handshake,

    /// <summary>The routing credential was missing or not valid.</summary>
    RoutingRejected,

    /// <summary>The datagram size is outside the accepted range.</summary>
    InvalidDatagramSize,

    /// <summary>A connection packet from a peer without a completed handshake.</summary>
    PacketBeforeHandshake,

    /// <summary>Session or client ids do not match the connection.</summary>
    WrongConnectionIds,

    /// <summary>A packet that was already received, or that acknowledges unsent packets.</summary>
    ReplayedPacket,

    /// <summary>A direct-replication payload was handled.</summary>
    DirectStreamReceived,

    /// <summary>A direct-replication payload of an unhandled kind was dropped.</summary>
    DirectStreamDropped,

    /// <summary>The packet only acknowledged; nothing to send.</summary>
    Acknowledged,

    /// <summary>A reply was sent.</summary>
    ReplySent,

    /// <summary>A keepalive or retry was sent.</summary>
    KeepaliveSent,

    /// <summary>The client closed the connection, or reported a failure.</summary>
    ClientClosed,

    /// <summary>Hello with another network version or feature set.</summary>
    IncompatibleHello,

    /// <summary>A retransmitted Hello or Login differs from the original.</summary>
    ConflictingRetransmission,

    /// <summary>A control message the connection does not accept at this point.</summary>
    UnsupportedControl,

    /// <summary>The player was not admitted.</summary>
    AuthenticationRejected,

    /// <summary>The player has a connection already, and its client still sends.</summary>
    AlreadyConnected,

    /// <summary>A reliable buffer overflowed; the connection was dropped.</summary>
    ReliableOverflow,

    /// <summary>The packet was malformed or unsupported; nothing changed.</summary>
    InvalidPacket,

    /// <summary>
    /// A refused packet as <see cref="InvalidPacket"/>, the one that shows that the client is stuck: it sends what is refused
    /// again and again, and whatever it sends later on the same channels does not get through. Told once.
    /// </summary>
    Stuck,

    /// <summary>
    /// The connection was dropped: its client stopped acknowledging or split a bunch into pieces that do not fit together,
    /// its credential is over, what it is due cannot be sent, or applying an acknowledgement failed.
    /// </summary>
    Dropped,

    /// <summary>An error of the server itself while it served the player; the connection was dropped.</summary>
    ServerError,

    /// <summary>No client packet arrived for the connection lifetime; the connection was dropped.</summary>
    TimedOut,
}

/// <summary>Outcome of a datagram or poll.</summary>
/// <param name="Reply">Datagram to send back, if any.</param>
/// <param name="Event">What happened.</param>
/// <param name="Detail">Short reason for rejections and handshake outcomes (never request contents).</param>
public sealed record ConnectionResult(byte[]? Reply, ConnectionEvent Event, string? Detail = null);

/// <summary>
/// Connection packets after the handshake: packet window, reliable control channel, login, Welcome and
/// Join, then the player's world channels. Each packet with bunches is processed on a copy of the connection's state,
/// which replaces it only if the whole packet is accepted; one that only acknowledges needs none in the raid.
/// </summary>
public sealed class RaidConnections
{
    /// <summary>
    /// Largest packet: the engine's packet size, which bounds the whole datagram (envelope included; the client
    /// drops larger ones) and codes bunch sizes.
    /// </summary>
    public const int MaxPacketBytes = 1024;

    // Envelope bits around the connection payload, rounded up to whole bytes.
    private static readonly long s_envelopeBits = new ConnectionEnvelope(0, 0, [], 0) { ServerTimeMs = 0 }.Encode(fromServer: true).Length * 8L;

    private const int InitialControlMessages = 256;

    /// <summary>Default seconds between server ticks: 30 per second, the rate official servers send at.</summary>
    public const double DefaultServiceInterval = 1.0 / 30;

    /// <summary>
    /// Seconds of refused packets after which a client counts as stuck on them (a guess). A refused packet is not
    /// acknowledged, so the client sends its reliable bunches again and again, and everything behind them on their channel
    /// waits for ever.
    /// </summary>
    public const double StuckAfter = 5;

    // Seconds without a refused packet after which the client is through with what was refused (a guess): it resends much
    // sooner, with the first packet after the server's next one.
    private const double RefusalsEndAfter = 3;

    /// <summary>
    /// Seconds of silence after which a new connection of the same player replaces theirs. A guess: a client in the raid
    /// sends about 64 packets per second with gaps below 0.3 s, and pauses for up to 2.4 s while it loads the map.
    /// </summary>
    public const double ReplaceableAfter = 5;

    // Sections in the loop profile: work on a received datagram, and the poll that services every connection.
    private const string ReceiveGroup = "receive";
    private const string PollGroup = "poll";

    private readonly HandshakeServer _handshake;
    private readonly RoutingAuthenticator _authenticator;
    private readonly IRaidWorld _world;
    private readonly Func<byte[], byte[]> _unpad;
    private readonly Func<double> _clock;
    private readonly double _keepaliveInterval;
    private readonly Dictionary<IPEndPoint, ConnectionState> _states = [];
    // Connections that ended without a packet of their own since the last poll, which reports them.
    private readonly List<(IPEndPoint Peer, ConnectionResult Result)> _ended = [];
    private readonly LoopProfile.Timed _receiveInput;
    private readonly LoopProfile.Timed _receiveCopy;
    private readonly LoopProfile.Timed _receivePlayer;
    private readonly LoopProfile.Timed _receiveCommit;
    private readonly LoopProfile.Timed _pollPlayer;
    private readonly LoopProfile.Timed _pollSend;

    /// <summary>Creates the connection layer.</summary>
    /// <param name="handshake">Handshake server (owns the connection table).</param>
    /// <param name="authenticator">Admits players.</param>
    /// <param name="world">The raid world.</param>
    /// <param name="unpad">Removes client datagram padding; throws <see cref="InvalidPacketException"/> on bad sizes.</param>
    /// <param name="clock">Monotonic clock in seconds (the handshake's clock).</param>
    /// <param name="keepaliveInterval">Seconds between keepalives and reliable retries.</param>
    /// <param name="profile">Where the connection work's section times go; a private one by default.</param>
    /// <param name="serviceInterval">
    /// Seconds between server ticks (<see cref="Poll"/>); 0 services every connection at every poll and answers every
    /// received packet, without world ticks.
    /// </param>
    public RaidConnections(HandshakeServer handshake, RoutingAuthenticator authenticator, IRaidWorld world, Func<byte[], byte[]> unpad, Func<double> clock, double keepaliveInterval = 1.0,
        LoopProfile? profile = null, double serviceInterval = DefaultServiceInterval)
    {
        ServiceInterval = double.IsFinite(serviceInterval) && serviceInterval >= 0 ? serviceInterval : throw new ArgumentOutOfRangeException(nameof(serviceInterval));
        profile ??= new LoopProfile();
        _receiveInput = profile.Section(ReceiveGroup, "input");
        _receiveCopy = profile.Section(ReceiveGroup, "copy");
        _receivePlayer = profile.Section(ReceiveGroup, "player");
        _receiveCommit = profile.Section(ReceiveGroup, "commit");
        _pollPlayer = profile.Section(PollGroup, "player");
        _pollSend = profile.Section(PollGroup, "send");
        _handshake = handshake ?? throw new ArgumentNullException(nameof(handshake));
        _authenticator = authenticator ?? throw new ArgumentNullException(nameof(authenticator));
        _world = world ?? throw new ArgumentNullException(nameof(world));
        _unpad = unpad ?? throw new ArgumentNullException(nameof(unpad));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _keepaliveInterval = double.IsFinite(keepaliveInterval) && keepaliveInterval > 0 ? keepaliveInterval : throw new ArgumentOutOfRangeException(nameof(keepaliveInterval));
    }

    /// <summary>Seconds between server ticks; 0 for none (every poll services every connection).</summary>
    public double ServiceInterval { get; }

    /// <summary>When the next server tick is due (raid clock), or null before the first poll or without ticks.</summary>
    public double? NextTickAt { get; private set; }

    /// <summary>
    /// When the next <see cref="Poll"/> has something to do without another datagram (raid clock): the next server tick, or
    /// earlier the rest of a burst. Null when no tick is scheduled and nothing waits.
    /// </summary>
    public double? NextPollAt => _states.Values.Where(state => state.Backlogged).Select(state => state.Pace.ResumesAt(state.Io.Sender.UnansweredPackets)).Append(NextTickAt).Min();

    /// <summary>Number of connections with connection state.</summary>
    public int Count => _states.Count;

    /// <summary>Connections with their player channels (null before Join).</summary>
    public IReadOnlyList<(IPEndPoint Peer, IPlayerChannels? Player)> Players => [.. _states.Select(entry => (entry.Key, entry.Value.Player))];

    /// <summary>A connection's reliable delivery timings since the last call (see <see cref="ReliableSender.TakeTimings"/>).</summary>
    /// <param name="peer">The connection.</param>
    /// <returns>The timings, or null for an unknown connection.</returns>
    public DeliveryTimings? TakeDeliveryTimings(IPEndPoint peer) => _states.TryGetValue(peer, out ConnectionState? state) ? state.Io.Sender.TakeTimings() : null;

    /// <summary>Handles a datagram from a peer.</summary>
    /// <param name="datagram">The datagram.</param>
    /// <param name="peer">Its sender.</param>
    /// <returns>The reply, if any, and what happened.</returns>
    public ConnectionResult Handle(byte[] datagram, IPEndPoint peer)
    {
        ArgumentNullException.ThrowIfNull(datagram);
        ArgumentNullException.ThrowIfNull(peer);
        byte[] packet;
        byte[] routingToken;
        SessionPrincipal principal;
        try
        {
            (packet, routingToken, principal) = _authenticator.Unwrap(datagram);
        }
        catch (AuthenticationRejectedException error)
        {
            Prune();
            return new ConnectionResult(null, ConnectionEvent.RoutingRejected, error.Message);
        }

        try
        {
            packet = _unpad(packet);
        }
        catch (InvalidPacketException)
        {
            Prune();
            return new ConnectionResult(null, ConnectionEvent.InvalidDatagramSize);
        }

        (byte[]? reply, HandshakeEvent handshake) = _handshake.Handle(packet, peer);
        Prune();
        if (handshake == HandshakeEvent.ConnectionExists && _states.GetValueOrDefault(peer)?.Login is var last
            && (last is null || last.Principal == principal) && Silence(peer) >= ReplaceableAfter)
        {
            // The player's next client got the address and port of the one that is gone.
            EndSilent(peer);
            (reply, handshake) = _handshake.Handle(packet, peer);
        }

        if (handshake is HandshakeEvent.ChallengeSent or HandshakeEvent.CookieVerified && OtherConnection(principal, peer) is { } other
            && Silence(other) < ReplaceableAfter)
        {
            // Left without an answer, a client repeats its handshake: it gets in by itself once the other one is silent.
            if (handshake == HandshakeEvent.CookieVerified)
            {
                _handshake.Forget(peer);
            }

            return AlreadyConnected(other);
        }

        if (reply is not null || handshake != HandshakeEvent.Invalid)
        {
            return new ConnectionResult(reply, ConnectionEvent.Handshake, handshake.ToString());
        }

        if (!_handshake.Connections.TryGetValue(peer, out TransportConnection? connection))
        {
            return new ConnectionResult(null, ConnectionEvent.PacketBeforeHandshake);
        }

        try
        {
            ConnectionResult result = HandleConnectionPacket(packet, peer, connection, routingToken);
            return result.Event is ConnectionEvent.InvalidPacket or ConnectionEvent.ConflictingRetransmission or ConnectionEvent.UnsupportedControl
                ? Refused(peer, packet, result)
                : result;
        }
        catch (AuthenticationRejectedException error)
        {
            bool admitted = _states.GetValueOrDefault(peer)?.Login is { Authenticated: true };
            return new ConnectionResult(null, ConnectionEvent.AuthenticationRejected, admitted ? Drop(peer, error.Message) : error.Message);
        }
        catch (ReliableOverflowException error)
        {
            return new ConnectionResult(null, ConnectionEvent.ReliableOverflow, Drop(peer, error.Message));
        }
        catch (BrokenSplitBunchException error)
        {
            return new ConnectionResult(null, ConnectionEvent.Dropped, Drop(peer, error.Message));
        }
        catch (InvalidPacketException error)
        {
            return Refused(peer, packet, new ConnectionResult(null, ConnectionEvent.InvalidPacket, $"{error.Message} (at {Origin(error)})"));
        }
    }

    // A packet that changed nothing: tells once when the client has been stuck on such packets for a while. The connection
    // stays: the other channels and the direct stream still work, so the player can go on and leave the raid.
    private ConnectionResult Refused(IPEndPoint peer, byte[] packet, ConnectionResult result)
    {
        if (_states.GetValueOrDefault(peer) is not { } state || !IsResent(packet))
        {
            return result;
        }

        double now = _clock();
        (double First, double Last, bool Told) refusals = state.Refusals is { } earlier && now - earlier.Last < RefusalsEndAfter ? earlier : (now, now, false);
        bool stuck = !refusals.Told && now - refusals.First >= StuckAfter;
        state.Refusals = (refusals.First, now, refusals.Told || stuck);
        return stuck ? new ConnectionResult(null, ConnectionEvent.Stuck, $"The client keeps sending a packet that cannot be accepted: {result.Detail}") : result;
    }

    // Whether a client sends a refused packet's content again: its reliable bunches, which one that cannot be read may hold.
    private static bool IsResent(byte[] packet)
    {
        try
        {
            ConnectionEnvelope envelope = ConnectionEnvelope.Decode(packet, fromServer: false);
            return envelope.PayloadBits > 0
                && ConnectionPacket.Read(new BitReader(envelope.Payload, envelope.PayloadBits), fromServer: false, MaxPacketBytes).Bunches.Any(bunch => bunch.Sequence is not null);
        }
        catch (InvalidPacketException)
        {
            return true;
        }
    }

    // The innermost methods that threw, so a rejected packet can be traced from the log alone.
    private static string Origin(Exception error)
    {
        IEnumerable<string> methods = new StackTrace(error).GetFrames()
            .Select(frame => frame.GetMethod())
            .Where(method => method is not null)
            .Take(6)
            .Select(method => $"{method!.DeclaringType?.Name}.{method.Name}");
        return string.Join(" < ", methods);
    }

    /// <summary>
    /// Runs the server tick when it is due: the world's tick (<see cref="IRaidWorld.Tick"/>), then a service of every
    /// connection (its world updates, retries and keepalives) and sends what is due to it. Between ticks it services only
    /// the connections whose bunches are waiting (the rest of a burst, retries, answers to the client's own requests), so
    /// they go out at once, as far as <see cref="SendPace"/> allows.
    /// </summary>
    /// <returns>Datagrams to send.</returns>
    public IReadOnlyList<(IPEndPoint Peer, ConnectionResult Result)> Poll()
    {
        double now = _clock();
        _handshake.Maintain();
        Prune();
        bool tick = ServiceInterval <= 0 || NextTickAt is not { } next || now >= next;
        if (tick && ServiceInterval > 0)
        {
            // Ticks keep their cadence; one that fell more than an interval behind starts it again from now.
            NextTickAt = NextTickAt is { } scheduled && now - scheduled < ServiceInterval ? scheduled + ServiceInterval : now + ServiceInterval;
            _world.Tick(now);
        }

        List<(IPEndPoint, ConnectionResult)> results = [.. _ended];
        _ended.Clear();
        foreach ((IPEndPoint peer, ConnectionState state) in _states.ToArray())
        {
            if (state.Hello is null || (!tick && !(state.Backlogged && MaySend(state, now, tick))))
            {
                continue;
            }

            // Unlike a packet's, a service's changes stay whatever comes of it. So any failure drops the connection: its
            // state may be half changed, and the other connections still get their service.
            try
            {
                state.Io.Sender.Now = now;
                if (state.Login is { } login)
                {
                    _authenticator.Validate(login);
                }

                ResolveWorld(state);
                using (_pollPlayer.Time())
                {
                    state.Player?.Service(state.Io, now);
                }

                using LoopProfile.Timer send = _pollSend.Time();
                if (!MaySend(state, now, tick))
                {
                    Polled(state, now);
                    continue;
                }

                IReadOnlyList<ReliableKey> selected = state.Io.Sender.Select(now, Budget(state));

                // Like official servers, a tick also sends when the client's packets since the last one wait for acknowledgement.
                if (selected.Count == 0 && !(tick && state.AcknowledgementsOwed) && state.LastSentAt is { } sentAt && now - sentAt < _keepaliveInterval)
                {
                    Polled(state, now);
                    continue;
                }

                // What does not fit into the first packet follows at once, such as updates in pieces.
                do
                {
                    byte[] reply = Encode(state, _handshake.Connections[peer], selected, now);
                    results.Add((peer, new ConnectionResult(reply, ConnectionEvent.KeepaliveSent)));
                    selected = MaySend(state, now, tick: false) ? state.Io.Sender.Select(now, Budget(state)) : [];
                }
                while (selected.Count > 0);

                Polled(state, now);
            }
            catch (Exception error) when (error is ReliableOverflowException or AuthenticationRejectedException)
            {
                // The client can cause these: it stopped acknowledging what it was sent, or its credential is over.
                results.Add((peer, new ConnectionResult(null, ConnectionEvent.Dropped, Drop(peer, error.Message))));
            }
            catch (InvalidPacketException error)
            {
                // What the player is due cannot be sent. A client can bring that about by what it does or leaves unanswered,
                // so it is an ordinary loss, but the log says where it happened.
                results.Add((peer, new ConnectionResult(null, ConnectionEvent.Dropped, Drop(peer, Failure(error)))));
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                results.Add((peer, new ConnectionResult(null, ConnectionEvent.ServerError, Drop(peer, Failure(error), serverError: true))));
            }
        }

        return results;
    }

    /// <summary>Sends <see cref="ControlFailure"/> with <paramref name="reason"/> to every connected peer and closes their connections.</summary>
    /// <param name="reason">Failure reason shown to the client.</param>
    /// <returns>Final datagrams to send and the dropped events.</returns>
    public IReadOnlyList<(IPEndPoint Peer, ConnectionResult Result)> DisconnectAll(string reason)
    {
        ArgumentException.ThrowIfNullOrEmpty(reason);
        double now = _clock();
        List<(IPEndPoint, ConnectionResult)> results = [];
        foreach ((IPEndPoint peer, ConnectionState state) in _states.ToArray())
        {
            byte[]? reply = null;
            if (_handshake.Connections.TryGetValue(peer, out TransportConnection? connection))
            {
                try
                {
                    state.Io.Sender.Now = now;
                    ReliableKey key = state.Io.Sender.Queue(ControlBunch(new ControlFailure(reason)));
                    reply = Encode(state, connection, [key], now);
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    reply = null;
                }
            }

            results.Add((peer, new ConnectionResult(reply, ConnectionEvent.Dropped, Drop(peer, reason))));
        }

        return results;
    }

    private ConnectionResult HandleConnectionPacket(byte[] packet, IPEndPoint peer, TransportConnection connection, byte[] routingToken)
    {
        ConnectionEnvelope envelope = ConnectionEnvelope.Decode(packet, fromServer: false);
        if (envelope.SessionId != _handshake.SessionId || envelope.ClientId != connection.ClientId)
        {
            return new ConnectionResult(null, ConnectionEvent.WrongConnectionIds);
        }

        ConnectionState? previous = _states.GetValueOrDefault(peer);
        if (envelope is { DirectKind: { } directKind, PayloadBits: 0 })
        {
            // Sideband-only packets carry no packet sequence; they never change the channel state.
            if (previous?.Login is not { Authenticated: true } login)
            {
                throw new InvalidPacketException("Direct stream before authentication");
            }

            _authenticator.Validate(login);
            if (previous.Player is not { } player || !player.ObserveDirect(directKind, envelope.DirectPayload))
            {
                return new ConnectionResult(null, ConnectionEvent.DirectStreamDropped);
            }

            using (_receiveInput.Time())
            {
                player.Commit();
            }

            return new ConnectionResult(null, ConnectionEvent.DirectStreamReceived);
        }

        ConnectionPacket incoming = ConnectionPacket.Read(new BitReader(envelope.Payload, envelope.PayloadBits), fromServer: false, MaxPacketBytes);
        if (incoming.Bunches.Count == 0 && ServiceInterval > 0 && previous?.Player is { OnTicks: true } inRaid)
        {
            return HandleAcknowledgement(previous, inRaid, envelope, incoming.Notification, peer, connection);
        }

        ConnectionState state;
        using (_receiveCopy.Time())
        {
            state = previous?.Copy() ?? ConnectionState.Create(connection, _keepaliveInterval);
        }

        state.Io.Sender.Now = _clock();
        if (!state.Cookie.AsSpan().SequenceEqual(connection.Cookie))
        {
            return new ConnectionResult(null, ConnectionEvent.InvalidPacket, "Connection cookie changed");
        }

        if (!state.Window.Receive(incoming.Notification))
        {
            return new ConnectionResult(null, ConnectionEvent.ReplayedPacket);
        }

        state.Io.Receiver.Packet = incoming.Notification.Sequence;
        if (state.Login is { } current)
        {
            _authenticator.Validate(current);
        }

        if (envelope.DirectKind is { } kind)
        {
            if (state.Login is not { Authenticated: true })
            {
                throw new InvalidPacketException("Direct stream before authentication");
            }

            state.Player?.ObserveDirect(kind, envelope.DirectPayload);
        }

        if (state.Player is { } channels)
        {
            channels.Acknowledge(state.Io, incoming.Notification);
        }
        else
        {
            state.Io.Sender.Acknowledge(incoming.Notification);
        }

        foreach (ChannelBunch bunch in incoming.Bunches)
        {
            if (bunch.Channel != 0)
            {
                (state.Player ?? throw new InvalidPacketException("Actor channel before Join")).Receive(state.Io, bunch);
                continue;
            }

            if (bunch.PackageExports || bunch.MustBeMapped || bunch.ReplicationPaused)
            {
                throw new InvalidPacketException("Unsupported control bunch");
            }

            if (bunch.CloseReason is not null)
            {
                byte[] goodbye = Encode(state, connection, [], _clock());
                return new ConnectionResult(goodbye, ConnectionEvent.ClientClosed, Drop(peer, $"control channel closed ({bunch.CloseReason})"));
            }

            if (Retransmission(state, bunch) is { } conflict)
            {
                return conflict;
            }

            foreach (ChannelBunch delivered in state.Io.Receiver.Receive(bunch))
            {
                if (ReceiveControl(state, delivered, peer, routingToken) is not { } outcome)
                {
                    continue;
                }

                if (outcome.Event != ConnectionEvent.ClientClosed)
                {
                    return outcome;
                }

                byte[] goodbye = Encode(state, connection, [], _clock());
                return outcome with { Reply = goodbye, Detail = Drop(peer, outcome.Detail ?? "") };
            }
        }

        if (state.Login is { Authenticated: true } admitted)
        {
            _authenticator.Validate(admitted);
        }

        ResolveWorld(state);
        StartPlayer(state);
        double now = _clock();
        if (state.Login is { } pending)
        {
            if (state.ChallengeKey is { } challenge)
            {
                pending.ChallengeAcknowledged = !state.Io.Sender.Pending(challenge);
            }
            else
            {
                state.ChallengeKey = state.Io.Sender.Queue(ControlBunch(new ControlChallenge(pending.Challenge)));
            }
        }

        // In the raid a player's updates go out on server ticks (Poll), like official servers; until then each packet is
        // answered at once, which paces the join.
        bool answer = ServiceInterval <= 0 || state.Player is not { OnTicks: true };
        if (answer)
        {
            using (_receivePlayer.Time())
            {
                state.Player?.Service(state.Io, now);
            }
        }

        IReadOnlyList<ReliableKey> selected = answer ? state.Io.Sender.Select(now, Budget(state)) : [];
        state.AcknowledgementsOwed = true;
        bool quiet = !answer || (incoming.Bunches.Count == 0 && selected.Count == 0
            && (state.Hello is null || state.LastSentAt is null || now - state.LastSentAt < _keepaliveInterval));
        byte[]? reply = quiet ? null : Encode(state, connection, selected, now);
        if (state.Login is { } refreshed)
        {
            _authenticator.Refresh(refreshed);
        }

        using (_receiveCommit.Time())
        {
            state.Player?.Commit();
        }

        Serviced(state, now);
        _handshake.Touch(peer);
        _states[peer] = state;
        return new ConnectionResult(reply, quiet ? ConnectionEvent.Acknowledged : ConnectionEvent.ReplySent);
    }

    // A packet without bunches of a player in the raid, as most are: it only acknowledges, and may carry input. Nothing in it
    // can be refused once its sequence is accepted, so it works on the connection's state itself, which is large to copy.
    private ConnectionResult HandleAcknowledgement(ConnectionState state, IPlayerChannels player, ConnectionEnvelope envelope, NotificationHeader header, IPEndPoint peer,
        TransportConnection connection)
    {
        if (!state.Cookie.AsSpan().SequenceEqual(connection.Cookie))
        {
            return new ConnectionResult(null, ConnectionEvent.InvalidPacket, "Connection cookie changed");
        }

        if (!state.Window.Receive(header))
        {
            return new ConnectionResult(null, ConnectionEvent.ReplayedPacket);
        }

        if (state.Login is { } login)
        {
            _authenticator.Validate(login);
            _authenticator.Refresh(login);
        }

        double now = _clock();
        state.Io.Sender.Now = now;
        if (envelope.DirectKind is { } kind)
        {
            player.ObserveDirect(kind, envelope.DirectPayload);
        }

        try
        {
            player.Acknowledge(state.Io, header);
        }
        catch (Exception error) when (error is not (ReliableOverflowException or OutOfMemoryException))
        {
            // The acknowledgement is half applied and the client will not repeat it.
            return new ConnectionResult(null, ConnectionEvent.Dropped, Drop(peer, Failure(error)));
        }

        state.AcknowledgementsOwed = true;
        Serviced(state, now);
        using (_receiveCommit.Time())
        {
            player.Commit();
        }

        // Last, so that a player whose input keeps failing times out instead of staying forever.
        _handshake.Touch(peer);
        return new ConnectionResult(null, ConnectionEvent.Acknowledged);
    }

    // A retransmitted Hello or Login must equal the original (checked before the receiver drops it). Only
    // early in the connection: reliable sequences wrap, and later bunches reuse these numbers. The receiver compares the
    // pieces of a split one.
    private static ConnectionResult? Retransmission(ConnectionState state, ChannelBunch bunch)
    {
        if (state.Hello is null || bunch is not { Sequence: { } sequence, Piece: null } || state.Io.Receiver.Delivered(0) >= InitialControlMessages)
        {
            return null;
        }

        if (sequence == state.ReliableSeed && ControlMessage.Read(new BitReader(bunch.Payload, bunch.PayloadBits)) != state.Hello)
        {
            return new ConnectionResult(null, ConnectionEvent.ConflictingRetransmission, "Hello");
        }

        return sequence == ((state.ReliableSeed + 1) & (ChannelBunch.SequenceCount - 1)) && state.Login?.LoginFingerprint is { } fingerprint
            && !SHA256.HashData(bunch.Payload).AsSpan().SequenceEqual(fingerprint)
                ? new ConnectionResult(null, ConnectionEvent.ConflictingRetransmission, "Login")
                : null;
    }

    private ConnectionResult? ReceiveControl(ConnectionState state, ChannelBunch bunch, IPEndPoint peer, byte[] routingToken)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        if (state is { Hello: not null, Login.Authenticated: true, Travel: { } travel })
        {
            if (bunch.PayloadBits >= 8 && bunch.Payload[0] is (byte)ControlMessageType.Failure or (byte)ControlMessageType.CloseReason)
            {
                return ClientClose(reader);
            }

            foreach (int channel in travel.Receive(bunch.Payload, bunch.PayloadBits).ChannelFailures)
            {
                state.Player?.ActorChannelFailed(channel);
            }

            return null;
        }

        ControlMessage message = ControlMessage.Read(reader);
        if (message is ControlFailure or ControlCloseReason)
        {
            return reader.Remaining == 0 ? ClientClose(new BitReader(bunch.Payload, bunch.PayloadBits)) : throw new InvalidPacketException("Trailing close data");
        }

        if (reader.Remaining != 0)
        {
            return new ConnectionResult(null, ConnectionEvent.UnsupportedControl, "Trailing control data");
        }

        switch (message)
        {
            case ControlHello hello when state.Hello is null:
                if (hello.NetworkVersion != _handshake.NetworkVersion || hello.NetworkFeatures != _handshake.NetworkFeatures)
                {
                    return new ConnectionResult(null, ConnectionEvent.IncompatibleHello);
                }

                PendingLogin begun = _authenticator.BeginHello(hello.EncryptionToken, routingToken);
                if (OtherConnection(begun.Principal, peer) is { } other)
                {
                    // It may have sent again since this one's handshake.
                    if (Silence(other) < ReplaceableAfter)
                    {
                        return AlreadyConnected(other);
                    }

                    EndSilent(other);
                }

                state.Hello = hello;
                state.Login = begun;
                return null;
            case ControlLogin login when state.Login is { Authenticated: false } pending:
                state.PlayerLogin = PlayerLogin.FromLogin(login);
                pending.LoginFingerprint = SHA256.HashData(bunch.Payload);
                _authenticator.Complete(pending, login);
                return null;
            default:
                return new ConnectionResult(null, ConnectionEvent.UnsupportedControl, message.Type.ToString());
        }
    }

    private static ConnectionResult ClientClose(BitReader reader)
    {
        string reason = ControlMessage.Read(reader) switch
        {
            ControlFailure failure => failure.Reason,
            ControlCloseReason close => close.Reason,
            _ => "",
        };
        bool safe = reason.Length is > 0 and <= 256 && reason.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or ':' or '-' or ',');
        return new ConnectionResult(null, ConnectionEvent.ClientClosed, safe ? reason : $"{reason.Length} characters");
    }

    private void ResolveWorld(ConnectionState state)
    {
        if (state.Travel is not null || state.Login is not { Authenticated: true } login || _world.WelcomeFor(login.Principal) is not { } welcome)
        {
            return;
        }

        state.Travel = new WorldTravel();
        state.WelcomeKey = state.Io.Sender.Queue(ControlBunch(welcome));
    }

    private void StartPlayer(ConnectionState state)
    {
        if (state is { Travel.Joined: true, Player: null, Login: { } login, PlayerLogin: { } playerLogin })
        {
            state.Player = _world.StartPlayer(login.Principal, playerLogin, state.Io);
        }
    }

    // A player has one connection, from its Hello on: closing one frees all the player holds in the raid (an open container, a
    // pod), so two would work against each other. The player is the one the credential of the raid names, wherever they
    // connect from. While their client sends, another one is refused; once it is silent (it crashed, or its network
    // changed), its connection ends before the next one begins.
    private IPEndPoint? OtherConnection(SessionPrincipal principal, IPEndPoint peer) =>
        _states.Where(entry => entry.Value.Login?.Principal == principal && !entry.Key.Equals(peer)).Select(entry => entry.Key).FirstOrDefault();

    // Seconds since the last packet accepted from a connection.
    private double Silence(IPEndPoint peer) =>
        _handshake.Connections.TryGetValue(peer, out TransportConnection? connection) ? _clock() - connection.HeardAt : double.PositiveInfinity;

    private ConnectionResult AlreadyConnected(IPEndPoint other) => new(null, ConnectionEvent.AlreadyConnected,
        FormattableString.Invariant($"the player's other connection was heard {Silence(other):0.0} s ago; it can be replaced after {ReplaceableAfter} s of silence"));

    private void EndSilent(IPEndPoint peer)
    {
        string detail = FormattableString.Invariant($"silent for {Silence(peer):0.0} s when the player connected again");
        _ended.Add((peer, new ConnectionResult(null, ConnectionEvent.Dropped, Drop(peer, detail))));
    }

    private static ChannelBunch ControlBunch(ControlMessage message)
    {
        BitWriter writer = new();
        message.Write(writer);
        return new ChannelBunch(0, writer.ToArray(), writer.Length) { Name = ChannelName.Control };
    }

    // After a connection's packet: whether bunches wait, for the polls between ticks.
    private static void Serviced(ConnectionState state, double now) => state.Backlogged = state.Io.Sender.HasDue(now);

    // After a poll, which sent all it could: whether bunches wait only because the connection got enough for now.
    private static void Polled(ConnectionState state, double now) => state.Backlogged = !MaySend(state, now, tick: false) && state.Io.Sender.HasDue(now);

    // Whether the connection may get another packet now.
    private static bool MaySend(ConnectionState state, double now, bool tick) =>
        state.Pace.Allows(now, state.Io.Sender.UnansweredPackets, tick);

    private static long Budget(ConnectionState state)
    {
        BitWriter writer = new();
        new ConnectionPacket(state.Window.NextHeader(), []).Write(writer, fromServer: true, MaxPacketBytes);
        return (MaxPacketBytes * 8L) - s_envelopeBits - writer.Length;
    }

    private byte[] Encode(ConnectionState state, TransportConnection connection, IReadOnlyList<ReliableKey> selected, double now)
    {
        BitWriter writer = new();
        new ConnectionPacket(state.Window.NextHeader(), state.Io.Sender.Bunches(selected)).Write(writer, fromServer: true, MaxPacketBytes);
        // Packets of a player in a raid carry the raid's time: the client places other characters' movement on it.
        uint? serverTime = state.Player is { } player ? (uint)Math.Min(player.ServerSeconds(now) * 1000, uint.MaxValue - 1) : null;
        byte[] datagram = new ConnectionEnvelope(_handshake.SessionId, connection.ClientId, writer.ToArray(), writer.Length) { ServerTimeMs = serverTime }
            .Encode(fromServer: true);
        if (datagram.Length > MaxPacketBytes)
        {
            throw new InvalidPacketException("Datagram larger than the client accepts");
        }

        state.Io.Sender.Sent(state.Window.NextOutgoing, selected, now);
        if (state is { Login: { } login, ChallengeKey: { } challenge } && selected.Contains(challenge))
        {
            login.ChallengeSent = true;
        }

        if (state is { Travel: { } travel, WelcomeKey: { } welcome } && selected.Contains(welcome))
        {
            travel.SentWelcome();
        }

        state.Window.CommitSent();
        state.LastSentAt = now;
        state.Pace = state.Pace.Sent(now);
        state.AcknowledgementsOwed = false;
        return datagram;
    }

    // Drops connections whose handshake entry expired; the next poll reports each with the last login step it reached.
    private void Prune()
    {
        foreach ((IPEndPoint peer, ConnectionState state) in _states.Where(entry => !_handshake.Connections.ContainsKey(entry.Key)).ToArray())
        {
            string detail = FormattableString.Invariant($"no client packet for {HandshakeServer.ConnectionLifetime} s; last step: {LastStep(state)}");
            _ended.Add((peer, new ConnectionResult(null, ConnectionEvent.TimedOut, Drop(peer, detail))));
        }
    }

    private static string LastStep(ConnectionState state) => state switch
    {
        { Player: not null } => "in the world",
        { WelcomeKey: not null } => "Welcome sent, no Join (map loading)",
        { Login.Authenticated: true } => "logged in, Welcome pending",
        { Login.LoginFingerprint: not null } => "Login received, not admitted",
        { Login.ChallengeAcknowledged: true } => "Challenge acknowledged, no Login",
        { Login.ChallengeSent: true } => "Challenge sent, not acknowledged",
        { Hello: not null } => "Hello received",
        _ => "handshake",
    };

    // Removes a connection; returns the given detail of why. The player's state may be half changed by the failure that
    // drops it, so closing it may fail too: that goes in the detail, and never keeps the other connections waiting.
    private string Drop(IPEndPoint peer, string detail, bool serverError = false)
    {
        _handshake.Forget(peer);
        if (!_states.Remove(peer, out ConnectionState? state) || state.Player is not { } player)
        {
            return detail;
        }

        try
        {
            player.Closed(serverError);
            return detail;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return $"{detail}; closing failed too: {Failure(error)}";
        }
    }

    // An unexpected error for the log: each of its causes, with where it was thrown.
    private static string Failure(Exception error) => error is AggregateException several
        ? string.Join("; ", several.InnerExceptions.Select(Failure))
        : $"{error.GetType().Name}: {error.Message} (at {Origin(error)})";

    private sealed class ConnectionState
    {
        public required byte[] Cookie { get; init; }

        public required PacketWindow Window { get; init; }

        public required int ReliableSeed { get; init; }

        public required ChannelIo Io { get; init; }

        public ControlHello? Hello { get; set; }

        public double? LastSentAt { get; set; }

        public PendingLogin? Login { get; set; }

        public ReliableKey? ChallengeKey { get; set; }

        public PlayerLogin? PlayerLogin { get; set; }

        public WorldTravel? Travel { get; set; }

        public ReliableKey? WelcomeKey { get; set; }

        public IPlayerChannels? Player { get; set; }

        /// <summary>Whether client packets arrived since the last packet sent to it, which acknowledges them.</summary>
        public bool AcknowledgementsOwed { get; set; }

        /// <summary>How fast packets go to it.</summary>
        public SendPace Pace { get; set; }

        /// <summary>Whether bunches waited to be sent after its last packet or poll.</summary>
        public bool Backlogged { get; set; }

        /// <summary>When the first and the last of the packets came that are refused one after another, and whether that was told; null before the first.</summary>
        public (double First, double Last, bool Told)? Refusals { get; set; }

        public static ConnectionState Create(TransportConnection connection, double retryInterval)
        {
            SequenceSeeds seeds = connection.Seeds;
            return new ConnectionState
            {
                Cookie = connection.Cookie,
                Window = new PacketWindow(seeds.ClientPacket, seeds.ServerPacket),
                ReliableSeed = ((seeds.ClientPacket & (ChannelBunch.SequenceCount - 1)) + 1) & (ChannelBunch.SequenceCount - 1),
                Io = new ChannelIo(new ReliableSender(seeds.ServerPacket, retryInterval), new ReliableReceiver(seeds.ClientPacket)),
            };
        }

        public ConnectionState Copy() => new()
        {
            Cookie = Cookie,
            Window = Window.Copy(),
            ReliableSeed = ReliableSeed,
            Io = new ChannelIo(Io.Sender.Copy(), Io.Receiver.Copy()),
            Hello = Hello,
            LastSentAt = LastSentAt,
            Login = Login?.Copy(),
            ChallengeKey = ChallengeKey,
            PlayerLogin = PlayerLogin,
            Travel = Travel?.Copy(),
            WelcomeKey = WelcomeKey,
            Player = Player?.Copy(),
            Backlogged = Backlogged,
            Pace = Pace,
            AcknowledgementsOwed = AcknowledgementsOwed,
            Refusals = Refusals,
        };
    }
}
