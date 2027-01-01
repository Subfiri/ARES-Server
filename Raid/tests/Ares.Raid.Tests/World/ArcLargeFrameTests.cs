using Ares.Common.GameData;
using Ares.Raid.Transport;
using Ares.Raid.World;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>
/// A blast that damages every part of a large ARC can make a frame larger than a packet, since each damaged part has an entry
/// in the ARC's state. The client still gets it, and gets it once.
/// </summary>
public class ArcLargeFrameTests
{
    private const double Tick = 1.0 / 30;

    // More does not fit into one packet, which also has its own header.
    private const int PacketBits = (RaidConnections.MaxPacketBytes * 8) - 512;

    private static readonly Dictionary<int, PendulumSlot> s_nothing = [];

    // Damages every part of what it reaches a little.
    private static readonly ArcExplosion s_blast = ArcSelfDestructTests.Blast with
    {
        Damage = [new ArcAttackDamage(ArcDamageType.Explosive, 1)],
        Area = ArcSelfDestructTests.Blast.Area with { Radius = 20_000 },
    };

    private readonly ScriptedPlayer _player;
    private readonly Dictionary<int, Client> _clients = [];
    private double _at = 100;
    private uint _input;

    public ArcLargeFrameTests()
        : this(null)
    {
    }

    private protected ArcLargeFrameTests(RaidGameData? game) => _player = new ScriptedPlayer(gameData: game);

    /// <summary>The large ARCs, and how many of the packets after the blast are lost.</summary>
    public static TheoryData<string, int> Blasts => new()
    {
        { nameof(Arcs.Leaper), 0 },
        { nameof(Arcs.Leaper), 1 },
        { nameof(Arcs.Leaper), 3 },
        { nameof(Arcs.Bastion), 0 },
        { nameof(Arcs.Bastion), 1 },
        { nameof(Arcs.Bastion), 3 },
        { nameof(Arcs.Bombardier), 0 },
        { nameof(Arcs.Bombardier), 1 },
        { nameof(Arcs.Bombardier), 3 },
        { nameof(Arcs.Queen), 0 },
        { nameof(Arcs.Queen), 1 },
        { nameof(Arcs.Queen), 3 },
        { nameof(Arcs.Bully), 0 },
        { nameof(Arcs.Bully), 1 },
        { nameof(Arcs.Bully), 3 },
        { nameof(Arcs.Matriarch), 0 },
        { nameof(Arcs.Matriarch), 3 },
        { nameof(Arcs.Rocketeer), 0 },
        { nameof(Arcs.Rocketeer), 1 },
    };

    [Theory]
    [MemberData(nameof(Blasts))]
    public void A_blast_on_all_parts_reaches_the_client_within_a_few_ticks(string kind, int lost)
    {
        // The damage of a Rocketeer's 37 parts or a Bastion's 52 just fits into a packet, that of a Bombardier's 53, a Bully's 60, a Leaper's 64, a Queen's 87 or a
        // Matriarch's 96 does not. One that walks as it learned to sways where it stands, so its frame also has where its legs are: that is too much for a Bastion's.
        WorldArc arc = Assert.Single(Spawn(Arcs.All.Single(arc => arc.Name.Equals(kind, StringComparison.OrdinalIgnoreCase)), 1));
        bool sways = _player.Raid.GameData.ArcBuilds[arc.Class].Gaits is not null;
        bool large = kind is nameof(Arcs.Leaper) or nameof(Arcs.Bombardier) or nameof(Arcs.Queen) or nameof(Arcs.Bully) or nameof(Arcs.Matriarch)
            || (sways && kind is nameof(Arcs.Bastion));
        ArcHealth health = _player.Raid.Arcs.Health(arc)!;
        Assert.Empty(health.Table.Entries);

        Strike();
        Assert.Equal(health.Model.Parts.Count, health.Table.Entries.Count);
        _player.LoseLargePackets = lost;
        int ticks = 0;
        do
        {
            Step();
            ticks++;
        }
        while (ticks < 20 && !KnowsDamage(arc));

        // At this distance a frame goes every tick or every other one, and that of a giant, which walks about meanwhile, every third at least.
        int apart = arc.Class.Feet is null ? 2 : 3;
        Assert.InRange(ticks, lost + 1, (apart * lost) + 2);
        Assert.Equal(0, _player.LoseLargePackets);
        Assert.Equal(large ? lost + 1 : 0, _player.Io.Sender.TakeTimings().UnreliableSplits.Count);
        Assert.Equal(large, _clients[arc.Index].Largest > PacketBits);

        // What changes later builds on it, in small frames.
        _clients[arc.Index].Largest = 0;
        Assert.True(_player.Raid.Arcs.ForceAlertness(arc, new ArcForcedAlertness(ArcAiState.Alert, 0)));
        for (int step = 0; step < 40; step++)
        {
            Step();
        }

        Assert.InRange(_clients[arc.Index].Largest, 1, PacketBits / 2);
        Assert.True(KnowsDamage(arc));
        Assert.Equal(_player.Raid.Arcs.State(arc)[arc.Class.Blackboard.AiStateSlot].Value, _clients[arc.Index].Value(arc.Class.Blackboard.AiStateSlot));
        Assert.Null(_player.Io.Sender.TakeTimings().Dropped);
    }

