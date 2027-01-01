using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Ares.Common.Control;
using Ares.Common.Game.Inventory;
using Ares.Common.Logging;
using Ares.Raid.Tests.World;
using Ares.Raid.Transport;
using Ares.Raid.World;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;
using ScenarioNames = Ares.Structs.Backend.Matchmaking.ScenarioNames;

namespace Ares.Raid.Tests;

public sealed class RaidIntegrationTests
{
    private const string Ticket = "0b7f6c3e-9d0a-4c1b-8e2f-3a4b5c6d7e8f";
    private static readonly IPEndPoint s_peer = new(IPAddress.Loopback, 40000);

    private readonly double[] _now = [10];

    [Fact]
    public void A_reserved_player_logs_in_joins_the_dam_and_possesses_its_character()
    {
        RaidWorlds worlds = new(TestGameData.Raid, () => _now[0], ScriptedLighting, () => 7);
        RaidAllocations allocations = new(new GameServerEndpoint("ares-raid", "127.0.0.1", 7777, "", false, "LOCAL"), ScenarioNames.TheDam, worlds, () => _now[0]);
        Allocation allocation = allocations.Reserve(new AllocationRequest(Ticket, ScenarioNames.TheDam, [42])).Allocation!;
        HandshakeServer handshake = new(GameBuild.NetworkChecksum, 0, clock: () => _now[0]);
        RaidConnections connections = new(handshake, new RoutingAuthenticator(allocations), worlds, packet => UdpPadding.Remove(packet), () => _now[0]);
        Client client = new(connections, Convert.FromBase64String(allocation.Routes[0].RoutingToken));

        client.Handshake();
        Assert.IsType<ControlChallenge>(Assert.Single(client.SendControl(new ControlHello(GameBuild.NetworkChecksum, "42", 0))));
        ControlMessage welcome = Assert.Single(client.SendControl(new ControlLogin("0", "/Game/Map?EncryptionToken=42?HandshakeId=7", new UniqueNetId(5, "42", "", false, false), "WIN")));
        Assert.Equal(worlds.Current!.Welcome, welcome);
        client.SendControl(new ControlNetspeed(50000), new ControlJoin());

        PlayerChannels player = Assert.IsType<PlayerChannels>(Assert.Single(connections.Players).Player);
        for (int round = 0; round < 64 && Current(connections).Phase != DeliveryPhase.InitialLevelsPending; round++)
        {
            client.Acknowledge();
        }

        Assert.Equal(DeliveryPhase.InitialLevelsPending, Current(connections).Phase);
        Assert.InRange(client.LargestDatagram, RaidConnections.MaxPacketBytes - 64, RaidConnections.MaxPacketBytes);
        Assert.Equal([2, 3], client.Received.Where(bunch => bunch is { Opened: true, Channel: < 8 and not 4 and not 5 and not 7 }).Select(bunch => bunch.Channel).Order());

        RaidWorld raid = worlds.Current!;
        WorldPlayer actors = raid.State.Player(new SessionPrincipal(42, allocation.MatchId));
        RpcCodec calls = raid.State.Replication.Calls(raid.State.Objects([actors.Controller, actors.PlayerState, actors.Pawn, raid.State.GameState.Guid]));
        client.SendActor(2, calls.Call(PlayerClasses.PlayerController.Class, FunctionNames.ServerNotifyHasLoadedInitialLevels, new Dictionary<string, object?>(), RpcDirection.Server));
        for (int round = 0; round < 64 && Current(connections).Phase != DeliveryPhase.PossessionPending; round++)
        {
            client.Acknowledge();
        }

        Assert.Equal([2, 3, 6], client.Received.Where(bunch => bunch is { Opened: true, Channel: < 8 and not 4 and not 5 and not 7 }).Select(bunch => bunch.Channel).Order());
        Assert.Equal(DeliveryPhase.PossessionPending, Current(connections).Phase);
        ConnectionResult result = client.SendActor(2, calls.Call(PlayerClasses.PlayerController.Class, FunctionNames.ServerAcknowledgePossession, new Dictionary<string, object?> { [PropertyNames.P] = actors.Pawn }, RpcDirection.Server));
        Assert.Contains(result.Event, (ConnectionEvent[])[ConnectionEvent.ReplySent, ConnectionEvent.Acknowledged]);
        Assert.Equal(DeliveryPhase.Possessed, Current(connections).Phase);
        Assert.True(raid.State.Player(new SessionPrincipal(42, allocation.MatchId)).PossessionAcknowledged);
        Assert.NotSame(player, Current(connections));
    }

