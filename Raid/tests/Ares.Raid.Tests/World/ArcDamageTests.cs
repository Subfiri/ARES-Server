using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class ArcDamageTests
{
    private const double Step = 1.0 / 30;
    private const string FrontLeft = "Thruster_L_01";
    private const string FrontRight = "Thruster_R_01";
    private const string RearLeft = "Thruster_L_02";

    [Fact]
    public void A_mid_range_shot_through_the_raid_sink_breaks_a_thruster_credits_the_shooter_and_leaves_the_wasp_in_its_hit_flight()
    {
        ScriptedPlayer session = new(loadout: WeaponTests.WithWeapons());
        session.Possess();
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D feet = session.Member.Spawn.Location;
        Vector3D at = feet with { X = feet.X + 3000, Z = feet.Z + 300 };
        WorldArc arc = arcs.Spawn(Arcs.Wasp, at, default)!;
        arcs.Advance(1000);
        ArcHealth health = Assert.IsType<ArcHealth>(arcs.Health(arc));

        session.Raid.BulletHits.Sink!.Hit(Shot(session.Member.Id, arc, at, 3000, FrontLeft).FromHand(session.Raid));

        ArcHitFlight flight = Assert.IsType<ArcHitFlight>(arcs.HitFlight(arc));
        Assert.Equal((1, true), (flight.BrokenThrusters, flight.Powered));
        Assert.Equal(ArcLife.Broken, health.Life);
        uint pawn = checked((uint)session.Raid.State.FindPlayer(session.Member.Id)!.Pawn);
        ArcDamageModel model = health.Model;
        int thruster = ArcDamageCalculator.PartOfBone(model, FrontLeft)!.PartId;
        Assert.Equal([thruster, model.FramePartId], health.Table.Entries.Select(entry => (int)entry.AffectedPartId));
        Assert.All(health.Table.Entries, entry => Assert.Equal((pawn, health.Table.Entries[0].EventId), (entry.Instigator, entry.EventId)));
        Assert.Equal(ArcDamageReason.Destroyed, health.Table.Entries[0].Reason);
        // 40 x 1.001 (mid range) x 1.2 (fragile) on the frame.
        Assert.Equal(110 - 48.048, health.FrameHealth, 1e-3);
        Assert.Equal([WorldArcs.DamageEventName, WorldArcs.PartDestroyedEventName], arcs.DamageEvents.Select(entry => entry.Name));
        Assert.Contains("(thruster, stopped)", arcs.DamageEvents[1].Entry, StringComparison.Ordinal);
        Assert.Equal(new ArcDamageCounts(1, 0, 1, 0), arcs.DamageCounts);

        // Broken, it stays in its hit flight for good.
        for (double time = 1000 + Step; time < 1015; time += Step)
        {
            arcs.Advance(time);
        }

        Assert.Same(flight, arcs.HitFlight(arc));
    }

    [Fact]
    public void Two_close_thruster_shots_kill_it_and_its_wreck_is_knocked_but_takes_no_more_damage()
    {
        ScriptedPlayer session = new(loadout: WeaponTests.WithWeapons());
        session.Possess();
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D feet = session.Member.Spawn.Location;
        Vector3D at = feet with { Z = feet.Z + 300 };
        WorldArc arc = arcs.Spawn(Arcs.Wasp, at, default)!;
        arcs.Advance(1000);
        IBulletHitSink sink = session.Raid.BulletHits.Sink!;

        sink.Hit(Shot(session.Member.Id, arc, at, 300, FrontLeft).FromHand(session.Raid));
        sink.Hit(Shot(session.Member.Id, arc, at, 300, RearLeft).FromHand(session.Raid));

        ArcHealth health = arcs.Health(arc)!;
        Assert.Equal(ArcLife.Dead, health.Life);
        Assert.True(arcs.IsWreck(arc));
        Assert.False(arcs.HitFlight(arc)!.Powered);
        ArcDamageEntry kill = health.Table.Entries.Single(entry => entry.AffectedPartId == health.Model.FramePartId);
        Assert.Equal((ArcDamageReason.Destroyed, 0.0), (kill.Reason, kill.CurrentHealth));
        Assert.Equal(ArcDebrisEntry.OfPart(health.Model.FramePartId), health.Wreck!.Id);
        Assert.Equal(WorldArcs.DiedEventName, arcs.DamageEvents[^1].Name);
        Assert.Contains("cause Shot", arcs.DamageEvents[^1].Entry, StringComparison.Ordinal);
        Assert.Equal(1, arcs.DamageCounts.Deaths);

        int applied = Assert.IsType<ArcHitReactions>(sink).Applied;
        int events = arcs.DamageEvents.Count;
        sink.Hit(Shot(session.Member.Id, arc, at, 300, FrontRight).FromHand(session.Raid));
        Assert.Equal((applied + 1, events), (((ArcHitReactions)sink).Applied, arcs.DamageEvents.Count));
    }

    [Theory]
    [InlineData("pop")]
    [InlineData("fireball")]
    [InlineData("shredder")]
    public void An_arc_whose_frame_hangs_from_a_root_breaks_the_root_itself_when_its_frame_breaks(string name)
    {
        ScriptedPlayer session = new(loadout: WeaponTests.WithWeapons());
        session.Possess();
        WorldArcs arcs = session.Raid.Arcs;
        ArcClass type = Arcs.All.Single(candidate => candidate.Name == name);
        int root = type.WreckPartId!.Value;
        Vector3D feet = session.Member.Spawn.Location;
        WorldArc arc = arcs.Spawn(type, feet with { Z = feet.Z + 300 }, default)!;
        arcs.Advance(1000);
        ArcHealth health = arcs.Health(arc)!;

        Assert.True(arcs.Kill(arc));

        ArcDamageEntry frame = health.Table.Entries.Single(entry => entry.AffectedPartId == health.Model.FramePartId);
        ArcDamageEntry fallen = health.Table.Entries[^1];
        Assert.Equal(new ArcDamageEntry(frame.ImpactLocation, 0, 1, 0, frame.ServerEventTime, frame.EventId, true, (byte)root, ArcDamageSeverity.Normal,
            ArcDamageReason.ChainDestroyed, ArcDamageType.Blunt, 1, (uint)arc.Guid), fallen);
        Assert.True(health.IsBroken(root));
        Assert.Equal(ArcDebrisEntry.OfPart(root), health.Wreck!.Id);
        Assert.Empty(health.TableBeforeDeath.Entries);
    }

    [Fact]
    public void A_root_broken_before_the_frame_keeps_the_entry_of_its_own_break()
    {
        ScriptedPlayer session = new(loadout: WeaponTests.WithWeapons());
        session.Possess();
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D feet = session.Member.Spawn.Location;
        WorldArc arc = arcs.Spawn(Arcs.Shredder, feet with { Z = feet.Z + 300 }, default)!;
        arcs.Advance(1000);
        ArcHealth health = arcs.Health(arc)!;

        Assert.Equal(ShredderArc.RootPartId, arcs.Break(arc, "0"));
        Assert.False(arcs.IsWreck(arc));
        ArcDamageEntry broken = health.Table.Entries.Single(entry => entry.AffectedPartId == ShredderArc.RootPartId);
        Assert.True(arcs.Kill(arc));

        Assert.Equal(broken, health.Table.Entries.Single(entry => entry.AffectedPartId == ShredderArc.RootPartId));
    }

    /// <summary>The client sends a bone whose name ends in a number as a text and that number.</summary>
    [Fact]
    public void Every_armor_plate_of_a_rocketeers_thrusters_takes_the_hits_on_it()
    {
        ScriptedPlayer session = new(loadout: WeaponTests.WithWeapons());
        session.Possess();
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D feet = session.Member.Spawn.Location;
        Vector3D at = feet with { Z = feet.Z + 1500 };
        WorldArc arc = arcs.Spawn(Arcs.Rocketeer, at, default)!;
        arcs.Advance(1000);
        IBulletHitSink sink = session.Raid.BulletHits.Sink!;
        ArcHealth health = arcs.Health(arc)!;
        ArcDamagePart[] plates = [.. health.Model.Parts.Where(part => part.Bone.StartsWith("ThrusterArmor_", StringComparison.Ordinal))];
        Assert.Equal(16, plates.Length);
        foreach (ArcDamagePart plate in plates)
        {
            sink.Hit(Shot(session.Member.Id, arc, at, 300, plate.Bone).FromHand(session.Raid));
        }

        Assert.All(plates, plate => Assert.True(health.Health[plate.PartId] < plate.MaxHealth, plate.Bone));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stunned_wasp_lies_on_the_ground_and_climbs_again_afterwards_even_with_a_broken_thruster(bool broken)
    {
        WorldArcs arcs = OverFloor(new ScriptedPlayer());
        WorldArc arc = arcs.Spawn(Arcs.Wasp, new Vector3D(0, 0, 300), default)!;
        arcs.Advance(0);
        if (broken)
        {
            Assert.NotNull(arcs.Break(arc, FrontLeft));
        }

        // Longer than one that is stuck takes to destroy itself.
        double over = TestGameData.Arc(Arcs.Wasp).Profile.Damage.StuckSelfDestructSeconds + 5;
        Assert.True(arcs.Stun(arc, over, 0.3));
        Run(arcs, arc, 0, over - 0.5);
        double low = arcs.Pose(arc).Location.Z;
        Assert.InRange(low, 0, 100);
        Assert.Equal((true, 0.3), (arcs.IsStunned(arc), arcs.HitFlight(arc)!.Thrust));

        Run(arcs, arc, over - 0.5, over + 0.5);
        Assert.Equal((false, 1.0), (arcs.IsStunned(arc), arcs.HitFlight(arc)!.Thrust));
        Run(arcs, arc, over + 0.5, over + 6);
        Report($"{low:F0} cm, then {arcs.Pose(arc).Location.Z:F0} cm: {string.Join(" | ", arcs.DamageEvents.Select(entry => entry.Entry))}");
        Assert.False(arcs.IsWreck(arc));
        Assert.True(arcs.Pose(arc).Location.Z > low + 100);
    }

    [Fact]
    public void A_falling_broken_wasp_dies_of_its_impact_on_the_ground()
    {
        WorldArcs arcs = OverFloor(new ScriptedPlayer());
        WorldArc arc = arcs.Spawn(Arcs.Wasp, new Vector3D(0, 0, 3000), default)!;
        arcs.Advance(0);
        // Two close frame hits leave 110 - 2 x 48 = 14; a collision of the medium class or above (15 or more) kills it.
        arcs.Shoot(arc, "Frame_01", ArcDamageSamples.FerroI, 300, new Vector3D(0, 0, 3000), 7);
        arcs.Shoot(arc, "Frame_01", ArcDamageSamples.FerroI, 300, new Vector3D(0, 0, 3000), 7);
        Assert.Equal(14, arcs.Health(arc)!.FrameHealth, 1e-3);
        foreach (string bone in (string[])[FrontLeft, FrontRight, RearLeft])
        {
            Assert.NotNull(arcs.Break(arc, bone));
        }

        double time = Run(arcs, arc, 0, 15);
        Report($"died after {time:F2} s: {string.Join(" | ", arcs.DamageEvents.Select(entry => entry.Entry))}");
        Assert.True(arcs.IsWreck(arc));
        Assert.Contains("cause Collision by 0x7", arcs.DamageEvents[^1].Entry, StringComparison.Ordinal);
        Assert.True(arcs.DamageCounts.Collisions >= 1);

        // The wreck falls on, its piece following it, until it comes to rest.
        for (double end = time + 6; time < end && !arcs.WreckAtRest(arc); time += Step)
        {
            arcs.Advance(time);
        }

        Assert.True(arcs.WreckAtRest(arc));
        Assert.Equal(arcs.Pose(arc).Location.Z, arcs.WreckLocation(arc).Z, 1.0);
    }

    [Fact]
    public void A_broken_wasp_thrashing_on_the_ground_destroys_itself_after_the_stuck_time()
    {
        WorldArcs arcs = OverFloor(new ScriptedPlayer());
        WorldArc arc = arcs.Spawn(Arcs.Wasp, new Vector3D(0, 0, 120), default)!;
        arcs.Advance(0);
        foreach (string bone in (string[])[FrontLeft, FrontRight, RearLeft])
        {
            arcs.Break(arc, bone);
        }

        double time = Run(arcs, arc, 0, 15);
        Report($"died after {time:F2} s: {string.Join(" | ", arcs.DamageEvents.Select(entry => entry.Entry))}");
        Assert.Contains("cause Stuck", arcs.DamageEvents[^1].Entry, StringComparison.Ordinal);
        Assert.InRange(time, TestGameData.Arc(Arcs.Wasp).Profile.Damage.StuckSelfDestructSeconds, 12);
    }

    [Fact]
    public void A_broken_wasp_lying_upside_down_destroys_itself_after_the_upside_down_time()
    {
        WorldArcs arcs = OverFloor(new ScriptedPlayer(), shipped => shipped with
        {
            Profile = shipped.Profile with { Damage = shipped.Profile.Damage with { StuckSelfDestructSeconds = 1000, UpsideDownSelfDestructSeconds = 2 } },
        });
        WorldArc arc = arcs.Spawn(Arcs.Wasp, new Vector3D(0, 0, 150), new Rotator(180, 0, 0))!;
        arcs.Advance(0);
        // Without a working thruster nothing turns it back over.
        foreach (string bone in (string[])[FrontLeft, FrontRight, RearLeft, "Thruster_R_02"])
        {
            arcs.Break(arc, bone);
        }

        double time = Run(arcs, arc, 0, 10);
        Report($"died after {time:F2} s: {string.Join(" | ", arcs.DamageEvents.Select(entry => entry.Entry))}");
        Assert.Contains("cause UpsideDown", arcs.DamageEvents[^1].Entry, StringComparison.Ordinal);
        Assert.InRange(time, 2, 5);
    }

    [Fact]
    public void Damage_reaches_the_client_without_flight_and_a_death_goes_as_one_bunch_with_the_wreck_s_search_interaction()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        session.Possess();
        (uint frame, double time) = session.Settle(30, 100, at);
        (frame, time) = Stand(session, frame, time, at, 16);
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc arc = arcs.Spawn(Arcs.Wasp, at with { X = at.X + 500, Z = at.Z + 300 }, default)!;
        (frame, time) = Stand(session, frame, time, at, 3);
        Assert.True(session.Channels.HasArc(arc.Index));
        int channel = session.Sent.Single(bunch => bunch is { Opened: true, MustBeMapped: true } && bunch.Channel != 6 && Opens(bunch, arc)).Channel;

        // Standing there, unhurt, it sends nothing; a broken armor plate goes out as a frame although it does not fly.
        session.Sent.Clear();
        (frame, time) = Stand(session, frame, time, at, 1);
        Assert.DoesNotContain(session.Sent, bunch => bunch.Channel == channel);
        Assert.Equal(AdminRefusal.None, session.Operator.BreakArcPart(arc.Index, "Armor_Side_L_01", out int armor));
        Assert.Equal(AdminRefusal.ArcUndamaged, session.Operator.BreakArcPart(arc.Index, "Armor_Side_L_01", out _));
        Assert.Equal(AdminRefusal.NoSuchArc, session.Operator.BreakArcPart(99, "Armor_Side_L_01", out _));
        Assert.False(arcs.Pose(arc).Flying);
        (frame, time) = Stand(session, frame, time, at, 1);
        Assert.Contains(session.Sent, bunch => bunch.Channel == channel && bunch.Sequence is null);
        Assert.Equal(armor, arcs.Health(arc)!.Table.Entries[0].AffectedPartId);
        session.Sent.Clear();
        (frame, time) = Stand(session, frame, time, at, 1);
        Assert.DoesNotContain(session.Sent, bunch => bunch.Channel == channel);

        // The death: the wreck's search interaction is named, then one reliable bunch clears the owner and controller with
        // the frame and creates the interaction where the wreck is.
        Assert.Equal(AdminRefusal.None, session.Operator.KillArc(arc.Index));
        Assert.Equal(AdminRefusal.ArcUndamaged, session.Operator.KillArc(arc.Index));
        Stand(session, frame, time, at, 2);
        ChannelBunch naming = Assert.Single(session.Sent, bunch => bunch.PackageExports && Exports(bunch).Roots.Contains(arc.FrameInteraction));
        StableSubobjectExport component = Assert.IsType<StableSubobjectExport>(Exports(naming).Exports.Records[arc.FrameInteraction]);
        Assert.Equal((arc.Guid, "C_LightDrone_02_C_Part_Frame_0", 0xFFE674C7U), (component.OuterGuid, component.Path, component.Checksum));
        Assert.Equal((arc.AbilitySystem + 2, arc.AbilitySystem + 4), (arc.FrameInteraction, arc.PartInteraction(1)));
        // Its ids end where the next ARC's begin, the last ones its body's, its grab attachment's, its health service's, its dome's and its item container's.
        WorldArc next = session.Raid.Arcs.Spawn(Arcs.Wasp, at, default)!;
        int parts = (int)((next.Guid - 10 - arc.FrameInteraction) / 2);
        Assert.Equal((next.Guid - 12, next.Guid - 10, next.Guid - 8, next.Guid - 6, next.Guid - 4),
            (arc.PartInteraction(parts - 1), arc.BodyComponent, arc.GrabAttachment, arc.HealthService, arc.Dome));
        Assert.Equal((arc.Guid, "ItemContainerComponent"),
            Assert.IsType<StableSubobjectExport>(Exports(naming).Exports.Records[next.Guid - 2]) is { } container ? (container.OuterGuid, container.Path) : default);
        Assert.Throws<ArgumentOutOfRangeException>(() => arc.PartInteraction(parts));
        Assert.Throws<ArgumentOutOfRangeException>(() => arc.PartInteraction(-1));

        ChannelBunch death = session.Sent.First(bunch => bunch.Channel == channel && bunch.Sequence is not null);
        Assert.True(session.Sent.IndexOf(naming) < session.Sent.IndexOf(death));
        BitReader reader = new(death.Payload, death.PayloadBits);
        ActorContentBlock actor = ActorContentBlock.Read(reader);
        Dictionary<ulong, string> objects = new() { [arc.Guid] = Arcs.ActorClass };
        ActorContentBlock cleared = session.Raid.State.Replication.Encode(Arcs.ActorClass, new Dictionary<string, object?>
        {
            [PropertyNames.Owner] = 0UL,
            [PropertyNames.Controller] = 0UL,
        }, objects);
        Assert.True(actor.HasRepLayout);
        BitReader inside = new(actor.Payload, actor.PayloadBits);
        Assert.Equal(cleared.Payload, Bits(inside, cleared.PayloadBits));
        ArcBlackboard blackboard = Arcs.Wasp.Blackboard;
        Assert.Equal(blackboard.Field, ActorFieldPayload.Read(inside, blackboard.FieldCount).Index);
        StableSubobjectContent interaction = StableSubobjectContent.Read(reader);
        Assert.Equal(0, reader.Remaining);
        Assert.Equal(arc.FrameInteraction, interaction.Guid);
        Dictionary<string, object?> values = new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole, DoorClasses.InteractionState], objects))
            .Decode(new PropertyLayout(GameReplication.Catalog, ClassPaths.LootInteractionComponent), interaction.Content, swapActorRoles: false);
        Assert.Equal(ComponentOrStyle.Style(arc.Guid), values[PropertyNames.ProxyPromptComponentOrStyle]);
        Assert.Equal((ulong)CurrentInteractionState.Idle, Convert.ToUInt64(values[PropertyNames.CurrentInteractionState], System.Globalization.CultureInfo.InvariantCulture));
        Assert.IsType<Vector3D>(values[PropertyNames.RelativeLocation]);

        // Its kill entry and wreck piece are the ARC's state now.
        ArcHealth health = arcs.Health(arc)!;
        Assert.Equal(ArcLife.Dead, health.Life);
        Assert.NotNull(health.Wreck);
        Assert.True(session.Channels.HasArc(arc.Index), "the wreck's channel stays open");
    }

    [Fact]
    public void A_wreck_on_a_slope_comes_to_rest_where_its_piece_lies_and_its_frames_stop_once_the_client_has_them()
    {
        Vector3D at = new ScriptedPlayer().Member.Spawn.Location;
        Vector3D over = at with { X = at.X + 3000, Z = at.Z + 300 };
        ScriptedPlayer session = new(collision: Slope(over with { Z = over.Z - 300 }, at with { Z = at.Z - 95 }));
        session.Possess();
        (uint frame, double time) = Stand(session, 30, 100, at, 16);
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc arc = arcs.Spawn(Arcs.Wasp, over, default)!;
        (frame, time) = Stand(session, frame, time, at, 3);
        int channel = session.Sent.Single(bunch => bunch is { Opened: true, MustBeMapped: true } && bunch.Channel != 6 && Opens(bunch, arc)).Channel;

        Assert.True(arcs.Kill(arc));
        for (double end = time + 15; time < end && !arcs.WreckAtRest(arc);)
        {
            (frame, time) = Stand(session, frame, time, at, 0.3);
        }

        Report($"at rest by {time:F1} s at {arcs.Pose(arc).Location}, {at.Z - arcs.Pose(arc).Location.Z:F0} cm below the player");
        Assert.True(arcs.WreckAtRest(arc));
        Assert.True(arcs.Pose(arc).Location.Z < over.Z - 150, "it fell onto the slope");
        (frame, time) = Stand(session, frame, time, at, 2);
        Vector3D resting = arcs.Pose(arc).Location;
        session.Sent.Clear();
        Stand(session, frame, time, at, 5);
        Assert.DoesNotContain(session.Sent, bunch => bunch.Channel == channel);
        Assert.Equal(resting, arcs.Pose(arc).Location);
        Assert.Equal(resting, arcs.WreckLocation(arc));
    }

    [Fact]
    public void A_wreck_opens_as_it_was_before_its_death_so_that_its_death_carries_the_kill_entry_and_the_wreck_piece()
    {
        WorldArcs arcs = OverFloor(new ScriptedPlayer());
        WorldArc arc = arcs.Spawn(Arcs.Wasp, new Vector3D(0, 0, 300), default)!;
        arcs.Advance(0);
        arcs.Shoot(arc, "Frame_01", ArcDamageSamples.FerroI, 300, new Vector3D(0, 0, 300), 7);
        ArcBlackboard blackboard = Arcs.Wasp.Blackboard;
        IReadOnlyDictionary<int, PendulumSlot> alive = arcs.State(arc);
        Assert.Equal(alive[blackboard.DamageSlot].Value, arcs.OpenState(arc)[blackboard.DamageSlot].Value);

        Assert.True(arcs.Kill(arc));
        IReadOnlyDictionary<int, PendulumSlot> open = arcs.OpenState(arc);
        IReadOnlyDictionary<int, PendulumSlot> dead = arcs.State(arc);
        Assert.Equal(alive[blackboard.DamageSlot].Value, open[blackboard.DamageSlot].Value);
        Assert.Equal(alive[blackboard.DebrisSlot].Value, open[blackboard.DebrisSlot].Value);
        Assert.NotEqual(open[blackboard.DamageSlot].Value, dead[blackboard.DamageSlot].Value);
        Assert.NotEqual(open[blackboard.DebrisSlot].Value, dead[blackboard.DebrisSlot].Value);
    }

    [Fact]
    public void An_arc_that_lost_a_thruster_opens_as_it_was_before_the_loss()
    {
        WorldArcs arcs = OverFloor(new ScriptedPlayer());
        WorldArc arc = arcs.Spawn(Arcs.Wasp, new Vector3D(0, 0, 300), default)!;
        arcs.Advance(0);
        arcs.Shoot(arc, "Frame_01", ArcDamageSamples.FerroI, 300, new Vector3D(0, 0, 300), 7);
        ArcBlackboard blackboard = Arcs.Wasp.Blackboard;
        int frame = Assert.Single(Parts(arcs.State(arc)));
        for (int shot = 0; shot < 20 && arcs.Health(arc)!.Life == ArcLife.Alive; shot++)
        {
            arcs.Shoot(arc, "Thruster_L_01", ArcDamageSamples.FerroI, 300, new Vector3D(0, 0, 300), 7);
        }

        Assert.Equal(ArcLife.Broken, arcs.Health(arc)!.Life);
        Assert.Equal([frame], Parts(arcs.OpenState(arc)));
        Assert.Contains(Parts(arcs.State(arc)), part => arcs.Health(arc)!.Model.Parts[part].Thruster);
        return;

        // The parts in a state's damage table.
        IEnumerable<int> Parts(IReadOnlyDictionary<int, PendulumSlot> state) =>
            ArcDamageTable.FromValue(state[blackboard.DamageSlot].Value).Entries.Select(entry => (int)entry.AffectedPartId);
    }

    [Fact]
    public void An_immune_frame_still_dies_to_an_operator_kill_and_to_one_self_destruct()
    {
        WorldArcs arcs = OverFloor(new ScriptedPlayer(), shipped => shipped with
        {
            DamageModel = shipped.DamageModel with
            {
                Parts = [.. shipped.DamageModel.Parts.Select(part => part.PartId == shipped.DamageModel.FramePartId ? part with { Indestructible = true } : part)],
            },
        });
        WorldArc arc = arcs.Spawn(Arcs.Wasp, new Vector3D(0, 0, 120), default)!;
        arcs.Advance(0);
        foreach (string bone in (string[])[FrontLeft, FrontRight, RearLeft])
        {
            arcs.Break(arc, bone);
        }

        double time = Run(arcs, arc, 0, 15);
        Assert.True(arcs.IsWreck(arc));
        Assert.Contains("cause Stuck", arcs.DamageEvents[^1].Entry, StringComparison.Ordinal);
        Assert.Equal(0, arcs.Health(arc)!.FrameHealth);
        int events = arcs.DamageEvents.Count;
        for (double end = time + 5; time < end; time += Step)
        {
            arcs.Advance(time);
        }

        Assert.Equal((events, 1), (arcs.DamageEvents.Count, arcs.DamageCounts.Deaths));

        WorldArc other = arcs.Spawn(Arcs.Wasp, new Vector3D(1000, 0, 300), default)!;
        Assert.True(arcs.Kill(other));
        Assert.True(arcs.IsWreck(other));
        Assert.False(arcs.Kill(other));
        Assert.Equal(2, arcs.DamageCounts.Deaths);
    }

    private static WorldArcs OverFloor(ScriptedPlayer session, Func<ArcBuild, ArcBuild>? change = null) => new ArcYard { Collision = Floor(), Change = change }.Build(session);

    // Advances the ARCs until the ARC dies or the time runs out; returns the time reached.
    private static double Run(WorldArcs arcs, WorldArc arc, double from, double to)
    {
        double time = from;
        while (time < to && !arcs.IsWreck(arc))
        {
            time += Step;
            arcs.Advance(time);
        }

        return time;
    }

    internal static BulletHit Shot(long shooter, WorldArc arc, Vector3D at, double distance, string bone)
    {
        Vector3D start = at with { X = at.X - distance };
        Vector3D end = at with { X = at.X + 1000 };
        HitResult result = new() { BlockingHit = true, Location = at, ImpactPoint = at, TraceStart = start, TraceEnd = end, BoneName = NetworkName.Split(bone) };
        return new BulletHit(shooter, FunctionNames.ServerHandleClientHitOnPawn, 1, BulletHitTarget.Arc, arc.Guid, arc, result, 19000, at, 0);
    }

    // A flat floor whose top is at height 0.
    private static CollisionWorld Floor()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("floor", boxes: [SyntheticMaps.Box(new Vector3(100000, 100000, 10))])), cell,
            SyntheticMaps.At(0, 0, -10), CollisionChannelMask.Of(GameCollisionChannels.Minion));
        return new CollisionWorld(builder.Build());
    }

    // A wide floor tilted 20 degrees about the Y axis, its top through a point, and a flat floor under a player.
    private static MapCollision Slope(Vector3D top, Vector3D ground)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("slope", boxes: [SyntheticMaps.Box(new Vector3(1500, 1500, 10))])), cell,
            SyntheticMaps.At(top.X, top.Y, top.Z - 10, SyntheticMaps.Rotation(20, 0, 1, 0)), CollisionChannelMask.Of(GameCollisionChannels.Minion));
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("ground", boxes: [SyntheticMaps.Box(new Vector3(500, 500, 10))])), cell,
            SyntheticMaps.At(ground.X, ground.Y, ground.Z - 10), CollisionChannelMask.Of(GameCollisionChannels.PlayerPawn) | CollisionChannelMask.Of(CollisionChannel.Pawn));
        return builder.Build();
    }

    private static (ObjectExports Exports, IReadOnlyList<ulong> Roots) Exports(ChannelBunch bunch) => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits));

    internal static bool Opens(ChannelBunch bunch, WorldArc arc)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        MustMapGuids.Read(reader);
        return NetGuid.Read(reader) == arc.Guid;
    }

    // Standing inputs at a place, each followed by a service 0.3 s later, for some seconds.
    private static (uint Frame, double At) Stand(ScriptedPlayer session, uint frame, double at, Vector3D position, double seconds)
    {
        for (double end = at + seconds; at < end; at += 0.3)
        {
            session.Input(frame, frame + 3, position: position);
            session.Service(at);
            frame += 3;
        }

        return (frame, at);
    }

    private static byte[] Bits(BitReader reader, long bits)
    {
        BitWriter copy = new();
        copy.WriteBits(reader.ReadBitArray(bits), bits);
        return copy.ToArray();
    }

    private static void Report(FormattableString text) => TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant(text));
}
