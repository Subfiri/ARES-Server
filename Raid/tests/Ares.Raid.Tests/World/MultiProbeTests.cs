using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.Pings;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Players using the MultiProbe extraction points of a real map, over their connections.</summary>
public sealed class MultiProbeTests
{
    private const double Tick = 0.1;

    // What the raid takes to give a client a new capsule, tick by tick.
    private const double DeliverySeconds = 2;

    private static readonly Lazy<RaidGameData?> s_raid = new(() => RealGameData.Data.Maps.FirstOrDefault(candidate => !candidate.MultiProbes.IsEmpty) is { } map
        ? new RaidGameData(RealGameData.Data, map, ShippedContent.Value)
        : null, LazyThreadSafetyMode.ExecutionAndPublication);

    [Fact]
    public void A_caller_leaves_with_the_capsule_and_a_player_who_got_out_again_stays()
    {
        Raiders raid = new(players: 2);
        ScriptedPlayer caller = raid.Players[0];
        ScriptedPlayer other = raid.Players[1];
        MultiProbeModel model = Raiders.Model;
        MultiProbeCapsule capsule = raid.Call(caller, 0);

        raid.Press(caller, Interaction(capsule, MultiProbeRole.Enter, 0));
        raid.Press(other, Interaction(capsule, MultiProbeRole.Enter, 1));
        double pressed = raid.World;
        raid.RunTo(pressed + model.Enter.EndsAt(0) + 0.5);
        capsule = raid.Capsule(capsule.Number);
        Assert.Equal((2, 42, 43), (capsule.Engaged, capsule.Pods[0].Player, capsule.Pods[1].Player));
        Assert.True(caller.Member.Sheltered);
        Assert.True(Received(caller, ChannelLayout.Pawn, caller.Raid.State.InteractorCall(caller.Player, FunctionNames.ClientEndInteractionSuccessfullyImplementation,
            Interaction(capsule, MultiProbeRole.Enter, 0), MultiProbeClasses.InteractionClass)));

        // The client may use nothing but the way out once it is allowed, and its frames wait until it turns to it.
        double seated = pressed + model.Enter.EndsAt(0) + model.AbortDelaySeconds;
        int frames = other.Channels.BlackboardFrames;
        raid.RunTo(seated + 0.3);
        ulong abort = Interaction(capsule, MultiProbeRole.Abort, 1);
        Assert.True(Received(other, ChannelLayout.Pawn, other.Raid.State.InteractorAccess(other.Player, SpecialAccess.None with { WayOut = abort })));
        Assert.Equal(frames, other.Channels.BlackboardFrames);
        raid.Look(other, abort);
        raid.Run(0.3);
        Assert.Equal(frames + 1, other.Channels.BlackboardFrames);

        raid.Press(other, abort);
        raid.Run(model.Abort.EndsAt(0) + 0.3);
        capsule = raid.Capsule(capsule.Number);
        Assert.Equal((1, MultiProbeDoorAnimation.HoldOpen), (capsule.Engaged, capsule.Pods[1].Door));
        Assert.False(other.Member.Sheltered);
        Assert.True(Received(other, ChannelLayout.Pawn, other.Raid.State.InteractorAccess(other.Player, SpecialAccess.None)));

        double leaves = other.Raid.MultiProbeStates.Get(0).DepartsAt;
        Assert.Equal(pressed + model.Enter.EndsAt(0) + model.EarlyDepartureSeconds, leaves, 0.2);
        raid.RunTo(leaves + 0.2);
        Assert.Equal(MultiProbeCapsuleState.Departing, raid.Capsule(capsule.Number).State);
        Assert.False(caller.Member.Departed);
        caller.Sent.Clear();
        raid.RunTo(leaves + model.ExtractionDelaySeconds + 0.2);

        Assert.Equal((true, false), (caller.Member.Departed, other.Member.Departed));
        (string name, Dictionary<string, object?> parameters) = DepartureTests.Calls(caller)[0];
        Assert.Equal(FunctionNames.ClientNotifyExtracted, name);
        Assert.Equal(new GameplayTag(model.ExtractionType), parameters[PropertyNames.ExtractionType]);
        Assert.Matches(@"^probe0@\d+\.\d{3}", caller.Channels.Departure);
        Assert.Equal(string.Empty, other.Channels.Departure);
        Assert.Equal("calls=1 entries=1 cancelled=0 boardings=1 exits=0", caller.Channels.ProbeUse);
        Assert.Equal("calls=0 entries=1 cancelled=0 boardings=1 exits=1", other.Channels.ProbeUse);

        // The capsule's channel closes once it is gone, and the console is usable by then.
        Assert.Equal(ExtractionState.Closed, other.Raid.MultiProbeStates.Get(0).State);
        other.Sent.Clear();
        raid.RunTo(leaves + model.DepartureSeconds + 0.5);
        Assert.Null(other.Raid.MultiProbeStates.Find(capsule.Number));
        Assert.Contains(other.Sent, bunch => other.Raid.Channels.ProbeCapsules.Contains(bunch.Channel) && bunch.CloseReason == Bunches.Destroyed);
        Assert.StartsWith("0:Closed@", other.Channels.ProbeStates, StringComparison.Ordinal);
        Assert.DoesNotContain("#", other.Channels.ProbeStates, StringComparison.Ordinal);
    }