    [Fact]
    public void Datagrams_without_the_reservation_credential_are_rejected()
    {
        RaidWorlds worlds = new(TestGameData.Raid, () => _now[0]);
        RaidAllocations allocations = new(new GameServerEndpoint("ares-raid", "127.0.0.1", 7777, "", false, "LOCAL"), ScenarioNames.TheDam, worlds, () => _now[0]);
        allocations.Reserve(new AllocationRequest(Ticket, ScenarioNames.TheDam, [42]));
        HandshakeServer handshake = new(GameBuild.NetworkChecksum, 0, clock: () => _now[0]);
        RaidConnections connections = new(handshake, new RoutingAuthenticator(allocations), worlds, packet => UdpPadding.Remove(packet), () => _now[0]);
        Client client = new(connections, new byte[RoutingAuthenticator.TokenBytes]);
        Assert.Equal(ConnectionEvent.RoutingRejected, client.SendRaw(Client.Initial()).Event);
    }

    /// <summary>
    /// A shot through walls: the client names each piece of the map it hit in full, so a few hits (six at most) are more than
    /// one packet holds. What the player does after it arrives too.
    /// </summary>
    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    public void A_shot_through_many_things_arrives_in_pieces(int hits)
    {
        (RaidWorlds worlds, RaidConnections connections, Client client, string matchId) = InRaid();
        ulong controller = worlds.Current!.State.Player(new SessionPrincipal(42, matchId)).Controller;
        BitWriter shot = Shot(controller, hits);
        Assert.InRange(shot.Length, RaidConnections.MaxPacketBytes * 8, long.MaxValue);

        client.SendInPieces(2, shot);
        client.SendInPieces(2, Shot(controller, 1));

        Assert.Equal((0, 0, hits + 1, 0, 0), Current(connections).BulletHitCounts);
        worlds.Leave(matchId, [42]);
    }

    /// <summary>The client's hits and its readiness for the end of the round share the controller's channel, where the second waits for the first.</summary>
    [Fact]
    public void A_player_who_shot_through_many_things_still_gets_their_end_of_round()
    {
        (RaidWorlds worlds, RaidConnections connections, Client client, string matchId) = InRaid();
        WorldState state = worlds.Current!.State;
        ulong controller = state.Player(new SessionPrincipal(42, matchId)).Controller;
        client.SendInPieces(2, Shot(controller, 4));

        Assert.Equal(AdminRefusal.None, Current(connections).Extract());
        TickUntil(@"^operator@\d+\.\d{3} transition@\d+\.\d{3}$");
        ActorContentBlock ready = state.Replication.Calls().Call(ClassPaths.PioneerSpectatorManagerComponent, FunctionNames.ServerReadyToSpectate, new Dictionary<string, object?>(), RpcDirection.Server);
        client.SendInPieces(2, ScriptedPlayer.ComponentContent(controller, PlayerClasses.SpectatorManagerComponent, ready));

        TickUntil(@"^operator@\d+\.\d{3} transition@\d+\.\d{3} ready@\d+\.\d{3} end@\d+\.\d{3}$");
        Assert.Equal(RaidOutcomes.Extracted, worlds.Current!.Player(42)!.End?.Outcome);
        worlds.Leave(matchId, [42]);
        return;

        void TickUntil(string departure)
        {
            for (int tick = 0; tick < 60 && !Regex.IsMatch(Current(connections).Departure, departure); tick++)
            {
                TickAnswered(connections, client);
            }

            Assert.Matches(departure, Current(connections).Departure);
        }
    }

