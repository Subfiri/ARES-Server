using Ares.Common.GameData;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>What clients are told of ARCs beside their state: the tags they pose them by, whom they hang on, and the parts a stun shows on.</summary>
public sealed class ArcStatusTests
{
    private const double Step = 0.1;

    [Fact]
    public void Clients_see_a_tick_jump_hang_on_the_raider_it_reached_and_come_off()
    {
        Hold scene = new();
        int place = Assert.IsType<int>(scene.Raider.Member.Grabs.PlaceOf(scene.Tick.Index));
        int[] channels = [.. scene.Players.Select(scene.Channel)];
        Assert.All(scene.Players.Zip(channels), connection =>
        {
            (ScriptedPlayer player, int channel) = connection;
            List<ChannelBunch> told = Told(player, channel);
            int warned = told.FindIndex(bunch => Same(bunch, scene.Begins(channel, GameNames.ArcStatusTags.JumpBehavior)));
            int tookOff = told.FindIndex(bunch => Same(bunch, scene.Begins(channel, GameNames.ArcStatusTags.Jumping)));
            int attached = told.FindIndex(bunch => scene.AttachedTo(bunch) == (scene.Raider.Player.Pawn, place));
            Assert.True(warned >= 0 && warned < tookOff && tookOff < attached, $"{warned}, {tookOff}, {attached}");
            player.Sent.Clear();
        });

        scene.Raider.Member.Grabs.Release(scene.Tick.Index, scene.Raider.Raid.WorldSeconds(scene.Now));
        scene.Until(static () => false, 0.5, required: false);
        Assert.All(scene.Players.Zip(channels), connection =>
            Assert.Contains(Told(connection.First, connection.Second), bunch => Same(bunch, scene.Raider.Raid.Arcs.HoldBunch(scene.Tick, connection.Second, null, 0))));
    }

    [Fact]
    public void One_who_reconnects_while_held_is_told_only_once_they_have_their_character()
    {
        Hold scene = new();
        WorldArcs arcs = scene.Raider.Raid.Arcs;
        scene.Raider.Channels.Closed();
        ScriptedPlayer again = new(scene.Raider, scene.Raider.Principal.UserId, reserved: true);
        again.Flush("start");
        Serve();
        int channel = scene.Channel(again);
        Assert.DoesNotContain(Told(again, channel), bunch => scene.AttachedTo(bunch) is not null);

        again.Possess();
        Serve();
        Assert.Contains(Told(again, channel), bunch => scene.AttachedTo(bunch)?.Character == again.Player.Pawn);
        return;

        void Serve()
        {
            for (int step = 0; step < 10; step++)
            {
                scene.Now += Step;
                again.Service(scene.Now);
            }

            Assert.NotEqual(0UL, arcs.HeldBy(scene.Tick));
        }
    }

    [Theory]
    [InlineData(nameof(Arcs.Wasp), 4)]
    [InlineData(nameof(Arcs.Shredder), 4)]
    [InlineData(nameof(Arcs.Rocketeer), 5)]
    [InlineData(nameof(Arcs.Leaper), 8)]
    public void A_stun_shows_on_every_thruster_and_leg_it_has_left_until_it_is_over(string name, int parts)
    {
        WorldArcs arcs = new ArcYard { Moves = false }.Build();
        WorldArc arc = arcs.Spawn(Arcs.Find(name)!, new Vector3D(0, 0, 300), default)!;
        arcs.Advance(0);
        ArcDamagePart[] shown = [.. arcs.Health(arc)!.Model.Parts.Where(part => ArcHealthService.ShowsStun(arc.Class, part))];
        Assert.NotNull(arcs.Break(arc, shown[0].Bone));
        Assert.True(arcs.Stun(arc, 7, 0.3));
        Assert.True(arcs.Stun(arc, 8, 0.3));
        ArcPartStunMessage begun = Assert.Single(Stuns(arcs, arc));
        Assert.Equal((true, parts - 1), (begun.Stunned, begun.Parts.Count));
        Assert.DoesNotContain(shown[0].PartId, begun.Parts);

        // A client that comes now is told of it too, and a part that breaks meanwhile is named free of it with the others.
        arcs.Advance(7.9);
        Assert.Contains(begun, arcs.FireLog(arc).Running());
        Assert.NotNull(arcs.Break(arc, shown[1].Bone));
        Assert.Single(Stuns(arcs, arc));
        arcs.Advance(8.1);
        ArcPartStunMessage over = Stuns(arcs, arc)[^1];
        Assert.False(over.Stunned);
        Assert.Equal(begun.Parts, over.Parts);
        Assert.Empty(arcs.FireLog(arc).Running().OfType<ArcPartStunMessage>());
    }