    [Fact]
    public void A_ping_on_any_part_of_a_console_sits_on_the_extraction_point()
    {
        Raiders raid = new(players: 1);
        ScriptedPlayer player = raid.Players[0];
        foreach (MultiProbeConsole console in player.Raid.MultiProbes.Consoles)
        {
            // A part without an id is named by path, with the console as the client knows it: by its id, or by its path too.
            NetObjectReference[] parts =
            [
                new(console.Summon),
                new(NetObjectReference.PathGuid, new NetObjectReference(console.Guid), "StaticMesh", 1),
                new(NetObjectReference.PathGuid, new NetObjectReference(NetObjectReference.PathGuid, NetObjectReference.None, console.Placement.Actor, 1), "StaticMesh", 1),
            ];
            foreach (NetObjectReference part in parts)
            {
                Ping(player, part);
                Assert.Equal(console.Placement.Location, Assert.Single(player.Raid.Pings.Active).Position);
                raid.Run(0.5);
            }
        }

        Assert.DoesNotContain(player.Channels.IgnoredCalls.Keys, name => name.StartsWith("ping:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_ping_on_a_capsule_sits_on_it_while_it_is_there()
    {
        Raiders raid = new(players: 1);
        ScriptedPlayer player = raid.Players[0];
        ulong next = MultiProbeCatalog.CapsuleGuid(0);
        Ping(player, new NetObjectReference(next));
        Assert.Empty(player.Raid.Pings.Active);

        MultiProbeCapsule capsule = raid.Call(player, 0);
        Ping(player, new NetObjectReference(NetObjectReference.PathGuid, new NetObjectReference(MultiProbeCatalog.CapsuleGuid(capsule.Number)), "SkeletalMesh", 1));
        Assert.Equal(capsule.Spot.Location, Assert.Single(player.Raid.Pings.Active).Position);
        raid.Run(0.5);
        Ping(player, new NetObjectReference(Interaction(capsule, MultiProbeRole.Enter, 1)));
        Assert.Equal(capsule.Spot.Location, Assert.Single(player.Raid.Pings.Active).Position);
    }

    [Fact]
    public void A_capsule_nobody_enters_leaves_at_its_time()
    {
        Raiders raid = new(players: 1);
        ScriptedPlayer caller = raid.Players[0];
        MultiProbeCapsule capsule = raid.Call(caller, 3);
        double leaves = capsule.Timestamp + Raiders.Model.OpenSeconds;
        raid.RunTo(leaves - Tick);
        Assert.Equal((ExtractionState.Ready, MultiProbeCapsuleState.Warning), (caller.Raid.MultiProbeStates.Get(3).State, raid.Capsule(capsule.Number).State));
        raid.RunTo(leaves + Tick);
        Assert.Equal((ExtractionState.Closing, leaves), (caller.Raid.MultiProbeStates.Get(3).State, caller.Raid.MultiProbeStates.Get(3).ChangedAt));
        raid.RunTo(leaves + Raiders.Model.DepartureSeconds + Tick);
        Assert.Null(caller.Raid.MultiProbeStates.Find(capsule.Number));
        Assert.False(caller.Member.Departed);
    }

    [Fact]
    public void A_capsule_takes_a_player_who_rides_on_its_outside()
    {
        Raiders raid = new(players: 2);
        MultiProbeModel model = Raiders.Model;
        MultiProbeCapsule capsule = raid.Call(raid.Players[0], 0);
        double leaves = capsule.Timestamp + model.OpenSeconds;
        raid.RunTo(leaves + model.ExtractionDelaySeconds - 1);

        // The feet are a metre under the middle of the sphere that has risen with the capsule.
        Vector3D offset = capsule.Spot.Rotation.Rotate(model.OutsideCenter);
        Vector3D spot = capsule.Spot.Location;
        raid.Place(raid.Players[1], new Vector3D(spot.X + offset.X, spot.Y + offset.Y, spot.Z + offset.Z - 100));
        raid.Run(1.5);
        Assert.Equal((false, true), (raid.Players[0].Member.Departed, raid.Players[1].Member.Departed));
        Assert.StartsWith("probe0@", raid.Players[1].Channels.Departure, StringComparison.Ordinal);
    }

    [Fact]
    public void A_player_outside_the_hull_sphere_is_not_extracted_by_a_leaving_capsule()
    {
        Raiders raid = new(players: 2);
        MultiProbeModel model = Raiders.Model;
        MultiProbeCapsule capsule = raid.Call(raid.Players[0], 0);
        double leaves = capsule.Timestamp + model.OpenSeconds;
        raid.RunTo(leaves + model.ExtractionDelaySeconds - 1);

        Vector3D offset = capsule.Spot.Rotation.Rotate(model.OutsideCenter);
        Vector3D spot = capsule.Spot.Location;
        double tooFar = model.OutsideRadius + PlayerStartCapsule.Group.Radius + 50;
        raid.Place(raid.Players[1], new Vector3D(spot.X + offset.X + tooFar, spot.Y + offset.Y, spot.Z + offset.Z));
        raid.Run(1.5);
        Assert.Equal((false, false), (raid.Players[0].Member.Departed, raid.Players[1].Member.Departed));
    }

    [Fact]
    public void A_capsule_that_touches_down_pushes_players_away_and_clears_what_raiders_put_up()
    {
        Assert.NotEmpty(TestGameData.Data.Movement.KnockbackLevels);
        Raiders raid = new(players: 2);
        ScriptedPlayer near = raid.Players[0];
        ScriptedPlayer far = raid.Players[1];
        RaidWorld world = near.Raid;
        MultiProbeModel model = Raiders.Model;

        raid.Press(near, world.MultiProbes.Consoles[0].Summon);
        raid.Run(model.Summon.EndsAt(0) + Tick);
        MultiProbeCapsule capsule = raid.Capsule(world.MultiProbeStates.Get(0).Capsule!.Value);
        Vector3D spot = capsule.Spot.Location;
        raid.Place(near, Away(50));
        raid.Place(far, Away(MultiProbeDefaults.LandingPushRadius + PlayerStartCapsule.Group.Radius + 50));

        const double Inside = MultiProbeDefaults.LandingClearRadius - 10;
        const double Outside = MultiProbeDefaults.LandingClearRadius + 10;
        RoundShooter owner = new(near.Member.Id, 0, 0, spot, false);
        JumpMineDefinition mine = TestGameData.Data.Items.JumpMines[0];
        BarricadeDefinition barricade = TestGameData.Data.Items.Barricades[0];
        RaidMine[] mines =
        [
            world.Mines.Place(owner, new PlacedMine(mine, new DeployPlacement(Away(Inside), default), 0), raid.World),
            world.Mines.Place(owner, new PlacedMine(mine, new DeployPlacement(Away(Outside), default), 0), raid.World),
        ];
        RaidBarricade[] barricades =
        [
            world.Barricades.Place(owner, barricade, new DeployPlacement(Away(Inside), default), raid.World),
            world.Barricades.Place(owner, barricade, new DeployPlacement(Away(Outside), default), raid.World),
        ];

        raid.RunTo(capsule.Timestamp - Math.Max(model.ArrivalSeconds - MultiProbeDefaults.TouchdownSeconds, 0) + (2 * Tick));
        Assert.True(near.Channels.SimulatedCharacter is { Knockback.Running: true });
        Assert.False(far.Channels.SimulatedCharacter is { Knockback.Running: true });
        Assert.Equal([MinePhase.Removed, MinePhase.Standing], mines.Select(placed => world.Mines.All[placed.Index].Phase));
        Assert.Equal([BarricadePhase.Removed, BarricadePhase.Standing], barricades.Select(placed => world.Barricades.All[placed.Index].Phase));
        return;

        Vector3D Away(double distance) => spot with { X = spot.X + distance };
    }

    [Fact]
    public void Nothing_hurts_a_player_in_a_pod()
    {
        Raiders raid = new(players: 1);
        ScriptedPlayer session = raid.Players[0];
        MultiProbeCapsule capsule = raid.Call(session, 0);
        raid.Press(session, Interaction(capsule, MultiProbeRole.Enter, 0));
        Assert.Equal(10, Hit().HealthDealt);
        raid.Run(Raiders.Model.Enter.EndsAt(0) + 0.5);
        double health = session.Member.Vitals.Health;
        Assert.Equal((0, 0), (Hit().RawDamage, Hit().HealthDealt));
        Assert.Equal(health, session.Member.Vitals.Health);
        return;

        PlayerDamageOutcome Hit() => session.Raid.PlayerDamage.Apply(session.Member, new PlayerHit(ArcDamageType.ArmorBypass, 10, null), "test",
            new PlayerHitSource(0, null, null, default, default, default, TestGameData.Data.Names.BulletDamageTag));
    }

    [Fact]
    public void A_push_stops_getting_into_a_pod_and_does_not_reach_a_player_in_one()
    {
        Assert.NotEmpty(TestGameData.Data.Movement.KnockbackLevels);
        Raiders raid = new(players: 1);
        ScriptedPlayer player = raid.Players[0];
        MultiProbeCapsule capsule = raid.Call(player, 0);
        ulong enter = Interaction(capsule, MultiProbeRole.Enter, 0);
        raid.Press(player, enter);
        raid.Run(1);
        Assert.Equal(MultiProbePodPhase.Holding, raid.Capsule(capsule.Number).Pods[0].Phase);
        player.Member.Shove(new Push(ForceMagnitude.Medium, new Vector3D(0, 1, 0)));
        raid.Run(0.5);
        Assert.True(player.Channels.SimulatedCharacter is { Knockback.Running: true });
        Assert.Equal("calls=1 entries=1 cancelled=0 boardings=0 exits=0", player.Channels.ProbeUse);
        Assert.Equal(CurrentInteractionState.Idle, raid.Capsule(capsule.Number).Enter(0));

        raid.Run(3);
        raid.Press(player, enter);
        raid.Run(Raiders.Model.Enter.EndsAt(0) + 0.5);
        player.Member.Shove(new Push(ForceMagnitude.Medium, new Vector3D(0, 1, 0)));
        raid.Run(0.5);
        Assert.Equal("calls=1 entries=2 cancelled=0 boardings=1 exits=0", player.Channels.ProbeUse);
        Assert.False(player.Channels.SimulatedCharacter is { Knockback.Running: true });
    }

    [Fact]
    public void Moving_stops_getting_into_a_pod_and_a_closed_connection_frees_it()
    {
        Raiders raid = new(players: 1);
        ScriptedPlayer player = raid.Players[0];
        MultiProbeCapsule capsule = raid.Call(player, 0);
        ulong enter = Interaction(capsule, MultiProbeRole.Enter, 2);
        raid.Press(player, enter);
        raid.Run(1);
        Assert.Equal(MultiProbePodPhase.Holding, raid.Capsule(capsule.Number).Pods[2].Phase);
        raid.Move(player);
        Assert.Equal("calls=1 entries=1 cancelled=1 boardings=0 exits=0", player.Channels.ProbeUse);
        Assert.Equal(CurrentInteractionState.Idle, raid.Capsule(capsule.Number).Enter(2));

        raid.Press(player, enter);
        raid.Run(Raiders.Model.Enter.EndsAt(0) + 0.5);
        Assert.Equal("calls=1 entries=2 cancelled=1 boardings=1 exits=0", player.Channels.ProbeUse);
        Assert.Equal(1, raid.Capsule(capsule.Number).Engaged);
        player.Channels.Closed();
        Assert.Equal((0, false), (raid.Capsule(capsule.Number).Engaged, player.Member.Sheltered));
    }

    [Theory]
    [InlineData("stunned", false, 0)]
    [InlineData("pushed", false, 0)]
    [InlineData("downed", true, 0)]
    [InlineData("dead", false, 1)]
    public void A_raider_who_goes_down_still_gets_into_the_pod_but_not_one_who_is_stunned_pushed_or_dies(string what, bool goesOn, int clientTold)
    {
        Raiders raid = new(players: 1);
        ScriptedPlayer player = raid.Players[0];
        MultiProbeCapsule capsule = raid.Call(player, 0);
        raid.Press(player, Interaction(capsule, MultiProbeRole.Enter, 2));
        raid.Run(1);
        Assert.Equal(MultiProbePodPhase.Holding, raid.Capsule(capsule.Number).Pods[2].Phase);

        player.Sent.Clear();
        player.Suffer(what);
        raid.Run(Tick);

        Assert.Equal(goesOn ? player.Principal.UserId : null, raid.Capsule(capsule.Number).Pods[2].Player);
        Assert.Equal(clientTold, player.InteractionsEnded);
    }

    [Fact]
    public void A_stunned_raider_stays_in_the_pod_they_are_in()
    {
        Raiders raid = new(players: 1);
        ScriptedPlayer player = raid.Players[0];
        MultiProbeCapsule capsule = raid.Call(player, 0);
        raid.Press(player, Interaction(capsule, MultiProbeRole.Enter, 2));
        raid.Run(Raiders.Model.Enter.EndsAt(0) + 0.5);
        Assert.Equal("calls=1 entries=1 cancelled=0 boardings=1 exits=0", player.Channels.ProbeUse);

        player.Suffer("stunned");
        raid.Run(Tick);

        Assert.Equal((1, true), (raid.Capsule(capsule.Number).Engaged, player.Member.Sheltered));
    }

    [Fact]
    public void The_seat_holds_the_raider_in_it_until_they_got_out()
    {
        Raiders raid = new(players: 2);
        ScriptedPlayer rider = raid.Players[0];
        ScriptedPlayer other = raid.Players[1];
        MultiProbeModel model = Raiders.Model;
        MultiProbeCapsule capsule = raid.Call(rider, 0);
        ulong effect = PlayerBurningTests.EffectDefault(rider, ExtractingEffects.Immobilized);
        NetGameplayTag[] tags = [.. ExtractingEffects.Immobilized.GrantedTags.Select(RealGameData.Data.GameplayTags.Find).OfType<NetGameplayTag>()];
        Assert.Equal(ExtractingEffects.Immobilized.GrantedTags.Count, tags.Length);
        ulong target = rider.Player.AiTarget;
        Assert.True(Sensed().Perceivable);

        raid.Press(rider, Interaction(capsule, MultiProbeRole.Enter, 0));
        double latest = raid.World + model.Enter.EndsAt(0) + 0.5;
        while (!rider.Member.Seated && raid.World < latest)
        {
            raid.Run(Tick);
        }

        Assert.True(rider.Member.Seated);
        Assert.False(Sensed().Perceivable);

        // The client gets the game's effect at once, and the others the tags it grants. The spawn-in effect was added and removed before.
        ActiveEffectKeys keys = (ActiveEffectKeys.Initial.Next with { LastId = 1 }).Next;
        (StableSubobjectContent added, keys, int[] ids) = rider.Raid.State.SelfEffectsAdded(rider.Player,
            [new SelfEffect(effect, ActiveGameplayEffects.InfiniteDuration, 0)], raid.World, keys);
        Assert.Equal(1, PlayerBurningTests.Count(rider, added));
        raid.Run(1);
        Assert.Equal(1, PlayerBurningTests.Count(other, rider.Raid.State.TagCountChange(rider.Player, [], tags)));

        // The frame that lets the client use the way out keeps the character in the seat.
        raid.Run(model.AbortDelaySeconds);
        ulong abort = Interaction(capsule, MultiProbeRole.Abort, 0);
        int before = LootRevealTests.OwnFrames(rider).Count;
        raid.Look(rider, abort);
        raid.Run(0.5);
        Dictionary<int, PendulumSlot> frame = LootRevealTests.OwnFrames(rider)[before].After;
        PendulumSlot node = Assert.Single(frame.Values, slot => slot.DescriptorId == PawnInteractNodeState.DescriptorId);
        int seat = RealGameData.Data.Movement.InteractNodeIndex(model.Enter.AnimationContainer!);
        Assert.Equal(((ulong)seat, PawnInteractNodeState.PlayingExitFlag | PawnInteractNodeState.FloatingAlignmentFlag),
            (Field(node, PawnInteractNodeState.ContainerField), Field(node, PawnInteractNodeState.FlagsField)));

        // It faces the capsule in its own client and in the others', whatever its player looks at.
        PendulumQuaternionField facing = (PendulumQuaternionField)PendulumRegistry.Descriptors[frame[PawnBlackboard.MovementStateSlot].DescriptorId!.Value].Fields[PawnBlackboard.FacingField];
        double faces = double.DegreesToRadians(capsule.Spot.Rotation.Yaw + model.SeatYaws[0]);
        Quaternion shown = Assert.NotNull(rider.Member.Motion!.Motion.Held);
        Assert.Equal(shown, Assert.NotNull(rider.Raid.MultiProbeStates.Seat(rider.Member.Id, raid.World)));
        PendulumQuaternion sent = PendulumRotations.FromComponents(shown.X, shown.Y, shown.Z, shown.W, facing);
        Assert.Equal(sent, PendulumCodec.Quaternion(facing, frame[PawnBlackboard.MovementStateSlot].Value));
        Assert.Equal(0, Math.IEEERemainder(faces - PendulumRotations.Yaw(sent, facing), 2 * Math.PI), 0.1);

        raid.Press(rider, abort);
        raid.Run(model.Abort.EndsAt(0) + 3);
        Assert.False(rider.Member.Seated);
        Assert.True(Sensed().Perceivable);
        Assert.Equal(1, PlayerBurningTests.Count(rider, rider.Raid.State.EffectsRemoved(rider.Player, ids, keys).Content));
        Assert.Equal(1, PlayerBurningTests.Count(other, rider.Raid.State.TagCountChange(rider.Player, tags, [])));
        Assert.DoesNotContain(LootRevealTests.OwnFrames(rider)[^1].After.Values, slot => slot.DescriptorId == PawnInteractNodeState.DescriptorId);
        return;

        ArcSensedPlayer Sensed() => rider.Raid.SensedPlayers().Single(player => player.Target == target);
    }

    [Fact]
    public void A_downed_raider_in_the_seat_does_not_bleed()
    {
        Raiders raid = new(players: 1);
        ScriptedPlayer player = raid.Players[0];
        MultiProbeCapsule capsule = raid.Call(player, 0);
        player.Suffer("downed");
        raid.Press(player, Interaction(capsule, MultiProbeRole.Enter, 0));
        raid.Run(Raiders.Model.Enter.EndsAt(0) + 0.5);
        Assert.True(player.Member.Seated);

        double left = player.Member.Vitals.DbnoHealth;
        Assert.InRange(left, 1, player.Member.Vitals.DbnoMaxHealth - 1);
        raid.Run(5);
        Assert.Equal(left, player.Member.Vitals.DbnoHealth);

        // The others see the raider sit, not lie there. The game has no way out for a downed one.
        NodeLayout seen = player.Member.Motion!.Motion.Character!.Value.Nodes;
        InteractSlots seat = seen.Interact!.Value;
        Assert.Equal((true, true, null, seat.NodeSlot), (seat.EnteredDowned, seat.Exiting, seen.Death, seen.ActiveSlot));
        raid.Press(player, Interaction(capsule, MultiProbeRole.Abort, 0));
        raid.Run(Raiders.Model.Abort.EndsAt(0) + 1);
        Assert.True(player.Member.Seated);

        player.Member.Vitals.HoldBleed(BleedHolds.Seat, false);
        raid.Run(5);
        Assert.True(player.Member.Vitals.DbnoHealth < left);
    }

    [Fact]
    public void A_pod_the_player_no_longer_knows_of_is_free_again_once_they_are_dropped()
    {
        Raiders raid = new(players: 1);
        ScriptedPlayer player = raid.Players[0];
        MultiProbeCapsule capsule = raid.Call(player, 0);

        // A failure may leave the pod taken in the raid without the player's own ride.
        Assert.True(player.Raid.MultiProbeStates.Enter(capsule.Number, 1, player.Member.Id, raid.World));
        raid.Run(Raiders.Model.Enter.EndsAt(0) + 0.5);
        Assert.Equal(1, raid.Capsule(capsule.Number).Engaged);

        player.Channels.Closed();
        Assert.Equal(0, raid.Capsule(capsule.Number).Engaged);
    }

    [Fact]
    public void A_player_who_quits_once_the_capsule_has_lifted_off_is_out_with_it()
    {
        Raiders raid = new(players: 2);
        ScriptedPlayer player = raid.Players[0];
        RaidWorld world = player.Raid;
        MultiProbeCapsule capsule = raid.Call(player, 0);
        raid.Press(player, Interaction(capsule, MultiProbeRole.Enter, 0));
        raid.Run(Raiders.Model.Enter.EndsAt(0) + 0.5);
        raid.RunTo(world.MultiProbeStates.Get(0).DepartsAt + 1);
        Assert.Equal((MultiProbeCapsuleState.Departing, false), (raid.Capsule(capsule.Number).State, player.Member.Departed));

        raid.Quit(player);
        Assert.Equal((true, true), (player.Member.Departed, player.Member.Left));
        player.Worlds.Leave(world.MatchId, [player.Member.Id]);
        raid.Run(Raiders.Model.ExtractionDelaySeconds);
        Assert.False(player.Member.Vitals.IsDead);
        Assert.Equal(RaidOutcomes.Extracted, player.Member.End?.Outcome);
    }

    [Fact]
    public void A_player_in_a_capsule_called_at_the_last_moment_is_out_before_the_raid_ends()
    {
        Raiders raid = new(players: 1);
        ScriptedPlayer player = raid.Players[0];
        MultiProbeModel model = Raiders.Model;

        // The capsule is called a second before the time players see is over, and entered so late that it would wait for
        // the player until after the end of the raid.
        double ends = raid.SetTimeLeft(1 + Tick);
        MultiProbeCapsule capsule = raid.Call(player, 0);
        raid.RunTo(ends - model.ExtractionDelaySeconds - model.Enter.EndsAt(0) - 1);
        raid.Press(player, Interaction(capsule, MultiProbeRole.Enter, 0));
        raid.RunTo(ends - Tick);
        Assert.Equal((false, MultiProbeCapsuleState.Departing), (raid.Over, raid.Capsule(capsule.Number).State));
        raid.Run(3 * Tick);
        Assert.Equal((true, true, false), (raid.Over, player.Member.Departed, player.Member.Vitals.IsDead));
        Assert.Equal(RaidOutcomes.Extracted, player.Member.End?.Outcome);
    }

    [Fact]
    public void A_capsule_is_in_the_way_while_it_stands_there()
    {
        Raiders raid = new(players: 1, solid: true);
        CollisionWorld collision = raid.Players[0].Raid.Collision!;
        Assert.All(raid.Players[0].Raid.MultiProbes.Consoles.SelectMany(console => console.Placement.LandingSpots), spot => Assert.False(Blocked(spot)));
        MultiProbeCapsule capsule = raid.Call(raid.Players[0], 0);
        Assert.True(Blocked(capsule.Spot));

        raid.RunTo(raid.Players[0].Raid.MultiProbeStates.Get(0).DepartsAt + 1);
        Assert.Equal(MultiProbeCapsuleState.Departing, raid.Capsule(capsule.Number).State);
        Assert.False(Blocked(capsule.Spot));
        return;

        bool Blocked(MultiProbeLandingSpot spot) => ArrivalCollisionTests.Blocked(collision, spot.Location with { Z = spot.Location.Z + 20 });
    }

    [Fact]
    public void A_late_client_gets_the_console_then_the_capsule_it_owns_as_they_are()
    {
        Raiders raid = new(players: 1);
        MultiProbeCapsule capsule = raid.Call(raid.Players[0], 0);
        ScriptedPlayer late = raid.Join(44);
        raid.Run(DeliverySeconds);

        RaidWorld world = late.Raid;
        MultiProbeConsole console = world.MultiProbes.Consoles[0];
        ChannelBunch opened = Assert.Single(late.Sent, bunch => bunch.Opened && bunch.Channel == world.Channels.ProbeConsoles.Channel(0));
        ChannelBunch spawned = Assert.Single(late.Sent, bunch => bunch.Opened && world.Channels.ProbeCapsules.Contains(bunch.Channel));
        Assert.True(late.Sent.IndexOf(opened) < late.Sent.IndexOf(spawned));

        // The capsule spawns at its landing spot, down since its timestamp, and belongs to the console.
        BitReader reader = new(spawned.Payload, spawned.PayloadBits);
        ulong archetype = Assert.Single(MustMapGuids.Read(reader).Guids);
        BitWriter spawn = new();
        new ActorSpawn(MultiProbeCatalog.CapsuleGuid(capsule.Number), archetype, 0, capsule.Spot.Location, capsule.Spot.Rotation).Write(spawn);
        Assert.Equal(spawn.ToArray(), reader.ReadBitArray(spawn.Length));
        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole, MultiProbeClasses.CapsuleStateEnum, MultiProbeClasses.DoorAnimationEnum],
            new Dictionary<ulong, string> { [console.Guid] = MultiProbeClasses.PointClass }));
        Dictionary<string, object?> values = codec.Decode(new PropertyLayout(GameReplication.Catalog, MultiProbeClasses.CapsuleClass), ActorContentBlock.Read(reader), swapActorRoles: false);
        Assert.Equal(0, reader.Remaining);
        Assert.Equal(console.Guid, values[PropertyNames.Owner]);
        Assert.Equal(((ulong)MultiProbeCapsuleState.Arriving, capsule.Timestamp),
            (values[$"{PropertyNames.StateData}.{PropertyNames.State}"], values[$"{PropertyNames.StateData}.{PropertyNames.Timestamp}"]));
        Assert.Contains($"#{capsule.Number}:Arriving@", late.Channels.ProbeStates, StringComparison.Ordinal);
    }

