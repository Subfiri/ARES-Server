using System.Globalization;
using System.Net;
using Ares.Raid.Transport;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.Transport;

public sealed class RaidConnectionTests
{
    private const uint Version = 0x12345678;
    private static readonly byte[] s_token = [.. Enumerable.Range(1, 16).Select(i => (byte)i)];
    private static readonly SessionPrincipal s_player = new(42, "match");
    private static readonly IPEndPoint s_peer = new(IPAddress.Loopback, 40000);
    private static readonly IPEndPoint s_nextPeer = new(IPAddress.Loopback, 40001);
    private static readonly byte[] s_otherToken = [.. Enumerable.Range(101, 16).Select(i => (byte)i)];
    private static readonly SessionPrincipal s_other = new(43, "match");
    private static readonly IPEndPoint s_otherPeer = new(IPAddress.Loopback, 40002);
    private static readonly ControlWelcome s_welcome = new("/Game/Map", "/Game/Mode.Mode_C", "");

    private readonly double[] _now = [10];
    private readonly FakeWorld _world = new();
    private readonly Routes _routes = new();

    private (RaidConnections Connections, Client Client) Start()
    {
        HandshakeServer handshake = new(Version, 0, clock: () => _now[0]);
        RaidConnections connections = new(handshake, new RoutingAuthenticator(_routes), _world, packet => packet, () => _now[0]);
        Client client = new(connections, s_peer, s_token);
        client.Handshake();
        return (connections, client);
    }

    [Fact]
    public void A_client_logs_in_joins_and_gets_its_player_channels()
    {
        (RaidConnections connections, Client client) = Start();
        IReadOnlyList<ControlMessage> challenge = client.SendControl(new ControlHello(Version, "42", 0));
        ControlChallenge sent = Assert.IsType<ControlChallenge>(Assert.Single(challenge));
        Assert.Equal(8, sent.Challenge.Length);

        _world.Ready = true;
        IReadOnlyList<ControlMessage> welcome = client.SendControl(new ControlLogin("0", "/Game/Map?EncryptionToken=42?HandshakeId=7", new UniqueNetId(5, "42", "", false, false), "WIN"));
        Assert.Equal(s_welcome, Assert.Single(welcome));

        client.SendControl(new ControlNetspeed(50000), new ControlJoin());
        FakePlayer player = Assert.Single(_world.Players);
        Assert.Equal((s_player, 7U, "42"), (player.Principal, player.Login.HandshakeId, player.Login.UniqueId.Contents));
        Assert.Equal(1, connections.Count);

        client.SendControl(new ControlActorChannelFailure(9));
        Assert.Equal([9], _world.Players[0].Failures);
    }

    [Fact]
    public void Rejected_packets_change_nothing()
    {
        (RaidConnections connections, Client client) = Start();
        client.SendControl(new ControlHello(Version, "42", 0));

        // A Login for another identity is rejected without a trace: the next attempt reuses its reliable sequence.
        ConnectionResult rejected = client.Send(Client.Control(new ControlLogin("0", "?EncryptionToken=43", new UniqueNetId(5, "43", "", false, false), "WIN")));
        Assert.Equal(ConnectionEvent.AuthenticationRejected, rejected.Event);
        _world.Ready = true;
        Assert.IsType<ControlWelcome>(Assert.Single(client.SendControl(new ControlLogin("0", "?EncryptionToken=42", new UniqueNetId(5, "42", "", false, false), "WIN"))));

        Assert.Equal(ConnectionEvent.ReplayedPacket, client.Replay().Event);
        Assert.Equal(1, connections.Count);
    }

    [Fact]
    public void A_conflicting_hello_retransmission_is_detected()
    {
        (_, Client client) = Start();
        client.SendControl(new ControlHello(Version, "42", 0));
        ConnectionResult result = client.Send(Client.Control(new ControlHello(Version + 1, "42", 0)) with { Sequence = client.FirstControlSequence, Opened = true });
        Assert.Equal((ConnectionEvent.ConflictingRetransmission, "Hello"), (result.Event, result.Detail));
    }

    [Fact]
    public void Wrong_credentials_and_early_or_foreign_packets_are_rejected()
    {
        (RaidConnections connections, Client client) = Start();
        Assert.Equal(ConnectionEvent.RoutingRejected, connections.Handle([1, 2, 3, .. new byte[16], 0], s_peer).Event);
        Assert.Equal(ConnectionEvent.IncompatibleHello, client.Send(Client.Control(new ControlHello(Version + 1, "42", 0))).Event);
        Assert.Equal(ConnectionEvent.AuthenticationRejected, client.Send(Client.Control(new ControlHello(Version, "43", 0))).Event);
        Assert.Equal(ConnectionEvent.PacketBeforeHandshake, connections.Handle(client.Wrap(client.Envelope([])), new IPEndPoint(IPAddress.Loopback, 40001)).Event);
        byte[] sideband = new ConnectionEnvelope(0, Client.ClientId, [], 0) { DirectKind = 1, DirectPayload = [1] }.Encode(fromServer: false);
        Assert.Equal(ConnectionEvent.InvalidPacket, connections.Handle(client.Wrap(sideband), s_peer).Event);
    }

    [Fact]
    public void A_client_close_ends_the_connection()
    {
        (RaidConnections connections, Client client) = Start();
        client.SendControl(new ControlHello(Version, "42", 0));
        ConnectionResult result = client.Send(Client.Control(new ControlCloseReason("Quit")));
        Assert.Equal((ConnectionEvent.ClientClosed, "Quit"), (result.Event, result.Detail));
        Assert.NotNull(result.Reply);
        Assert.Equal(0, connections.Count);
    }