    [Fact]
    public void A_stun_no_longer_shows_on_an_arc_that_dies()
    {
        WorldArcs arcs = new ArcYard { Moves = false }.Build();
        WorldArc arc = arcs.Spawn(Arcs.Shredder, new Vector3D(0, 0, 300), default)!;
        arcs.Advance(0);
        Assert.True(arcs.Stun(arc, 7, 0.3));
        arcs.Advance(1);
        Assert.True(arcs.Kill(arc));
        arcs.Advance(1.1);
        List<ArcPartStunMessage> told = Stuns(arcs, arc);
        Assert.Equal([true, false], told.Select(static message => message.Stunned));
        Assert.Equal(told[0].Parts, told[1].Parts);
    }

    [Fact]
    public void Each_stunned_part_is_a_call_of_its_own_on_the_health_service()
    {
        ScriptedPlayer session = new();
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc arc = arcs.Spawn(Arcs.Shredder, session.Member.Spawn.Location, default)!;
        ArcPartStunMessage message = new(0, [3, 5], true);
        Assert.True(WorldArcs.IsCall(message));
        ChannelBunch bunch = arcs.CallBunch(arc, 5, [message]);
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        foreach (int part in message.Parts)
        {
            StableSubobjectContent content = StableSubobjectContent.Read(reader);
            (string function, Dictionary<string, object?> told) = session.Raid.State.Replication.Calls().ReadCall(ArcHealthService.ComponentClass, content.Content, RpcDirection.Multicast);
            Assert.Equal((arc.HealthService, ArcHealthService.PartStunChanged), (content.Guid, function));
            Assert.Equal(ArcHealthService.PartStun(part, true), told);
        }

        Assert.Equal(0, reader.Remaining);
    }

    [Fact]
    public void A_jump_plays_its_effects_on_the_ability_system_and_names_the_body_the_take_off_attaches_to()
    {
        ScriptedPlayer session = new();
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc arc = arcs.Spawn(Arcs.Leaper, session.Member.Spawn.Location, default)!;
        ArcJumpEffectMessage[] messages = [new(0, Lands: false, 450, default), new(0, Lands: true, 450, new Vector3D(100, -200, 50))];
        Assert.All(messages, message => Assert.True(WorldArcs.IsCall(message)));
        ChannelBunch bunch = arcs.CallBunch(arc, 5, messages);
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        GameplayTagTable tags = session.Raid.GameData.Data.GameplayTags;
        foreach (GameplayCueExecutedCall expected in (GameplayCueExecutedCall[])
            [ArcJumpEffects.Takeoff(Tag(GameNames.ArcJumpCues.Takeoff), arc.BodyComponent, 450), ArcJumpEffects.Impact(Tag(GameNames.ArcJumpCues.Impact), messages[1].Place, 450)])
        {
            StableSubobjectContent content = StableSubobjectContent.Read(reader);
            Assert.Equal(arc.AbilitySystem, content.Guid);
            Assert.Equal((expected.ToBlock().PayloadBits, Convert.ToHexString(expected.ToBlock().Payload)), (content.Content.PayloadBits, Convert.ToHexString(content.Content.Payload)));
        }

        Assert.Equal(0, reader.Remaining);
        Assert.True(Names(arc));
        Assert.False(Names(arcs.Spawn(Arcs.Bastion, session.Member.Spawn.Location, default)!));
        return;

        NetGameplayTag Tag(string name) => Assert.IsType<NetGameplayTag>(tags.Find(name));

        static bool Names(WorldArc named)
        {
            ChannelBunch exports = WorldArcs.ComponentExportBunch(named);
            return ObjectExports.Read(new BitReader(exports.Payload, exports.PayloadBits)).Exports.Records.ContainsKey(named.BodyComponent);
        }
    }

    private static List<ArcPartStunMessage> Stuns(WorldArcs arcs, WorldArc arc) => [.. arcs.FireLog(arc).Since(0).OfType<ArcPartStunMessage>()];

    // What the client was sent reliably on a channel it has open.
    private static List<ChannelBunch> Told(ScriptedPlayer player, int channel) =>
        [.. player.Sent.Where(bunch => bunch.Channel == channel && bunch is { Opened: false, CloseReason: null, PackageExports: false, Sequence: not null })];