    private static ulong Interaction(MultiProbeCapsule capsule, MultiProbeRole role, int pod) => MultiProbeCatalog.Interaction(capsule.Number, role, pod);

    private static ulong Field(PendulumSlot slot, int field) => PendulumCodec.Integer(PendulumRegistry.Descriptors[slot.DescriptorId!.Value].Fields[field], slot.Value);

    // The client pings an object.
    private static void Ping(ScriptedPlayer player, NetObjectReference target) =>
        player.ComponentCall(ChannelLayout.Controller, player.Player.Controller, PingRequest.ComponentName, PingCalls.Request(
            new NewPingRequest(default, new Vector3D(0, 0, 1), PingSpace.Component, new PingAnchor(target), PingBroadcast.Squad, null, "", null, PingIntent.Default),
            RealGameData.Data.GameplayTags.Tags.Length));

    private static bool Received(ScriptedPlayer player, int channel, StableSubobjectContent content)
    {
        ChannelBunch expected = Bunches.Actor(channel, content.Write);
        return player.Sent.Exists(bunch => bunch.Channel == channel && bunch.PayloadBits == expected.PayloadBits && bunch.Payload.AsSpan().SequenceEqual(expected.Payload));
    }

    // Players of one raid on the map with the points, whose inputs and services go on together.
    private sealed class Raiders
    {
        private readonly Dictionary<ScriptedPlayer, (uint Frame, ulong Focus)> _inputs = [];
        private readonly Dictionary<ScriptedPlayer, Vector3D> _places = [];
        private readonly bool _solid;
        private double _now = 100;

