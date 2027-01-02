using Ares.Raid.Transport;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>
/// Another player's character whose frame is larger than a packet: it goes once, the next frame waits for the client's answer,
/// and then builds on what the client has.
/// </summary>
public sealed class ObservedLargeFrameTests
{
    private const double Tick = 0.1;
    private const int PacketBits = (RaidConnections.MaxPacketBytes * 8) - 512;

    private readonly ScriptedPlayer _player = new();
    private readonly ScriptedPlayer _watcher;
    private readonly int _channel;
    // The character's state at every movement so far, and the movements whose state reached the client.
    private readonly Dictionary<uint, IReadOnlyDictionary<int, PendulumSlot>> _states = [];
    private readonly HashSet<uint> _known = [];
    private double _at;

    public ObservedLargeFrameTests()
    {
        _watcher = new ScriptedPlayer(_player, 43);
        _player.Possess();
        _watcher.Possess();
        (_, _at) = _player.Settle(30, 101);
        (_, _at) = _watcher.Settle(30, _at);
        _channel = _player.Raid.Channels.ObservedState(0) + 1;
        _known.Add(Remember());
        for (int step = 0; step < 100 && (step < 5 || _watcher.Channels.LootWaiting > 0 || _watcher.Channels.LootChannelsInUse > 0); step++)
        {
            Serve();
        }

        Move();
        Assert.Single(Serve());
        _watcher.Io.Sender.TakeTimings();
    }

    private PlayerMotion Motion => _player.Member.Motion!;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_next_frame_waits_for_the_answer_to_a_large_one(bool lost)
    {
        uint before = Motion.Tick;
        _watcher.HoldAcknowledgements = true;
        _watcher.LoseLargePackets = lost ? 1 : 0;
        Move(large: true);
        uint large = Motion.Tick;
        List<Frame> sent = Serve();
        Assert.Equal(lost ? [] : [(before, large)], sent.Select(frame => (frame.Baseline, frame.Latest)));
        Assert.All(sent, frame => Assert.InRange(frame.Bits, PacketBits + 1, long.MaxValue));
        Assert.Equal(0, _watcher.LoseLargePackets);

        for (int step = 0; step < 5; step++)
        {
            Move();
            Assert.Empty(Serve());
        }

        Assert.Equal(1, _watcher.Io.Sender.TakeTimings().UnreliableSplits.Count);

        // A lost piece loses all of it: what was large comes again, from the state the client has.
        _watcher.HoldAcknowledgements = false;
        _watcher.AcknowledgeSent(received: !lost);
        Move();
        Frame next = Assert.Single(Serve());
        Assert.Equal((lost ? before : large, Motion.Tick), (next.Baseline, next.Latest));
        Assert.Equal(lost, next.Bits > PacketBits);

        uint latest = Motion.Tick;
        Move();
        Frame small = Assert.Single(Serve());
        Assert.Equal((latest, Motion.Tick), (small.Baseline, small.Latest));
        Assert.InRange(small.Bits, 1, PacketBits / 2);
        Assert.Equal(lost ? 1 : 0, _watcher.Io.Sender.TakeTimings().UnreliableSplits.Count);
    }

    [Fact]
    public void A_lost_final_frame_is_retransmitted_without_new_movement()
    {
        uint confirmed = Motion.Tick;
        _watcher.HoldAcknowledgements = true;
        Move();
        uint finalTick = Motion.Tick;
        Frame first = Assert.Single(Serve());
        Assert.Equal((confirmed, finalTick), (first.Baseline, first.Latest));

        // The watcher never received that final frame, and the observed player stops sending new ticks.
        _watcher.HoldAcknowledgements = false;
        _watcher.AcknowledgeSent(received: false);

        Frame resent = Assert.Single(Serve());
        Assert.Equal((confirmed, finalTick), (resent.Baseline, resent.Latest));

        // Once the retransmission is confirmed, no duplicate frame is sent while Motion.Tick stays unchanged.
        Assert.Empty(Serve());
    }

    // The character's next movement; a large one adds a state with many entries, which stays.
    private void Move(bool large = false)
    {
        PlayerMotion last = Motion;
        Vector3D position = last.Motion.Position;
        _player.Member.Publish(last with
        {
            Tick = last.Tick + 1,
            Motion = last.Motion with { Position = position with { X = position.X + 10 } },
            Weapons = large ? [.. last.Weapons, LargeState()] : last.Weapons,
        });
        Remember();
    }

    // Any large state does; an ARC's damage is one.
    private PendulumVariable LargeState()
    {
        IReadOnlyDictionary<int, PendulumSlot> state = _states[Motion.Tick];
        ArcDamageTable damage = new([.. Enumerable.Range(1, ArcDamageTable.LargeCapacity).Select(part => new ArcDamageEntry(new Vector3D(part * 1000, part * 2000, part * 300),
            0.5, -0.5, -part, 100 + part, (uint)part, true, (byte)part, default, default, ArcDamageType.Explosive, 1, 0))], []);
        IReadOnlyList<PendulumValue> values = damage.Values(ArcDamageTable.LargeDescriptorId);
        int pages = (PendulumCodec.Default.Value(ArcDamageTable.LargeDescriptorId, values).Length + 255) / 256;
        return new PendulumVariable(state.Keys.Max() + 1, state.Values.Max(slot => slot.Position + slot.Size), pages, ArcDamageTable.LargeDescriptorId, values);
    }

    private uint Remember()
    {
        _states[Motion.Tick] = _player.Member.Observed.At(TestGameData.Data, Motion, true, 0);
        return Motion.Tick;
    }

    // Serves the watcher; the character's frames that reached them, each of which gives the state of its movement.
    private List<Frame> Serve()
    {
        _watcher.Sent.Clear();
        _watcher.Service(_at += Tick);
        List<Frame> frames = [];
        int fields = _player.Raid.State.Replication.Calls().Fields(PlayerClasses.Pawn.Class).Count;
        foreach (ChannelBunch bunch in _watcher.Sent.Where(bunch => bunch.Channel == _channel && bunch.Sequence is null))
        {
            ActorContentBlock block = ActorContentBlock.Read(new BitReader(bunch.Payload, bunch.PayloadBits));
            BitReader reader = new(block.Payload, block.PayloadBits);
            ActorFieldPayload payload = ActorFieldPayload.Read(reader, fields);
            BitReader content = new(payload.Payload, payload.PayloadBits);
            Assert.True(content.ReadBit());
            BlackboardUpdateHeader header = BlackboardUpdate.ReadHeader(content);
            Assert.False(header.Reset);
            Assert.Contains(header.Baseline, _known);
            Dictionary<int, PendulumSlot> state = PendulumCodec.Others.ReadFrame(content, _states[header.Baseline]);
            Assert.All(_states[header.Latest].Values, slot => Assert.Equal(slot.DescriptorId, state[slot.Slot].DescriptorId));
            foreach (PendulumSlot damage in _states[header.Latest].Values.Where(slot => slot.DescriptorId == ArcDamageTable.LargeDescriptorId))
            {
                Assert.Equal(damage.Value, state[damage.Slot].Value);
            }

            _known.Add(header.Latest);
            frames.Add(new Frame(header.Baseline, header.Latest, bunch.PayloadBits));
        }

        return frames;
    }

    private readonly record struct Frame(uint Baseline, uint Latest, long Bits);
}