    private static bool Same(ChannelBunch bunch, ChannelBunch expected) =>
        bunch.PayloadBits == expected.PayloadBits && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload);

    // A Tick that jumped at a raider and has held on to them for half a second, with another raider behind them.
    private sealed class Hold
    {
        private readonly Vector3D _at = new ScriptedPlayer().Member.Spawn.Location;
        private uint _frame = 30;

        public Hold()
        {
            Raider = new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(), collision: ArcWreckLootTests.Floor(_at));
            Players = [Raider, new ScriptedPlayer(Raider, 43)];
            Array.ForEach(Players, static player => player.Possess());
            Until(static () => false, 16, required: false);

            // It faces the raider: it only jumps at one it sees.
            WorldArcs arcs = Raider.Raid.Arcs;
            Tick = arcs.Spawn(Arcs.Tick, _at with { X = _at.X + 600 }, new Rotator(0, 180, 0))!;
            Assert.Equal(AdminRefusal.None, Raider.Operator.ForceArcAlertness(Tick.Index, ArcAiState.Combat, Raider.Channels));
            Until(() => arcs.HeldBy(Tick) != 0, 20);
            Until(static () => false, 0.5, required: false);
        }

        public ScriptedPlayer Raider { get; }

        public ScriptedPlayer[] Players { get; }

        public WorldArc Tick { get; }

        public double Now { get; set; } = 100;

        public void Until(Func<bool> done, double seconds, bool required = true)
        {
            for (double end = Now + seconds; Now < end && !done(); Now += Step)
            {
                // The other one stands out of the jump's way.
                Array.ForEach(Players, player =>
                {
                    player.Input(_frame, _frame + 3, position: player == Raider ? _at : _at with { X = _at.X - 400 });
                    player.Service(Now);
                });
                _frame += 3;
            }

            Assert.True(!required || done(), $"not reached within {seconds} s");
        }

        // The channel a client got the Tick on.
        public int Channel(ScriptedPlayer player) =>
            Assert.Single(player.Sent, bunch => bunch is { Opened: true, MustBeMapped: true } && ArcDamageTests.Opens(bunch, Tick)).Channel;

        public ChannelBunch Begins(int channel, string status)
        {
            NetGameplayTag tag = Assert.IsType<NetGameplayTag>(Raider.Raid.GameData.Data.GameplayTags.Find(status));
            return Bunches.Actor(channel, new StableSubobjectContent(Tick.AbilitySystem, WorldArcs.TagChangeContent([], [tag])).Write);
        }

        // Whom a bunch attaches the Tick to, and at which place; null for a bunch that does something else.
        public (ulong Character, int Place)? AttachedTo(ChannelBunch bunch)
        {
            BitReader reader = new(bunch.Payload, bunch.PayloadBits);
            if (reader.ReadBit() || reader.ReadBit())
            {
                return null;
            }

            reader = new BitReader(bunch.Payload, bunch.PayloadBits);
            StableSubobjectContent place = StableSubobjectContent.Read(reader);
            if (place.Guid != Tick.GrabAttachment)
            {
                return null;
            }

            Dictionary<ulong, string> objects = new() { [Raider.Player.Pawn] = ClassPaths.PioneerPlayerCharacter };
            (string function, Dictionary<string, object?> told) = Raider.Raid.State.Replication.Calls(objects).ReadCall(ArcGrabAttachment.ComponentClass, place.Content, RpcDirection.Multicast);
            Assert.Equal(ArcGrabAttachment.Attached, function);

            // The attachment itself follows, to the same character.
            Dictionary<string, object?> attached = new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole], objects))
                .Decode(new PropertyLayout(GameReplication.Catalog, Arcs.ActorClass), ActorContentBlock.Read(reader));
            Assert.Equal(0, reader.Remaining);
            Assert.Equal(Vector3D.One, attached[$"{PropertyNames.AttachmentReplication}.{PropertyNames.RelativeScale3D}"]);
            ulong character = Assert.IsType<ulong>(told[PropertyNames.AttachedToCharacterIn]);
            Assert.Equal(character, attached[$"{PropertyNames.AttachmentReplication}.{PropertyNames.AttachParent}"]);
            return (character, Assert.IsType<int>(told[PropertyNames.AttachPointIndex]));
        }
    }
}