    [Fact]
    public void A_joined_players_committed_channels_are_notified_once_when_the_connection_closes()
    {
        (RaidConnections connections, Client client) = Start();
        client.SendControl(new ControlHello(Version, "42", 0));
        _world.Ready = true;
        client.SendControl(new ControlLogin("0", "?EncryptionToken=42", new UniqueNetId(5, "42", "", false, false), "WIN"));
        client.SendControl(new ControlNetspeed(50000), new ControlJoin());
        Assert.Empty(_world.ClosedPlayers);

        ConnectionResult result = client.Send(Client.Control(new ControlCloseReason("Quit")));

        Assert.Equal(ConnectionEvent.ClientClosed, result.Event);
        Assert.Equal([s_player], _world.ClosedPlayers);
        Assert.Empty(connections.Players);
        connections.Poll();
        Assert.Equal([s_player], _world.ClosedPlayers);
    }

    [Fact]
    public void Packets_carry_the_raids_time_once_the_player_is_in_it()
    {
        (RaidConnections _, Client client) = Start();
        ConnectionResult hello = client.Send(Client.Control(new ControlHello(Version, "42", 0)));
        Assert.Null(ConnectionEnvelope.Decode(hello.Reply!, fromServer: true).ServerTimeMs);
        _world.Ready = true;
        client.SendControl(new ControlLogin("0", "?EncryptionToken=42", new UniqueNetId(5, "42", "", false, false), "WIN"));
        client.SendControl(new ControlNetspeed(50000), new ControlJoin());

        _now[0] += 2.5;
        ConnectionResult joined = client.Send(Client.Control(new ControlNetspeed(50000)));

        Assert.Equal((uint)(_now[0] * 1000), ConnectionEnvelope.Decode(joined.Reply!, fromServer: true).ServerTimeMs);
    }

    [Fact]
    public void A_silent_connection_times_out_with_its_last_login_step()
    {
        (RaidConnections connections, Client client) = Start();
        client.SendControl(new ControlHello(Version, "42", 0));
        _now[0] += 61;

        (IPEndPoint peer, ConnectionResult result) = Assert.Single(connections.Poll());

        Assert.Equal((s_peer, ConnectionEvent.TimedOut), (peer, result.Event));
        Assert.Equal("no client packet for 60 s; last step: Challenge sent, not acknowledged", result.Detail);
        Assert.Equal(0, connections.Count);
        Assert.Empty(connections.Poll());
    }

    [Fact]
    public void Polling_sends_keepalives_and_retries()
    {
        (RaidConnections connections, Client client) = Start();
        client.SendControl(new ControlHello(Version, "42", 0));
        Assert.Empty(connections.Poll());
        _now[0] += 1.5;
        (IPEndPoint peer, ConnectionResult result) = Assert.Single(connections.Poll());
        Assert.Equal((s_peer, ConnectionEvent.KeepaliveSent), (peer, result.Event));
        Assert.IsType<ControlChallenge>(Assert.Single(client.Read(result.Reply!)));
    }

    [Fact]
    public void In_the_raid_packets_are_answered_on_server_ticks_with_their_acknowledgements()
    {
        (RaidConnections connections, Client client) = Start();
        client.SendControl(new ControlHello(Version, "42", 0));
        _world.Ready = true;
        client.SendControl(new ControlLogin("0", "?EncryptionToken=42", new UniqueNetId(5, "42", "", false, false), "WIN"));
        client.SendControl(new ControlNetspeed(50000), new ControlJoin());
        foreach ((IPEndPoint _, ConnectionResult sent) in connections.Poll())
        {
            client.Read(sent.Reply!);
        }

        _world.InRaid = true;
        ConnectionResult received = client.SendEmpty();
        Assert.Equal((ConnectionEvent.Acknowledged, null), (received.Event, received.Reply));
        _now[0] = connections.NextTickAt!.Value - 0.001;
        Assert.Empty(connections.Poll());
        _now[0] = connections.NextTickAt!.Value;
        (IPEndPoint peer, ConnectionResult tick) = Assert.Single(connections.Poll());
        Assert.Equal((s_peer, ConnectionEvent.KeepaliveSent), (peer, tick.Event));
        client.Read(tick.Reply!);

        // Nothing new from the client: the next tick owes it nothing.
        _now[0] = connections.NextTickAt!.Value;
        Assert.Empty(connections.Poll());
    }

    private const int UpdateChannel = 3;

    // Fills most of a packet.
    private static readonly ChannelBunch s_update = new(UpdateChannel, new byte[750], 6000) { Name = ChannelName.Actor };

    /// <summary>A burst goes out in a few packets at a time, and the rest is due before the next tick, without the client.</summary>
    [Fact]
    public void A_burst_goes_out_in_several_packets_before_the_next_tick()
    {
        const int Packets = SendPace.PacketsPerBurst + 2;
        (RaidConnections connections, Client client) = Start();
        EnterRaid(client);
        connections.Poll();
        _world.Updates = io =>
        {
            io.Sender.Queue(s_update with { Opened = true });
            QueueUpdates(io, Packets - 1);
        };
        _now[0] = connections.NextTickAt!.Value;
        List<ConnectionPacket> burst = Sent();
        Assert.Equal(SendPace.PacketsPerBurst, burst.Count);

        // However often the server polls meanwhile, the rest waits until the next part of the burst may go.
        Assert.Empty(connections.Poll());
        Assert.Equal(_now[0] + SendPace.BurstInterval, connections.NextPollAt);
        Assert.True(connections.NextPollAt < connections.NextTickAt);
        _now[0] = connections.NextPollAt!.Value;
        burst.AddRange(Sent());
        Assert.Equal(Packets, burst.Count);
        Assert.Equal(connections.NextTickAt, connections.NextPollAt);
        Assert.Empty(connections.Poll());

        Assert.All(burst, packet => Assert.Equal(UpdateChannel, Assert.Single(packet.Bunches).Channel));
        int first = burst[0].Notification.Sequence;
        Assert.Equal(Enumerable.Range(0, Packets).Select(index => (first + index) & PacketSequence.Mask), burst.Select(packet => packet.Notification.Sequence));
        return;

        List<ConnectionPacket> Sent() => [.. connections.Poll().Select(sent => Client.Packet(sent.Result.Reply!))];
    }