    /// <summary>Until the client answers, no ARC's large frame is sent again: each goes once per answer.</summary>
    [Fact]
    public void Ten_arcs_hit_at_once_each_send_their_large_frame_once()
    {
        List<WorldArc> arcs = Spawn(Arcs.Leaper, 10);
        _player.Io.Sender.TakeTimings();
        Strike();
        _player.HoldAcknowledgements = true;

        // One that moves has just sent a frame, and the next one of the farthest is due a third of a second after that.
        Assert.All(arcs, arc => Assert.InRange(ArcFrames.Interval(ArcRoutes.Distance(_player.Raid.Arcs.Pose(arc).Location, _player.Member.Spawn.Location)), 0, 10 * Tick));
        for (int step = 0; step < 12; step++)
        {
            Step();
        }

        OversizedBunches splits = _player.Io.Sender.TakeTimings().UnreliableSplits;
        Assert.Equal(arcs.Count, splits.Count);
        Assert.All(arcs, arc => Assert.Equal(1, _clients[arc.Index].LargeFrames));

        // The client answers: it has all of them, and what follows is small again.
        _player.HoldAcknowledgements = false;
        for (int step = 0; step < 40; step++)
        {
            Step();
        }

        Assert.All(arcs, arc => Assert.True(KnowsDamage(arc)));
        Assert.Equal(0, _player.Io.Sender.TakeTimings().UnreliableSplits.Count);
    }

    /// <summary>A client that first meets an ARC without one of its thrusters gets it whole, then sees the thruster break.</summary>
    [Fact]
    public void A_thruster_lost_before_the_client_has_the_arc_breaks_in_a_frame_after_the_open()
    {
        _player.Possess();
        (_input, _at) = _player.Settle(30, _at);
        WorldArcs arcs = _player.Raid.Arcs;
        Vector3D at = _player.Member.Spawn.Location;
        at = at with { X = at.X + 1500, Z = at.Z + 300 };
        WorldArc arc = arcs.Spawn(Arcs.Wasp, at, default)!;
        for (int shot = 0; shot < 20 && arcs.Health(arc)!.Life == ArcLife.Alive; shot++)
        {
            arcs.Shoot(arc, "Thruster_L_01", ArcDamageSamples.FerroI, 300, at, 7);
        }

        Assert.Equal(ArcLife.Broken, arcs.Health(arc)!.Life);
        Client client = new(arc);
        _clients[arc.Index] = client;
        for (int step = 0; step < 300 && client.Frames == 0; step++)
        {
            Step();
        }

        Assert.Equal(1, client.Frames);
        Assert.False(KnowsDamage(arc));
        for (int step = 0; step < 300 && client.Frames == 1; step++)
        {
            Step();
        }

        Assert.True(KnowsDamage(arc));
    }