    [Fact]
    public void A_client_that_goes_silent_among_many_arcs_loses_the_raid_like_any_other()
    {
        (RaidWorlds worlds, RaidConnections connections, Client client, string matchId) = InRaid();
        RaidWorld raid = worlds.Current!;
        RaidPlayer member = raid.Player(42)!;
        Vector3D spawn = member.Spawn.Location;
        for (int index = 0; index < 40; index++)
        {
            Vector3D start = new(spawn.X - 1000, spawn.Y - 2000 + (100 * index), spawn.Z + 2000);
            SplinePathPlacement route = new("Line", false) { Points = [start, start with { X = spawn.X }, start with { X = spawn.X + 1000 }] };
            ArcMeetings.Fly(raid.Arcs, start, index, route: route);
        }

        // The client answers until every ARC's frames build on ones it confirmed, then nothing more comes from it.
        for (int tick = 0; tick < 60; tick++)
        {
            TickAnswered(connections, client);
        }

        ConnectionResult? last = null;
        double silentSince = _now[0];
        while (_now[0] < silentSince + 70 && last is null or { Event: ConnectionEvent.KeepaliveSent })
        {
            last = Tick(connections) is [.., var result] ? result : null;
        }

        // The ARCs' frames do not end the connection early: a client that is back in time goes on.
        Assert.Equal(ConnectionEvent.TimedOut, last?.Event);
        Assert.InRange(_now[0] - silentSince, 59, 61);
        Assert.Equal((false, null), (member.Left, member.End));
        worlds.Leave(matchId, [42]);
        Assert.Equal(RaidOutcomes.Lost, worlds.Result(matchId, 42)?.Outcome);
    }

    [Fact]
    public void A_second_client_of_a_player_cannot_free_what_the_first_one_has_open()
    {
        (RaidWorlds worlds, RaidConnections connections, Client client, string matchId) = InRaid();
        RaidWorld raid = worlds.Current!;
        int container = raid.Loot.Containers[0].Index;
        Assert.True(raid.LootStates.TryHold(container, 42, _now[0]));

        // Whether it gets in or not, its end leaves the container to the client that has it open.
        Client second = client.Again(new IPEndPoint(IPAddress.Loopback, 40001));
        if (second.TryHandshake())
        {
            Join(second);
        }

        second.Quit();
        Assert.False(raid.LootStates.TryHold(container, 43, _now[0]));
        Assert.Equal(DeliveryPhase.Possessed, Current(connections).Phase);
        worlds.Leave(matchId, [42]);
    }

    [Fact]
    public void A_player_who_gets_back_in_after_a_crash_has_their_items_and_nothing_of_the_last_client_open()
    {
        (RaidWorlds worlds, RaidConnections connections, Client client, string matchId) = InRaid();
        RaidWorld raid = worlds.Current!;
        RaidPlayer member = raid.Player(42)!;
        RaidWeapons weapons = member.Weapons;
        ContainerItem?[] items = [.. member.Inventory.Containers.SelectMany(held => held.Items)];
        int container = raid.Loot.Containers[0].Index;
        Assert.True(raid.LootStates.TryHold(container, 42, _now[0]));

        Client again = client.Again(new IPEndPoint(IPAddress.Loopback, 40001));
        Assert.False(again.TryHandshake());
        _now[0] += RaidConnections.ReplaceableAfter;
        Assert.True(again.TryHandshake());
        Assert.False(raid.LootStates.TryHold(container, 43, _now[0]));
        Join(again);

        Assert.True(raid.LootStates.TryHold(container, 43, _now[0]));
        Assert.NotSame(weapons, member.Weapons);
        Assert.Equal(items, member.Inventory.Containers.SelectMany(held => held.Items));
        Assert.Equal((false, null), (member.Left, member.End));
        Assert.Equal(1, connections.Count);

        // The last client's packets change nothing any more.
        PlayerChannels channels = Current(connections);
        client.Quit();
        Assert.Same(channels, Current(connections));
        worlds.Leave(matchId, [42]);
    }