        public List<ScriptedPlayer> Players { get; } = [];

        // Solid capsules are on a map without anything else to collide with.
        public Raiders(int players, bool solid = false)
        {
            _solid = solid;
            RealGameData.Require();
            Assert.SkipWhen(s_raid.Value is null, "the game data has no map with MultiProbe points");
            for (int player = 0; player < players; player++)
            {
                Join(42 + player);
            }

            for (int step = 0; step < 50 && Players.Exists(player => player.Channels.ProbesReady < s_raid.Value.Map.MultiProbes.Length); step++)
            {
                Run(Tick);
            }

            Assert.All(Players, player => Assert.Equal(player.Raid.GameData.Map.MultiProbes.Length, player.Channels.ProbesReady));
        }

        public static MultiProbeModel Model => s_raid.Value!.Map.MultiProbeModel!;

        public double World => Players[0].Raid.WorldSeconds(_now);

        public bool Over => Players[0].Raid.Timer.Expired(_now);

        // Sets the time players see left, and says at which world time the raid then ends.
        public double SetTimeLeft(double seconds)
        {
            RaidTimer timer = Players[0].Raid.Timer;
            Assert.True(timer.SetDisplayedTimeLeft(_now, seconds));
            return World + timer.TimeLeft(_now);
        }

        // The player's connection closes, and nothing of theirs is served any more.
        public void Quit(ScriptedPlayer player)
        {
            player.Channels.Closed();
            Players.Remove(player);
        }