    // ARCs next to the player whose channels the client has.
    private List<WorldArc> Spawn(ArcClass arcClass, int count)
    {
        _player.Possess();
        (_input, _at) = _player.Settle(30, _at);
        WorldArcs arcs = _player.Raid.Arcs;
        Vector3D place = _player.Member.Spawn.Location;
        List<WorldArc> spawned = [];
        for (int index = 0; index < count; index++)
        {
            WorldArc arc = arcs.Spawn(arcClass, place with { X = place.X + 1500 + (index * 1000), Z = place.Z + 300 }, default)!;
            Assert.True(arcs.ForceAlertness(arc, new ArcForcedAlertness(ArcAiState.Idle, 0)));
            _clients[arc.Index] = new Client(arc);
            spawned.Add(arc);
        }

        for (int step = 0; step < 300 && _clients.Values.Any(client => client.Frames == 0); step++)
        {
            Step();
        }

        // The rest of each ARC follows on its channel; standing still, it then sends nothing more.
        Assert.All(_clients.Values, client => Assert.NotEqual(0, client.Frames));
        for (int step = 0; step < 30; step++)
        {
            Step();
        }

        return spawned;
    }

    private bool KnowsDamage(WorldArc arc)
    {
        int slot = arc.Class.Blackboard.DamageSlot;
        return _clients[arc.Index].Value(slot).AsSpan().SequenceEqual(_player.Raid.Arcs.State(arc)[slot].Value);
    }

    private void Strike() => _player.Raid.Arcs.Strike(s_blast, _player.Member.Spawn.Location, _at);

    private void Step()
    {
        _at += Tick;
        _player.Input(_input, _input + 1);
        _input++;
        _player.Sent.Clear();
        _player.Worlds.Tick(_at);
        _player.Service(_at);
        foreach (Client client in _clients.Values)
        {
            client.Receive(_player.Sent, _player.Raid.Arcs);
        }
    }

    // What the client has of one ARC: it reads each frame against the one it is coded against.
    private sealed class Client(WorldArc arc)
    {
        private readonly Dictionary<uint, IReadOnlyDictionary<int, PendulumSlot>> _states = [];
        private int _channel = -1;
        private uint _latest;

        public int Frames => _states.Count;

        public long Largest { get; set; }

        public int LargeFrames { get; private set; }

        // The value it has in a slot now.
        public byte[] Value(int slot) => _states[_latest][slot].Value;

        public void Receive(IEnumerable<ChannelBunch> bunches, WorldArcs arcs)
        {
            foreach (ChannelBunch bunch in bunches)
            {
                if (Opens(bunch))
                {
                    (_channel, _latest) = (bunch.Channel, ArcFrames.First);
                    _states[_latest] = arcs.OpenState(arc);
                }
                else if (bunch.Channel == _channel && bunch is { Sequence: null } && Frame(bunch) is { } reader)
                {
                    BlackboardUpdateHeader header = BlackboardUpdate.ReadHeader(reader);
                    _states[header.Latest] = PendulumCodec.Others.ReadFrame(reader, header.Reset ? s_nothing : _states[header.Baseline]);
                    _latest = header.Latest;
                    Largest = Math.Max(Largest, bunch.PayloadBits);
                    LargeFrames += bunch.PayloadBits > PacketBits ? 1 : 0;
                }
            }
        }

        private bool Opens(ChannelBunch bunch)
        {
            if (!bunch.Opened || bunch.CloseReason is not null || !bunch.MustBeMapped)
            {
                return false;
            }

            BitReader reader = new(bunch.Payload, bunch.PayloadBits);
            MustMapGuids.Read(reader);
            return NetGuid.Read(reader) == arc.Guid;
        }

        // The state in a bunch of the ARC's channel; null when it carries something else.
        private BitReader? Frame(ChannelBunch bunch)
        {
            ActorContentBlock block = ActorContentBlock.Read(new BitReader(bunch.Payload, bunch.PayloadBits));
            ActorFieldPayload payload = ActorFieldPayload.Read(new BitReader(block.Payload, block.PayloadBits), arc.Class.Blackboard.FieldCount);
            BitReader reader = new(payload.Payload, payload.PayloadBits);
            return payload.Index == arc.Class.Blackboard.Field && reader.ReadBit() ? reader : null;
        }
    }
}