    /// <summary>A player whose packets cannot be sent does not take the other players' packets with them.</summary>
    [Fact]
    public async Task Packets_still_reach_the_others_when_one_cannot_be_sent()
    {
        RaidWorlds worlds = new(TestGameData.Raid, () => _now[0]);
        RaidAllocations allocations = new(new GameServerEndpoint("ares-raid", "127.0.0.1", 7777, "", false, "LOCAL"), ScenarioNames.TheDam, worlds, () => _now[0], maxPlayers: 2);
        Allocation allocation = allocations.Reserve(new AllocationRequest(Ticket, ScenarioNames.TheDam, [42, 43])).Allocation!;
        HandshakeServer handshake = new(GameBuild.NetworkChecksum, 0, clock: () => _now[0]);
        RaidConnections connections = new(handshake, new RoutingAuthenticator(allocations), worlds, packet => UdpPadding.Remove(packet), () => _now[0]);
        using Socket server = Bound();
        using Socket other = Bound();

        // The system refuses to send to everyone on a socket that did not ask for it.
        Connect(42, new IPEndPoint(IPAddress.Broadcast, 40000));
        Connect(43, (IPEndPoint)other.LocalEndPoint!);

        // Both are due their unanswered challenge again, in the same pass of the loop.
        _now[0] += 1.5;
        await using StringWriter output = new();
        using CancellationTokenSource stop = new();
        Task running = Serve(new RaidServer(server, connections, new JsonEventLog(output), () => _now[0]), stop.Token);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
        SocketReceiveFromResult received = await other.ReceiveFromAsync(new byte[2048], SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), timeout.Token);
        await stop.CancelAsync();
        await running;

        Assert.Equal(server.LocalEndPoint, received.RemoteEndPoint);
        Assert.Contains("""{"socket_error":"AccessDenied"}""", output.ToString(), StringComparison.Ordinal);
        return;

        static Task Serve(RaidServer raid, CancellationToken stopped) => Task.Run(() => raid.Run(stopped), CancellationToken.None);

        void Connect(long user, IPEndPoint peer)
        {
            Client client = new(connections, Convert.FromBase64String(allocation.RoutingTokenFor(user)), peer);
            client.Handshake();
            client.SendControl(new ControlHello(GameBuild.NetworkChecksum, user.ToString(CultureInfo.InvariantCulture), 0));
        }