    /// <summary>The server polls after every datagram of any player; that does not raise what one player gets.</summary>
    [Fact]
    public void Frequent_polls_do_not_send_a_player_more_packets()
    {
        const int PollsPerSecond = 1300;
        (RaidConnections connections, Client client) = Start();
        EnterRaid(client);
        connections.Poll();
        _world.Updates = io => io.Sender.Queue(s_update with { Opened = true });
        double start = _now[0] = connections.NextTickAt!.Value;
        int packets = 0;
        for (int poll = 0; poll < PollsPerSecond; poll++)
        {
            _now[0] = start + ((double)poll / PollsPerSecond);
            _world.Updates ??= io => QueueUpdates(io, 40);
            foreach ((IPEndPoint _, ConnectionResult sent) in connections.Poll())
            {
                Assert.Equal(ConnectionEvent.KeepaliveSent, sent.Event);
                client.Read(sent.Reply!);
                packets++;
            }

            if (poll % 20 == 0)
            {
                client.SendEmpty();
            }
        }

        // The bursts start with the first poll after the last one's time, so there are a few less than fit into a second.
        int most = SendPace.PacketsPerBurst * (int)Math.Round(1 / SendPace.BurstInterval);
        Assert.InRange(packets, most * 8 / 10, most);
    }

    /// <summary>A client that stops answering gets one packet per tick, so the server forgets them later, and the rest once it answers.</summary>
    [Fact]
    public void A_player_who_does_not_answer_gets_no_more_bursts()
    {
        (RaidConnections connections, Client client) = Start();
        EnterRaid(client);
        connections.Poll();
        _world.Updates = io => io.Sender.Queue(s_update with { Opened = true });
        _now[0] = connections.NextTickAt!.Value;
        Read();
        client.SendEmpty();

        // The queue never runs empty.
        double silent = _now[0];
        int packets = 0;
        int ticks = 0;
        while (_now[0] < silent + 0.9)
        {
            _world.Updates ??= io => QueueUpdates(io, 40);
            _now[0] = connections.NextPollAt!.Value;
            ticks += _now[0] >= connections.NextTickAt ? 1 : 0;
            packets += Read();
        }

        Assert.InRange(packets, SendPace.MaxUnansweredPackets + 1, SendPace.MaxUnansweredPackets + ticks);
        Assert.Equal(connections.NextTickAt, connections.NextPollAt);
        _now[0] = connections.NextTickAt!.Value;
        Assert.Equal(1, Read());

        client.SendEmpty();
        _now[0] = connections.NextTickAt!.Value;
        Assert.Equal(SendPace.PacketsPerBurst, Read());
        return;

        int Read()
        {
            IReadOnlyList<(IPEndPoint Peer, ConnectionResult Result)> sent = connections.Poll();
            foreach ((IPEndPoint _, ConnectionResult result) in sent)
            {
                Assert.Equal(ConnectionEvent.KeepaliveSent, result.Event);
                client.Read(result.Reply!);
            }

            return sent.Count;
        }
    }

    private static void QueueUpdates(ChannelIo io, int count)
    {
        for (int index = 0; index < count; index++)
        {
            io.Sender.QueueUnreliable(s_update, UnreliableContent.ArcFrame);
        }
    }

    [Fact]
    public void The_world_ticks_once_per_server_tick()
    {
        (RaidConnections connections, Client _) = Start();
        connections.Poll();
        connections.Poll();
        Assert.Equal(1, _world.Ticks);
        _now[0] = connections.NextTickAt!.Value;
        connections.Poll();
        Assert.Equal(2, _world.Ticks);
        Assert.Equal(10 + (2 * RaidConnections.DefaultServiceInterval), connections.NextTickAt!.Value, 9);
    }

    public static TheoryData<Exception, ConnectionEvent, string> ServiceErrors => new()
    {
        // The client can stop acknowledging, let its credential run out or bring about something that cannot be sent;
        // anything else is the server's own error.
        { new ReliableOverflowException("Service failed"), ConnectionEvent.Dropped, "Service failed" },
        { new AuthenticationRejectedException("Service failed"), ConnectionEvent.Dropped, "Service failed" },
        { new InvalidPacketException("Service failed"), ConnectionEvent.Dropped, "InvalidPacketException: Service failed (at FakePlayer.Service < " },
        { new InvalidOperationException("Service failed"), ConnectionEvent.ServerError, "InvalidOperationException: Service failed (at FakePlayer.Service < " },
    };