        public ScriptedPlayer Join(long id)
        {
            ScriptedPlayer player = Players.Count == 0
                ? new ScriptedPlayer(gameData: s_raid.Value, collision: _solid ? ArrivalCollisionTests.Ground() : null,
                    arrivals: _solid ? ArrivalCollisionTests.Shapes(MultiProbeClasses.CapsulePackage) : null)
                : new ScriptedPlayer(Players[0], id);
            player.Possess();
            (uint frame, _now) = player.Settle(30, _now);
            Players.Add(player);
            _inputs[player] = (frame, 0);
            return player;
        }

        // Calls a console's capsule and waits until it is down.
        public MultiProbeCapsule Call(ScriptedPlayer player, int console)
        {
            Press(player, player.Raid.MultiProbes.Consoles[console].Summon);
            Run(Model.Summon.EndsAt(0) + Tick);
            MultiProbeCapsule capsule = Capsule(player.Raid.MultiProbeStates.Get(console).Capsule!.Value);
            RunTo(capsule.Timestamp + DeliverySeconds);
            capsule = Capsule(capsule.Number);
            Assert.True(capsule.Usable);
            return capsule;
        }

        public MultiProbeCapsule Capsule(int number) => Players[0].Raid.MultiProbeStates.Find(number)!;

        public void Press(ScriptedPlayer player, ulong target)
        {
            // The key is let go in the next frames, coded against the frame before the press, and the focus is off the interaction.
            (uint frame, _) = _inputs[player];
            player.Input(frame, frame + 3, target, focus: target, position: player.Member.Spawn.Location);
            player.Input(frame, frame + 6, position: player.Member.Spawn.Location);
            _inputs[player] = (frame + 6, 0);
        }

        public void Look(ScriptedPlayer player, ulong target) => _inputs[player] = (_inputs[player].Frame, target);

        // The client reports its character at another place from now on.
        public void Place(ScriptedPlayer player, Vector3D position) => _places[player] = position;

        public void Move(ScriptedPlayer player)
        {
            (uint frame, ulong focus) = _inputs[player];
            player.Input(frame, frame + 3, focus: focus, position: player.Member.Spawn.Location, forward: 127);
            _inputs[player] = (frame + 3, focus);
        }

        public void Run(double seconds) => RunTo(World + seconds);

        public void RunTo(double world)
        {
            while (World < world)
            {
                _now += Tick;
                foreach (ScriptedPlayer player in Players)
                {
                    if (!player.Member.Departed)
                    {
                        (uint frame, ulong focus) = _inputs[player];
                        player.Input(frame, frame + 3, focus: focus, position: _places.GetValueOrDefault(player, player.Member.Spawn.Location));
                        _inputs[player] = (frame + 3, focus);
                    }

                    player.Service(_now);
                }
            }
        }
    }
}