        static Socket Bound()
        {
            Socket socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            return socket;
        }
    }

    /// <summary>Stopping the raid server sends a control failure to every connected player before closing.</summary>
    [Fact]
    public async Task Stopping_the_server_sends_control_failure_to_connected_players()
    {
        RaidWorlds worlds = new(TestGameData.Raid, () => _now[0]);
        RaidAllocations allocations = new(new GameServerEndpoint("ares-raid", "127.0.0.1", 7777, "", false, "LOCAL"), ScenarioNames.TheDam, worlds, () => _now[0], maxPlayers: 2);
        Allocation allocation = allocations.Reserve(new AllocationRequest(Ticket, ScenarioNames.TheDam, [42])).Allocation!;
        HandshakeServer handshake = new(GameBuild.NetworkChecksum, 0, clock: () => _now[0]);
        RaidConnections connections = new(handshake, new RoutingAuthenticator(allocations), worlds, packet => UdpPadding.Remove(packet), () => _now[0]);
        using Socket server = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        server.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        using Socket clientSocket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        clientSocket.Bind(new IPEndPoint(IPAddress.Loopback, 0));

        Client client = new(connections, Convert.FromBase64String(allocation.RoutingTokenFor(42)), (IPEndPoint)clientSocket.LocalEndPoint!);
        client.Handshake();
        client.SendControl(new ControlHello(GameBuild.NetworkChecksum, "42", 0));

        await using StringWriter output = new();
        using CancellationTokenSource stop = new();
        await stop.CancelAsync();
        new RaidServer(server, connections, new JsonEventLog(output), () => _now[0]).Run(stop.Token);

        byte[] buffer = new byte[2048];
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        SocketReceiveFromResult received = await clientSocket.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), timeout.Token);
        ConnectionEnvelope envelope = ConnectionEnvelope.Decode(buffer[..received.ReceivedBytes], fromServer: true);
        ConnectionPacket packet = ConnectionPacket.Read(new BitReader(envelope.Payload, envelope.PayloadBits), fromServer: true, RaidConnections.MaxPacketBytes);
        ChannelBunch control = Assert.Single(packet.Bunches, bunch => bunch.Channel == 0);
        ControlFailure failure = Assert.IsType<ControlFailure>(ControlMessage.Read(new BitReader(control.Payload, control.PayloadBits)));
        Assert.Contains("shutting down", failure.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, connections.Count);
    }

    // The next server tick, with what it did for the only player, in order; nothing when there was nothing to send.
    private IReadOnlyList<ConnectionResult> Tick(RaidConnections connections)
    {
        _now[0] = connections.NextTickAt is { } next && next > _now[0] ? next : _now[0] + RaidConnections.DefaultServiceInterval;
        return [.. connections.Poll().Select(entry => entry.Result)];
    }

    // The next server tick, all of whose packets reach the client, and the client's answer.
    private void TickAnswered(RaidConnections connections, Client client)
    {
        foreach (ConnectionResult sent in Tick(connections))
        {
            client.Receive(sent.Reply);
        }

        client.Acknowledge();
    }

    // A call of the client's bullet simulation: hits on pieces of the map the server has not named to it.
    private static BitWriter Shot(ulong controller, int hits)
    {
        const string Map = "/Game/Pioneer/Maps/Environments/Terrain_01/Terrain_01_Streaming_Cell_With_A_Long_Name";
        NetObjectReference package = new(NetObjectReference.PathGuid, NetObjectReference.None, Map);
        NetObjectReference level = new(NetObjectReference.PathGuid, new NetObjectReference(NetObjectReference.PathGuid, package, "Terrain_01"), "PersistentLevel");
        BulletHitReport report = new(FunctionNames.ServerHandleClientPenetrationHits, 8, 5f, [.. Enumerable.Range(0, hits).Select(Hit)], []);
        BitWriter parameters = new();
        report.WriteParameters(parameters);
        NetFieldTable table = new(GameReplication.Catalog, BulletProxyCall.ComponentClass);
        BitWriter block = new();
        new ActorFieldPayload(table.Field(report.Function).Index, parameters.ToArray(), parameters.Length).Write(block, table.Count);
        return ScriptedPlayer.ComponentContent(controller, BulletProxyCall.ComponentName, new ActorContentBlock(block.ToArray(), block.Length, false));

        HitResult Hit(int index)
        {
            Vector3D at = new(1000 * index, 0, 0);
            NetObjectReference actor = new(NetObjectReference.PathGuid, level, $"LandscapeStreamingProxy_{index}");
            return new HitResult
            {
                BlockingHit = true,
                Location = at,
                ImpactPoint = at,
                Normal = new Vector3D(0, 0, 1),
                ImpactNormal = new Vector3D(0, 0, 1),
                TraceStart = at with { X = at.X - 1000 },
                TraceEnd = at with { X = at.X + 1000 },
                HitObject = new ActorInstanceHandle(actor, -1, NetObjectReference.None),
                Component = new NetObjectReference(NetObjectReference.PathGuid, actor, "LandscapeHeightfieldCollisionComponent_0"),
            };
        }
    }

    // Logs a client in, once its handshake is done.
    private static void Join(Client client)
    {
        client.SendControl(new ControlHello(GameBuild.NetworkChecksum, "42", 0));
        client.SendControl(new ControlLogin("0", "/Game/Map?EncryptionToken=42?HandshakeId=7", new UniqueNetId(5, "42", "", false, false), "WIN"));
        client.SendControl(new ControlNetspeed(50000), new ControlJoin());
    }

    // A player alone in the raid, in control of their character.
    private (RaidWorlds Worlds, RaidConnections Connections, Client Client, string MatchId) InRaid()
    {
        RaidWorlds worlds = new(TestGameData.Raid, () => _now[0], ScriptedLighting, () => 7);
        RaidAllocations allocations = new(new GameServerEndpoint("ares-raid", "127.0.0.1", 7777, "", false, "LOCAL"), ScenarioNames.TheDam, worlds, () => _now[0]);
        Allocation allocation = allocations.Reserve(new AllocationRequest(Ticket, ScenarioNames.TheDam, [42])).Allocation!;
        HandshakeServer handshake = new(GameBuild.NetworkChecksum, 0, clock: () => _now[0]);
        RaidConnections connections = new(handshake, new RoutingAuthenticator(allocations), worlds, packet => UdpPadding.Remove(packet), () => _now[0]);
        Client client = new(connections, Convert.FromBase64String(allocation.Routes[0].RoutingToken));
        client.Handshake();
        Join(client);
        AcknowledgeUntil(DeliveryPhase.InitialLevelsPending);
        WorldState state = worlds.Current!.State;
        WorldPlayer actors = state.Player(new SessionPrincipal(42, allocation.MatchId));
        RpcCodec calls = state.Replication.Calls(state.Objects([actors.Controller, actors.PlayerState, actors.Pawn, state.GameState.Guid]));
        client.SendActor(2, calls.Call(PlayerClasses.PlayerController.Class, FunctionNames.ServerNotifyHasLoadedInitialLevels, new Dictionary<string, object?>(), RpcDirection.Server));
        AcknowledgeUntil(DeliveryPhase.PossessionPending);
        client.SendActor(2, calls.Call(PlayerClasses.PlayerController.Class, FunctionNames.ServerAcknowledgePossession, new Dictionary<string, object?> { [PropertyNames.P] = actors.Pawn }, RpcDirection.Server));
        Assert.Equal(DeliveryPhase.Possessed, Current(connections).Phase);
        return (worlds, connections, client, allocation.MatchId);

        void AcknowledgeUntil(DeliveryPhase phase)
        {
            for (int round = 0; round < 64 && Current(connections).Phase != phase; round++)
            {
                client.Acknowledge();
            }

            Assert.Equal(phase, Current(connections).Phase);
        }
    }

    private const string ScriptedLighting = "Lighting.GreyMorning";

    private static PlayerChannels Current(RaidConnections connections) => Assert.IsType<PlayerChannels>(Assert.Single(connections.Players).Player);

    // A client sending padded datagrams with its routing credential; it acknowledges every server packet and
    // only advances a reliable sequence when the server accepted the bunch.
    private sealed class Client(RaidConnections connections, byte[] token, IPEndPoint? peer = null)
    {
        private const int ClientId = 3;
        private const int Mtu = RaidConnections.MaxPacketBytes;

        private readonly Dictionary<int, int> _reliable = [];
        private readonly HashSet<int> _opened = [];
        private int _sequence;
        private int _lastServer;
        private int _seed;

        public List<ChannelBunch> Received { get; } = [];

        public int LargestDatagram { get; private set; }

        public static byte[] Initial() =>
            new HandshakePacket(new StatelessPrefix(0, ClientId, false, 4, 4, (byte)HandshakeType.Initial, 0, GameBuild.NetworkChecksum), 0, 0, 0, new byte[20], new byte[8]).Encode();

        public ConnectionResult SendRaw(byte[] packet) => connections.Handle([.. UdpPadding.Add(packet), .. token, 0], peer ?? s_peer);

        // The same player's next client, on another port.
        public Client Again(IPEndPoint from) => new(connections, token, from);

        // Closes the connection as a client that quits does; the server may have ended it already.
        public void Quit()
        {
            BitWriter writer = new();
            new ControlCloseReason("Quit").Write(writer);
            SendReliable(new ChannelBunch(0, writer.ToArray(), writer.Length) { Name = ChannelName.Control });
        }

        public void Handshake() => Assert.True(TryHandshake());

        // Whether the server answers the client's first packet; if so, the client completes the handshake.
        public bool TryHandshake()
        {
            if (SendRaw(Initial()).Reply is not { } answer)
            {
                return false;
            }

            HandshakePacket challenge = HandshakePacket.Decode(answer);
            Assert.NotNull(SendRaw((challenge with { Prefix = challenge.Prefix with { PacketType = (byte)HandshakeType.Response } }).Encode()).Reply);
            SequenceSeeds seeds = SequenceSeeds.FromCookie(challenge.Cookie);
            _sequence = seeds.ClientPacket;
            _lastServer = (seeds.ServerPacket - 1) & PacketSequence.Mask;
            _seed = seeds.ClientPacket & (ChannelBunch.SequenceCount - 1);
            return true;
        }

        public List<ControlMessage> SendControl(params ControlMessage[] messages)
        {
            BitWriter writer = new();
            foreach (ControlMessage message in messages)
            {
                message.Write(writer);
            }

            ConnectionResult result = SendReliable(new ChannelBunch(0, writer.ToArray(), writer.Length) { Name = ChannelName.Control });
            Assert.True(result.Event is ConnectionEvent.ReplySent or ConnectionEvent.Acknowledged, $"{result.Event}: {result.Detail}");
            return Read(result.Reply);
        }

        public ConnectionResult SendActor(int channel, ActorContentBlock block)
        {
            BitWriter writer = new();
            block.Write(writer);
            ConnectionResult result = SendReliable(new ChannelBunch(channel, writer.ToArray(), writer.Length) { Name = ChannelName.Actor });
            Read(result.Reply);
            return result;
        }

        // Splits a reliable actor bunch as the engine does. The network swaps the first two packets (the late one no longer
        // counts), doubles each and loses the last one, so the client sends the lost pieces again.
        public void SendInPieces(int channel, BitWriter content)
        {
            const int PieceBytes = 918;
            byte[][] parts = [.. content.ToArray().Chunk(PieceBytes)];
            byte[][] packets = [.. parts.Select((_, index) => Packet([Piece(index)]))];
            if (packets.Length > 1)
            {
                (packets[0], packets[1]) = (packets[1], packets[0]);
            }

            foreach (byte[] packet in packets[..^1])
            {
                SendRaw(packet);
                Assert.Equal(ConnectionEvent.ReplayedPacket, SendRaw(packet).Event);
            }

            for (int index = 0; index < parts.Length; index++)
            {
                Assert.Equal(ConnectionEvent.Acknowledged, SendRaw(Packet([Piece(index)])).Event);
            }

            _reliable[channel] = Sequence(parts.Length - 1);
            return;

            int Sequence(int index) => (_reliable.GetValueOrDefault(channel, _seed) + 1 + index) & (ChannelBunch.SequenceCount - 1);

            ChannelBunch Piece(int index) => new(channel, parts[index], Math.Min(parts[index].Length * 8L, content.Length - (index * PieceBytes * 8L)))
            {
                Name = ChannelName.Actor,
                Sequence = Sequence(index),
                Piece = parts.Length > 1 ? new BunchPiece(index == 0, index == parts.Length - 1) : null,
            };
        }

        public void Acknowledge() => Read(Send([]).Reply);

        public void Receive(byte[]? packet) => Read(packet);

        private ConnectionResult SendReliable(ChannelBunch bunch)
        {
            int sequence = (_reliable.GetValueOrDefault(bunch.Channel, _seed) + 1) & (ChannelBunch.SequenceCount - 1);
            ChannelBunch numbered = bunch with { Sequence = sequence, Opened = bunch.Channel == 0 && _opened.Add(0) };
            ConnectionResult result = Send([numbered]);
            if (result.Event is ConnectionEvent.ReplySent or ConnectionEvent.Acknowledged)
            {
                _reliable[bunch.Channel] = sequence;
            }
            else
            {
                _opened.Remove(0);
            }

            return result;
        }

        private ConnectionResult Send(IReadOnlyList<ChannelBunch> bunches) => SendRaw(Packet(bunches));

        private byte[] Packet(IReadOnlyList<ChannelBunch> bunches)
        {
            BitWriter writer = new();
            new ConnectionPacket(new NotificationHeader(_sequence, _lastServer, [uint.MaxValue]), bunches).Write(writer, fromServer: false, Mtu);
            _sequence = (_sequence + 1) & PacketSequence.Mask;
            return new ConnectionEnvelope(0, ClientId, writer.ToArray(), writer.Length).Encode(fromServer: false);
        }

        private List<ControlMessage> Read(byte[]? reply)
        {
            if (reply is null)
            {
                return [];
            }

            // The engine drops datagrams above its packet size.
            Assert.InRange(reply.Length, 1, Mtu);
            LargestDatagram = Math.Max(LargestDatagram, reply.Length);
            ConnectionEnvelope envelope = ConnectionEnvelope.Decode(reply, fromServer: true);
            ConnectionPacket packet = ConnectionPacket.Read(new BitReader(envelope.Payload, envelope.PayloadBits), fromServer: true, Mtu);
            _lastServer = packet.Notification.Sequence;
            Received.AddRange(packet.Bunches);
            List<ControlMessage> messages = [];
            foreach (ChannelBunch bunch in packet.Bunches.Where(bunch => bunch is { Channel: 0, PackageExports: false }))
            {
                BitReader reader = new(bunch.Payload, bunch.PayloadBits);
                while (reader.Remaining > 0)
                {
                    messages.Add(ControlMessage.Read(reader));
                }
            }

            return messages;
        }
    }
}