    [Theory]
    [MemberData(nameof(ServiceErrors), DisableDiscoveryEnumeration = true)]
    public void A_service_that_fails_drops_the_connection_and_closes_the_player_with_what_it_did(Exception error, ConnectionEvent dropped, string detail)
    {
        (RaidConnections connections, Client client) = Start();
        client.SendControl(new ControlHello(Version, "42", 0));
        _world.Ready = true;
        client.SendControl(new ControlLogin("0", "?EncryptionToken=42", new UniqueNetId(5, "42", "", false, false), "WIN"));
        client.SendControl(new ControlNetspeed(50000), new ControlJoin());
        FakePlayer player = Assert.Single(_world.Players);
        _world.ServiceFailures[s_player] = error;

        (IPEndPoint peer, ConnectionResult result) = Assert.Single(connections.Poll());

        Assert.Equal((s_peer, dropped), (peer, result.Event));
        Assert.StartsWith(detail, result.Detail, StringComparison.Ordinal);
        Assert.Equal(0, connections.Count);
        Assert.True(player is { ServiceStarted: true, IsClosed: true });
        Assert.Equal(dropped == ConnectionEvent.ServerError, player.ClosedByServerError);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_other_players_get_their_packets_in_the_poll_that_drops_a_failing_one(bool closingFails)
    {
        (RaidConnections connections, Client first) = Start();
        Client second = new(connections, s_otherPeer, s_otherToken);
        second.Handshake();
        _world.Ready = true;
        foreach ((Client client, SessionPrincipal player) in new[] { (first, s_player), (second, s_other) })
        {
            string id = player.UserId.ToString(CultureInfo.InvariantCulture);
            client.SendControl(new ControlHello(Version, id, 0));
            client.SendControl(new ControlLogin("0", $"?EncryptionToken={id}", new UniqueNetId(5, id, "", false, false), "WIN"));
            client.SendControl(new ControlNetspeed(50000), new ControlJoin());
        }

        _world.ServiceFailures[s_player] = new InvalidOperationException("Service failed");
        if (closingFails)
        {
            _world.CloseFailures[s_player] = new AggregateException(new InvalidOperationException("Container stuck"), new ArgumentException("Wreck stuck"));
        }

        _now[0] += 1.5;
        IReadOnlyList<(IPEndPoint Peer, ConnectionResult Result)> results = connections.Poll();

        Assert.Equal([(s_peer, ConnectionEvent.ServerError), (s_otherPeer, ConnectionEvent.KeepaliveSent)], results.Select(entry => (entry.Peer, entry.Result.Event)));
        Assert.NotNull(results[1].Result.Reply);
        string detail = results[0].Result.Detail!;
        Assert.StartsWith("InvalidOperationException: Service failed (at FakePlayer.Service < ", detail, StringComparison.Ordinal);
        Assert.Equal(closingFails, detail.Contains("; closing failed too: InvalidOperationException: Container stuck", StringComparison.Ordinal));
        Assert.Equal(closingFails, detail.Contains("; ArgumentException: Wreck stuck", StringComparison.Ordinal));

        // The dropped player's client has to start over; the other stays.
        Assert.Equal([s_player], _world.ClosedPlayers);
        Assert.Equal(1, connections.Count);
        Assert.Equal(ConnectionEvent.PacketBeforeHandshake, first.SendEmpty().Event);
        Assert.NotEqual(ConnectionEvent.PacketBeforeHandshake, second.SendEmpty().Event);
    }

    [Fact]
    public void In_the_raid_a_packet_that_only_acknowledges_is_handled_without_a_copy()
    {
        (RaidConnections connections, Client client) = Start();
        FakePlayer player = EnterRaid(client);
        int commits = player.Commits;

        Assert.Equal(ConnectionEvent.Acknowledged, client.SendEmpty([7, 8]).Event);

        Assert.Same(player, Assert.Single(connections.Players).Player);
        Assert.Equal((commits + 1, 1), (player.Commits, player.Acknowledgements));
        Assert.Equal([7, 8], Assert.Single(player.Input));

        // A replay is refused before it reaches the player.
        Assert.Equal(ConnectionEvent.ReplayedPacket, client.Replay().Event);
        Assert.Equal((commits + 1, 1, 1), (player.Commits, player.Acknowledgements, player.Input.Count));
    }

    [Fact]
    public void In_the_raid_a_refused_packet_with_bunches_changes_nothing()
    {
        (RaidConnections connections, Client client) = Start();
        FakePlayer player = EnterRaid(client);

        ConnectionResult refused = client.Send(new ChannelBunch(5, [1], 8) { Name = ChannelName.Actor });

        Assert.Equal(ConnectionEvent.InvalidPacket, refused.Event);
        Assert.Same(player, Assert.Single(connections.Players).Player);
        Assert.Equal(0, player.Acknowledgements);
        Assert.Equal(ConnectionEvent.Acknowledged, client.SendEmpty().Event);
    }

    /// <summary>It is the player's connection that failed, not the server: the raid is lost as after any other lost connection.</summary>
    [Fact]
    public void Pieces_of_a_split_bunch_that_do_not_fit_together_end_the_connection_without_a_server_error()
    {
        (RaidConnections connections, Client client) = Start();
        FakePlayer player = EnterRaid(client);

        ConnectionResult result = client.Send(Client.Control(new ControlNetspeed(50000)) with { Piece = new BunchPiece(false, true) });

        Assert.Equal((ConnectionEvent.Dropped, "The pieces of a split bunch do not follow one another"), (result.Event, result.Detail));
        Assert.Equal(0, connections.Count);
        Assert.Equal((true, false), (player.IsClosed, player.ClosedByServerError));
    }

    /// <summary>The client sends what a refused packet held again and again, and nothing behind it on its channel gets through.</summary>
    [Fact]
    public void A_connection_stuck_on_a_refused_packet_is_told_once_and_goes_on()
    {
        (RaidConnections connections, Client client) = Start();
        FakePlayer player = EnterRaid(client);
        double start = _now[0];
        List<(double At, string? Detail)> told = [];
        for (int packet = 0; packet < 60; packet++)
        {
            ConnectionResult result = client.Send(new ChannelBunch(5, [1], 8) { Name = ChannelName.Actor });
            if (result.Event == ConnectionEvent.Stuck)
            {
                told.Add((_now[0] - start, result.Detail));
            }
            else
            {
                Assert.Equal(ConnectionEvent.InvalidPacket, result.Event);
            }

            Assert.Equal(ConnectionEvent.Acknowledged, client.SendEmpty().Event);
            _now[0] += 0.5;
        }

        (double at, string? detail) = Assert.Single(told);
        Assert.Equal(RaidConnections.StuckAfter, at, 1e-6);
        Assert.StartsWith("The client keeps sending a packet that cannot be accepted: ", detail, StringComparison.Ordinal);
        Assert.Contains("(at FakePlayer.Receive < ", detail, StringComparison.Ordinal);
        Assert.Same(player, Assert.Single(connections.Players).Player);
    }

    /// <summary>What the client does not send again leaves nothing waiting, and neither does a refusal it got over.</summary>
    [Fact]
    public void Refused_packets_that_hold_nothing_up_do_not_count_as_stuck()
    {
        (RaidConnections connections, Client client) = Start();
        EnterRaid(client);
        for (int second = 0; second < 30; second++)
        {
            Assert.Equal(ConnectionEvent.InvalidPacket, connections.Handle(client.Wrap(client.Envelope([new ChannelBunch(5, [1], 8)])), s_peer).Event);
            _now[0]++;
        }

        for (int time = 0; time < 10; time++)
        {
            Assert.Equal(ConnectionEvent.InvalidPacket, client.Send(new ChannelBunch(5, [1], 8) { Name = ChannelName.Actor }).Event);
            Assert.Equal(ConnectionEvent.Acknowledged, client.SendEmpty().Event);
            _now[0] += 4;
        }

        Assert.Equal(1, connections.Count);
    }

    [Fact]
    public void A_login_in_pieces_is_read_whole()
    {
        (RaidConnections connections, Client client) = Start();
        client.SendControl(new ControlHello(Version, "42", 0));
        _world.Ready = true;
        ChannelBunch login = Client.Control(new ControlLogin("0", "?EncryptionToken=42?Padding=" + new string('x', 1500), new UniqueNetId(5, "42", "", false, false), "WIN"));
        ChannelBunch first = login with { Payload = login.Payload[..900], PayloadBits = 7200, Piece = new BunchPiece(true, false) };
        ChannelBunch last = login with { Payload = login.Payload[900..], PayloadBits = login.PayloadBits - 7200, Piece = new BunchPiece(false, true) };

        Assert.NotEqual(ConnectionEvent.InvalidPacket, client.Send(first).Event);

        // The answer to the first piece got lost: the client sends it again.
        ConnectionResult again = client.Send(first with { Sequence = (client.FirstControlSequence + 1) & (ChannelBunch.SequenceCount - 1) });
        Assert.Contains(again.Event, (ConnectionEvent[])[ConnectionEvent.ReplySent, ConnectionEvent.Acknowledged]);
        Assert.IsType<ControlWelcome>(Assert.Single(client.Read(client.Send(last).Reply!)));
        Assert.Equal(1, connections.Count);
    }

    [Fact]
    public void Pieces_that_do_not_fit_together_drop_the_connection()
    {
        (RaidConnections connections, Client client) = Start();
        FakePlayer player = EnterRaid(client);

        ConnectionResult result = client.Send(Client.Control(new ControlNetspeed(1)) with { Piece = new BunchPiece(false, true) });

        Assert.Equal((ConnectionEvent.Dropped, "The pieces of a split bunch do not follow one another"), (result.Event, result.Detail));
        Assert.Equal((0, true), (connections.Count, player.IsClosed));
    }

    public static TheoryData<Exception, ConnectionEvent, string> AcknowledgementErrors => new()
    {
        { new ReliableOverflowException("Buffer full"), ConnectionEvent.ReliableOverflow, "Buffer full" },
        { new InvalidPacketException("Actor stuck"), ConnectionEvent.Dropped, "InvalidPacketException: Actor stuck (at FakePlayer.Acknowledge < " },
        { new InvalidOperationException("Actor stuck"), ConnectionEvent.Dropped,"InvalidOperationException: Actor stuck (at FakePlayer.Acknowledge < " },
    };

    [Theory]
    [MemberData(nameof(AcknowledgementErrors), DisableDiscoveryEnumeration = true)]
    public void An_acknowledgement_that_fails_in_the_raid_drops_the_connection(Exception error, ConnectionEvent dropped, string detail)
    {
        (RaidConnections connections, Client client) = Start();
        FakePlayer player = EnterRaid(client);
        _world.AcknowledgementFailures[s_player] = error;

        ConnectionResult result = client.SendEmpty();

        Assert.Equal(dropped, result.Event);
        Assert.StartsWith(detail, result.Detail, StringComparison.Ordinal);
        Assert.Equal(0, connections.Count);
        Assert.True(player.IsClosed);
    }

    [Fact]
    public void A_player_whose_input_keeps_failing_in_the_raid_times_out()
    {
        (RaidConnections connections, Client client) = Start();
        FakePlayer player = EnterRaid(client);
        _world.CommitFailures[s_player] = new InvalidOperationException("Door stuck");

        // The failure is the server loop's to log; the connection stays, and its acknowledgement counts once.
        Assert.Throws<InvalidOperationException>(() => client.SendEmpty());
        Assert.Same(player, Assert.Single(connections.Players).Player);
        Assert.Equal(1, player.Acknowledgements);

        // Failing packets that keep coming do not hold the connection.
        _now[0] += 40;
        Assert.Throws<InvalidOperationException>(() => client.SendEmpty());
        _now[0] += 21;
        Assert.Equal(ConnectionEvent.PacketBeforeHandshake, client.SendEmpty().Event);
        Assert.Equal(ConnectionEvent.TimedOut, Assert.Single(connections.Poll()).Result.Event);
        Assert.True(player.IsClosed);
    }

    [Fact]
    public void Acknowledgements_keep_a_player_in_the_raid_connected_and_renew_their_route()
    {
        (RaidConnections connections, Client client) = Start();
        FakePlayer player = EnterRaid(client);
        for (int sent = 1; sent <= 2; sent++)
        {
            _now[0] += 40;
            int renewals = _routes.Renewals;
            Assert.Equal(ConnectionEvent.Acknowledged, client.SendEmpty().Event);
            Assert.Equal(renewals + 1, _routes.Renewals);
            Assert.DoesNotContain(connections.Poll(), entry => entry.Result.Event == ConnectionEvent.TimedOut);
        }

        Assert.Same(player, Assert.Single(connections.Players).Player);
        Assert.False(player.IsClosed);
    }

    [Fact]
    public void Before_the_raid_an_empty_packet_is_answered_at_once()
    {
        (RaidConnections connections, Client client) = Start();
        EnterRaid(client);
        _world.InRaid = false;
        _now[0] += 1.5;

        ConnectionResult result = client.SendEmpty();

        Assert.Equal(ConnectionEvent.ReplySent, result.Event);
        Assert.NotNull(result.Reply);
        Assert.Equal(1, connections.Count);
    }

    [Fact]
    public void A_second_connection_of_a_player_is_refused_while_the_first_one_sends()
    {
        (RaidConnections connections, Client client) = Start();
        FakePlayer player = EnterRaid(client);
        Client second = new(connections, s_nextPeer, s_token);
        for (int attempt = 0; attempt < 4; attempt++)
        {
            _now[0] += RaidConnections.ReplaceableAfter - 0.5;
            ConnectionResult refused = second.Begin();
            Assert.Equal((null, ConnectionEvent.AlreadyConnected), (refused.Reply, refused.Event));
            Assert.Equal("the player's other connection was heard 4.5 s ago; it can be replaced after 5 s of silence", refused.Detail);
            Assert.Equal(ConnectionEvent.Acknowledged, client.SendEmpty().Event);
        }

        Assert.False(player.IsClosed);
        Assert.Equal(s_peer, Assert.Single(connections.Players).Peer);

        // Another player at the same address is not concerned.
        Client other = new(connections, s_otherPeer, s_otherToken);
        other.Handshake();
        other.SendControl(new ControlHello(Version, "43", 0));
        Assert.Equal(2, connections.Count);
    }

    [Fact]
    public void Of_two_clients_that_begin_together_the_first_to_say_hello_gets_the_players_connection()
    {
        (RaidConnections connections, Client client) = Start();
        Client second = new(connections, s_nextPeer, s_token);
        second.Handshake();
        Client third = new(connections, s_otherPeer, s_token);
        ConnectionResult challenge = third.Begin();
        client.SendControl(new ControlHello(Version, "42", 0));

        ChannelBunch hello = Client.Control(new ControlHello(Version, "42", 0));
        Assert.Equal(ConnectionEvent.AlreadyConnected, second.Send(hello).Event);
        Assert.Equal(ConnectionEvent.AlreadyConnected, third.Respond(challenge).Event);
        Assert.Equal(s_peer, Assert.Single(connections.Players).Peer);

        // The Hello that the second client repeats is good once the first client is gone.
        _now[0] += RaidConnections.ReplaceableAfter;
        Assert.Equal(ConnectionEvent.ReplySent, second.Send(hello).Event);
        Assert.Equal(s_nextPeer, Assert.Single(connections.Players).Peer);
    }

    [Fact]
    public void A_player_whose_client_went_silent_gets_in_again_once_the_last_connection_is_over()
    {
        (RaidConnections connections, Client client) = Start();
        FakePlayer earlier = EnterRaid(client);
        _now[0] += RaidConnections.ReplaceableAfter;
        Client again = new(connections, s_nextPeer, s_token);
        again.Handshake();
        Assert.False(earlier.IsClosed);

        // It is over, and not by a server error, before the new one is accepted.
        again.SendControl(new ControlHello(Version, "42", 0));
        Assert.Equal((true, false), (earlier.IsClosed, earlier.ClosedByServerError));
        Assert.Equal(s_nextPeer, Assert.Single(connections.Players).Peer);
        (IPEndPoint peer, ConnectionResult ended) = connections.Poll()[0];
        Assert.Equal((s_peer, ConnectionEvent.Dropped, "silent for 5.0 s when the player connected again"), (peer, ended.Event, ended.Detail));
        again.SendControl(new ControlLogin("0", "?EncryptionToken=42", new UniqueNetId(5, "42", "", false, false), "WIN"));
        again.SendControl(new ControlNetspeed(50000), new ControlJoin());
        Assert.Equal([0, 1], _world.ClosedAtStart);
        FakePlayer player = Assert.Single(_world.Players);

        // Late packets of the last client reach nobody, and it cannot take the place back.
        Assert.Equal(ConnectionEvent.PacketBeforeHandshake, client.SendEmpty([1]).Event);
        Assert.Equal(ConnectionEvent.PacketBeforeHandshake, client.Send(Client.Control(new ControlCloseReason("Quit"))).Event);
        Assert.Equal(ConnectionEvent.AlreadyConnected, client.Begin().Event);
        Assert.Equal((false, 0), (player.IsClosed, player.Input.Count));
        Assert.Single(_world.ClosedPlayers);
        Assert.Equal(s_nextPeer, Assert.Single(connections.Players).Peer);
    }

    [Fact]
    public void The_next_client_of_a_player_may_come_from_the_same_address_and_port()
    {
        (RaidConnections connections, Client client) = Start();
        FakePlayer earlier = EnterRaid(client);
        Client again = new(connections, s_peer, s_token);
        _now[0] += RaidConnections.ReplaceableAfter - 1;
        ConnectionResult refused = again.Respond(again.Begin());
        Assert.Equal((null, nameof(HandshakeEvent.ConnectionExists)), (refused.Reply, refused.Detail));
        Assert.False(earlier.IsClosed);

        _now[0] += 1;
        again.Handshake();
        Assert.True(earlier.IsClosed);
        Assert.NotSame(earlier, EnterRaid(again));
        Assert.Equal([0, 1], _world.ClosedAtStart);
    }

    [Fact]
    public void A_client_that_repeats_its_first_packets_or_loads_the_map_for_long_joins_as_usual()
    {
        HandshakeServer handshake = new(Version, 0, clock: () => _now[0]);
        RaidConnections connections = new(handshake, new RoutingAuthenticator(_routes), _world, packet => packet, () => _now[0]);
        Client client = new(connections, s_peer, s_token);
        client.Begin();
        _now[0] += 1;
        ConnectionResult challenge = client.Begin();
        client.Respond(challenge);
        Assert.Equal(nameof(HandshakeEvent.AckRetried), client.Respond(challenge).Detail);
        client.SendControl(new ControlHello(Version, "42", 0));
        Assert.Equal(ConnectionEvent.ReplayedPacket, client.Replay().Event);
        Assert.Equal(nameof(HandshakeEvent.AckRetried), client.Respond(challenge, starts: false).Detail);

        _world.Ready = true;
        client.SendControl(new ControlLogin("0", "?EncryptionToken=42", new UniqueNetId(5, "42", "", false, false), "WIN"));
        _now[0] += RaidConnections.ReplaceableAfter * 6;
        connections.Poll();
        client.SendControl(new ControlNetspeed(50000), new ControlJoin());

        Assert.False(Assert.Single(_world.Players).IsClosed);
        Assert.Equal(s_peer, Assert.Single(connections.Players).Peer);
        Assert.Empty(_world.ClosedPlayers);
    }

    [Fact]
    public void DisconnectAll_sends_control_failure_and_closes_connected_players()
    {
        HandshakeServer handshake = new(Version, 0, clock: () => _now[0]);
        RaidConnections connections = new(handshake, new RoutingAuthenticator(_routes), _world, packet => packet, () => _now[0]);
        Client client = new(connections, s_peer, s_token);
        client.Handshake();
        FakePlayer player = EnterRaid(client);

        IReadOnlyList<(IPEndPoint Peer, ConnectionResult Result)> disconnected = connections.DisconnectAll("Server is shutting down");

        (IPEndPoint peer, ConnectionResult result) = Assert.Single(disconnected);
        Assert.Equal(s_peer, peer);
        Assert.Equal(ConnectionEvent.Dropped, result.Event);
        Assert.NotNull(result.Reply);
        ControlFailure failure = Assert.IsType<ControlFailure>(Assert.Single(client.Read(result.Reply)));
        Assert.Equal("Server is shutting down", failure.Reason);
        Assert.True(player.IsClosed);
        Assert.False(player.ClosedByServerError);
        Assert.Equal(0, connections.Count);
    }

    private FakePlayer EnterRaid(Client client)
    {
        _world.Ready = true;
        client.SendControl(new ControlHello(Version, "42", 0));
        client.SendControl(new ControlLogin("0", "?EncryptionToken=42", new UniqueNetId(5, "42", "", false, false), "WIN"));
        client.SendControl(new ControlNetspeed(50000), new ControlJoin());
        _world.InRaid = true;
        return Assert.Single(_world.Players);
    }

    private sealed class Routes : IRouteResolver
    {
        public int Renewals { get; private set; }

        public SessionPrincipal? Route(ReadOnlySpan<byte> token, bool renew)
        {
            Renewals += renew ? 1 : 0;
            return token.SequenceEqual(s_token) ? s_player : token.SequenceEqual(s_otherToken) ? s_other : null;
        }
    }

    private sealed class FakeWorld : IRaidWorld
    {
        public bool Ready { get; set; }

        public List<FakePlayer> Players { get; } = [];

        public List<SessionPrincipal> ClosedPlayers { get; } = [];

        public ControlWelcome? WelcomeFor(SessionPrincipal principal) => Ready ? s_welcome : null;

        public IPlayerChannels StartPlayer(SessionPrincipal principal, PlayerLogin login, ChannelIo io)
        {
            FakePlayer player = new(principal, login, this);
            ClosedAtStart.Add(ClosedPlayers.Count);
            return player;
        }

        // How many players had been closed at each start.
        public List<int> ClosedAtStart { get; } = [];

        public bool InRaid { get; set; }

        public Dictionary<SessionPrincipal, Exception> ServiceFailures { get; } = [];

        public Dictionary<SessionPrincipal, Exception> CloseFailures { get; } = [];

        public Dictionary<SessionPrincipal, Exception> AcknowledgementFailures { get; } = [];

        public Dictionary<SessionPrincipal, Exception> CommitFailures { get; } = [];

        /// <summary>What the next service of a player queues for them.</summary>
        public Action<ChannelIo>? Updates { get; set; }

        public int Ticks { get; private set; }

        public void Tick(double now) => Ticks++;
    }

    private sealed class FakePlayer(SessionPrincipal principal, PlayerLogin login, FakeWorld world) : IPlayerChannels
    {
        public SessionPrincipal Principal { get; } = principal;

        public PlayerLogin Login { get; } = login;

        public List<int> Failures { get; private init; } = [];

        public bool OnTicks => world.InRaid;

        public IPlayerChannels Copy() => new FakePlayer(Principal, Login, world) { Failures = [.. Failures] };

        public double ServerSeconds(double now) => now;

        public int Acknowledgements { get; private set; }

        public List<byte[]> Input { get; } = [];

        public int Commits { get; private set; }

        public void Acknowledge(ChannelIo io, NotificationHeader header)
        {
            io.Sender.Acknowledge(header);
            Acknowledgements++;
            if (world.AcknowledgementFailures.TryGetValue(Principal, out Exception? failure))
            {
                throw failure;
            }
        }

        public void Receive(ChannelIo io, ChannelBunch bunch) => throw new InvalidPacketException("No actor channels in this test");

        public bool ObserveDirect(int kind, byte[] payload)
        {
            Input.Add(payload);
            return true;
        }

        public bool ServiceStarted { get; private set; }

        public bool IsClosed { get; private set; }

        public void Service(ChannelIo io, double now)
        {
            Action<ChannelIo>? updates = world.Updates;
            world.Updates = null;
            updates?.Invoke(io);
            if (!world.ServiceFailures.TryGetValue(Principal, out Exception? failure))
            {
                return;
            }

            ServiceStarted = true;
            throw failure;
        }

        public void ActorChannelFailed(int channel) => Failures.Add(channel);

        public void Commit()
        {
            Commits++;
            if (world.CommitFailures.TryGetValue(Principal, out Exception? failure))
            {
                throw failure;
            }

            world.Players.RemoveAll(player => player.Principal == Principal);
            world.Players.Add(this);
        }

        public bool ClosedByServerError { get; private set; }

        public void Closed(bool serverError = false)
        {
            (IsClosed, ClosedByServerError) = (true, serverError);
            world.ClosedPlayers.Add(Principal);
            if (world.CloseFailures.TryGetValue(Principal, out Exception? failure))
            {
                throw failure;
            }
        }
    }

    // Plays the client side: routing wrapper, handshake, packet sequence and reliable control bunches.
    // Like a retransmitting client, its reliable sequence only advances when the server accepts a bunch.
    private sealed class Client(RaidConnections connections, IPEndPoint peer, byte[] token)
    {
        private int _sequence;
        private int _lastServer;
        private int _controlSequence;
        private bool _opened;
        private ConnectionPacket? _lastPacket;

        public const int ClientId = 3;

        public int FirstControlSequence => (_seed + 1) & (ChannelBunch.SequenceCount - 1);

        private int _seed;

        public void Handshake() => Assert.NotNull(Respond(Begin()).Reply);

        // Sends the first packet, which the server answers with a challenge.
        public ConnectionResult Begin()
        {
            HandshakePacket initial = new(new StatelessPrefix(0, ClientId, false, 4, 4, (byte)HandshakeType.Initial, 0, Version), 0, 0, 0, new byte[20], new byte[8]);
            return connections.Handle(Wrap(initial.Encode()), peer);
        }

        // Answers a challenge; the connection's packet numbers start from it.
        public ConnectionResult Respond(ConnectionResult answered, bool starts = true)
        {
            HandshakePacket challenge = HandshakePacket.Decode(answered.Reply!);
            HandshakePacket response = challenge with { Prefix = challenge.Prefix with { PacketType = (byte)HandshakeType.Response } };
            ConnectionResult result = connections.Handle(Wrap(response.Encode()), peer);
            if (!starts)
            {
                return result;
            }

            SequenceSeeds seeds = SequenceSeeds.FromCookie(challenge.Cookie);
            _sequence = seeds.ClientPacket;
            _lastServer = (seeds.ServerPacket - 1) & PacketSequence.Mask;
            _seed = seeds.ClientPacket & (ChannelBunch.SequenceCount - 1);
            _controlSequence = _seed;
            return result;
        }

        public static ChannelBunch Control(params ControlMessage[] messages)
        {
            BitWriter writer = new();
            foreach (ControlMessage message in messages)
            {
                message.Write(writer);
            }

            return new ChannelBunch(0, writer.ToArray(), writer.Length) { Name = ChannelName.Control };
        }

        public List<ControlMessage> SendControl(params ControlMessage[] messages)
        {
            ConnectionResult result = Send(Control(messages));
            Assert.True(result.Event is ConnectionEvent.ReplySent or ConnectionEvent.Acknowledged, $"{result.Event}: {result.Detail}");
            return result.Reply is null ? [] : Read(result.Reply);
        }

        public ConnectionResult Send(ChannelBunch bunch)
        {
            bool numbered = bunch.Sequence is null;
            ChannelBunch sent = numbered ? bunch with { Sequence = (_controlSequence + 1) & (ChannelBunch.SequenceCount - 1), Opened = !_opened } : bunch;
            ConnectionResult result = connections.Handle(Wrap(Envelope([sent])), peer);
            if (!numbered || result.Event is not (ConnectionEvent.ReplySent or ConnectionEvent.Acknowledged))
            {
                return result;
            }

            _controlSequence++;
            _opened = true;
            return result;
        }

        public ConnectionResult SendEmpty(byte[]? input = null) => connections.Handle(Wrap(Envelope([], input)), peer);

        public ConnectionResult Replay() => connections.Handle(Wrap(Envelope(_lastPacket!)), peer);

        public static ConnectionPacket Packet(byte[] reply)
        {
            ConnectionEnvelope envelope = ConnectionEnvelope.Decode(reply, fromServer: true);
            return ConnectionPacket.Read(new BitReader(envelope.Payload, envelope.PayloadBits), fromServer: true, RaidConnections.MaxPacketBytes);
        }

        public List<ControlMessage> Read(byte[] reply)
        {
            ConnectionPacket packet = Packet(reply);
            _lastServer = packet.Notification.Sequence;
            List<ControlMessage> messages = [];
            foreach (ChannelBunch bunch in packet.Bunches.Where(bunch => bunch.Channel == 0))
            {
                BitReader reader = new(bunch.Payload, bunch.PayloadBits);
                while (reader.Remaining > 0)
                {
                    messages.Add(ControlMessage.Read(reader));
                }
            }

            return messages;
        }

        public byte[] Envelope(IReadOnlyList<ChannelBunch> bunches, byte[]? input = null)
        {
            _lastPacket = new ConnectionPacket(new NotificationHeader(_sequence, _lastServer, [uint.MaxValue]), bunches);
            _sequence = (_sequence + 1) & PacketSequence.Mask;
            return Envelope(_lastPacket, input);
        }

        public byte[] Wrap(byte[] packet) => [.. packet, .. token, 0];

        private static byte[] Envelope(ConnectionPacket packet, byte[]? input = null)
        {
            BitWriter writer = new();
            packet.Write(writer, fromServer: false, RaidConnections.MaxPacketBytes);
            ConnectionEnvelope envelope = new(0, ClientId, writer.ToArray(), writer.Length);
            return (input is null ? envelope : envelope with { DirectKind = 1, DirectPayload = input }).Encode(fromServer: false);
        }
    }
}
