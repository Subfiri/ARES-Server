using Ares.Common.Game.Enemies;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class ArcAlertTests
{
    [Fact]
    public void A_wasp_held_in_combat_targets_the_player_names_its_target_first_and_records_its_fight()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        session.Possess();
        (uint frame, double time) = session.Settle(30, 100, at);
        (frame, time) = Stand(session, frame, time, at, 16);
        Assert.Equal(AdminRefusal.None, session.Channels.SpawnArc(Arcs.Wasp, out WorldArc? spawned));
        WorldArc arc = Assert.IsType<WorldArc>(spawned);

        // It spawns idle with the shipped sight cone, never having fought; held idle, it stays so.
        WorldArcs arcs = session.Raid.Arcs;
        ArcBlackboard blackboard = Arcs.Wasp.Blackboard;
        Assert.Equal(ArcAiStates.Idle, ArcAiState.Read(arcs.State(arc)[blackboard.AiStateSlot].Value));
        Assert.Equal(ArcCombatRecord.NeverFought, ArcCombatRecord.Read(arcs.State(arc)[blackboard.CombatRecordSlot].Value));
        Assert.Equal(AdminRefusal.None, session.Operator.ForceArcAlertness(arc.Index, ArcAiState.Idle, null));
        (frame, time) = Stand(session, frame, time, at, 3);
        Assert.True(session.Channels.HasArc(arc.Index));
        Assert.Equal(ArcAiStates.Idle, ArcAiState.Read(arcs.State(arc)[blackboard.AiStateSlot].Value));
        int channel = session.Sent.Single(bunch => Spawns(bunch, arc)).Channel;
        session.Sent.Clear();

        // Held in combat toward the player: full awareness, the combat cone, the character's target component.
        ulong target = session.Player.AiTarget;
        Assert.NotEqual(0UL, target);
        Assert.Equal(AdminRefusal.None, session.Operator.ForceArcAlertness(arc.Index, ArcAiState.Combat, session.Channels));
        ArcAiState combat = ArcAiState.Read(arcs.State(arc)[blackboard.AiStateSlot].Value);
        Assert.Equal(new ArcAiState(ArcAiState.Combat, ArcAiStates.Wasp.SightRange, 96, ArcAiState.FullAwareness, target), combat);
        Assert.Equal(ArcCombatRecord.Fighting, arcs.CombatRecord(arc));
        Assert.Equal((ArcAiState.Combat, target, "forced"), (arcs.AlertnessEvents[^1].Change.To, arcs.AlertnessEvents[^1].Change.ToTarget, arcs.AlertnessEvents[^1].Change.Cause.Name));
        (frame, time) = Stand(session, frame, time, at, 2);

        // The target component is named (a stable subobject of the character) before the frame that names it.
        int naming = session.Sent.FindIndex(bunch => bunch.PackageExports && Exports(bunch).Roots.Contains(target));
        Assert.True(naming >= 0, "the target is named to the client");
        StableSubobjectExport component = Assert.IsType<StableSubobjectExport>(Exports(session.Sent[naming]).Exports.Records[target]);
        Assert.Equal((session.Player.Pawn, ArcAiState.TargetComponentName), (component.OuterGuid, component.Path));
        int firstFrame = session.Sent.FindIndex(bunch => bunch.Channel == channel && bunch is { Opened: false, CloseReason: null, PackageExports: false });
        Assert.True(firstFrame > naming, "the frame waits for the name");

        // Held idle, it has left combat; released, it shows what it perceived meanwhile: the player standing within its
        // instant radius in front of it, identified.
        Assert.Equal(AdminRefusal.None, session.Operator.ForceArcAlertness(arc.Index, ArcAiState.Idle, null));
        Assert.Equal((ArcAiStates.Idle, ArcCombatRecord.LeftCombat), (arcs.AiState(arc), arcs.CombatRecord(arc)));
        Assert.Equal(AdminRefusal.None, session.Operator.ForceArcAlertness(arc.Index, null, null));
        Assert.Equal(combat, arcs.AiState(arc));
        Assert.Equal(ArcCombatRecord.Fighting, arcs.CombatRecord(arc));
        Stand(session, frame, time, at, 1);
        Assert.Equal(AdminRefusal.None, session.Operator.KillArc(arc.Index));
        Assert.Equal(AdminRefusal.ArcWrecked, session.Operator.ForceArcAlertness(arc.Index, ArcAiState.Alert, null));
        Assert.Equal(AdminRefusal.NoSuchArc, session.Operator.ForceArcAlertness(99, ArcAiState.Alert, null));
    }

    [Fact]
    public void A_hit_identifies_the_shooter_at_once_and_its_engaged_flight_knows_where_they_are()
    {
        ScriptedPlayer session = new(loadout: WeaponTests.WithWeapons());
        Vector3D at = session.Member.Spawn.Location;
        session.Possess();
        (uint frame, double time) = session.Settle(30, 100, at);
        (frame, time) = Stand(session, frame, time, at, 16);
        Assert.Equal(AdminRefusal.None, session.Channels.SpawnArc(Arcs.Wasp, out WorldArc? spawned));
        WorldArc arc = Assert.IsType<WorldArc>(spawned);
        WorldArcs arcs = session.Raid.Arcs;
        Assert.Equal(ArcPerception.None, arcs.Perception(arc));

        // Before it has looked at anyone, the player's bullet hits it: combat on the shooter, looking where they shot from.
        session.Raid.BulletHits.Sink!.Hit(ArcHitTests.Shot(session.Member.Id, arc, arcs.Pose(arc).Location, new Vector3D(1, 0, 0)));
        ulong shooter = session.Player.AiTarget;
        Assert.Equal((ArcAiState.Combat, ArcAiState.FullAwareness, shooter), (arcs.AiState(arc).Alertness, arcs.AiState(arc).Awareness, arcs.AiState(arc).Target));
        Assert.Equal(ArcCombatRecord.Fighting, arcs.CombatRecord(arc));
        ArcPerception hit = arcs.Perception(arc);
        Assert.Equal((ArcAiState.Combat, shooter), (hit.Alertness, hit.Target));
        Assert.True(hit is { Stimulus: not null, TargetLocation: null, TargetVisible: false });

        // The raid log has the change: into combat on the shooter by a hit.
        ArcAlertnessLogEntry logged = Assert.Single(arcs.AlertnessEvents);
        Assert.Equal((arc.Index, ArcAiState.Idle, ArcAiState.Combat, shooter, ArcSense.Hit), (logged.Arc, logged.Change.From, logged.Change.To, logged.Change.ToTarget,
            logged.Change.Cause.Sense));
        string line = logged.ToJson().ToJsonString();
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        Assert.Equal(["arc", "class", "from", "to", "from_target", "target", "cause", "player", "distance_m", "angle_deg", "clearness", "awareness", "clock"],
            logged.ToJson().Select(field => field.Key));
        Assert.Contains("\"from\":\"idle\",\"to\":\"combat\"", line, StringComparison.Ordinal);
        Assert.Contains("\"cause\":\"hit\"", line, StringComparison.Ordinal);

        // Its looks then see the player in front of it: the location of the target's feet, in sight.
        Stand(session, frame, time, at, 1);
        ArcPerception seen = arcs.Perception(arc);
        Vector3D feet = Assert.IsType<Vector3D>(seen.TargetLocation);
        Assert.True(seen.TargetVisible);
        Assert.Equal(feet, seen.LastKnownLocation);
        Assert.True(Math.Abs(feet.X - at.X) + Math.Abs(feet.Y - at.Y) < 100, "the target is where the player stands");
    }

    [Fact]
    public void A_vanished_player_is_neither_seen_nor_heard_until_they_show_again()
    {
        ScriptedPlayer session = new(loadout: WeaponTests.WithWeapons());
        Vector3D at = session.Member.Spawn.Location;
        session.Possess();
        (uint frame, double time) = session.Settle(30, 100, at);
        (frame, time) = Stand(session, frame, time, at, 16);
        Assert.Equal(AdminRefusal.None, session.Channels.Vanish(null, out bool vanished));
        Assert.True(vanished);
        Assert.Equal(AdminRefusal.None, session.Channels.SpawnArc(Arcs.Wasp, out WorldArc? spawned));
        WorldArc arc = Assert.IsType<WorldArc>(spawned);
        WorldArcs arcs = session.Raid.Arcs;

        // Point-blank in front of it, and shooting it: the hit pushes it, but it neither sees nor hears the player.
        (frame, time) = Stand(session, frame, time, at, 2);
        session.Raid.BulletHits.Sink!.Hit(ArcHitTests.Shot(session.Member.Id, arc, arcs.Pose(arc).Location, new Vector3D(1, 0, 0)));
        (frame, time) = Stand(session, frame, time, at, 1);
        Assert.Equal((ArcAiState.Idle, 0UL), (arcs.AiState(arc).Alertness, arcs.AiState(arc).Target));
        Assert.NotNull(arcs.HitFlight(arc));

        // Shown again, they are identified at once.
        Assert.Equal(AdminRefusal.None, session.Channels.Vanish(false, out vanished));
        Assert.False(vanished);
        Stand(session, frame, time, at, 1);
        Assert.Equal((ArcAiState.Combat, session.Player.AiTarget), (arcs.AiState(arc).Alertness, arcs.AiState(arc).Target));
    }

    [Fact]
    public void An_arc_near_a_vanished_player_does_not_fall_asleep()
    {
        ScriptedPlayer session = new(loadout: WeaponTests.WithWeapons());
        Vector3D at = session.Member.Spawn.Location;
        session.Possess();
        (uint frame, double time) = session.Settle(30, 100, at);
        Assert.Equal(AdminRefusal.None, session.Channels.Vanish(true, out _));
        Assert.Equal(AdminRefusal.None, session.Channels.SpawnArc(Arcs.Wasp, out WorldArc? spawned));
        WorldArc arc = Assert.IsType<WorldArc>(spawned);
        Stand(session, frame, time, at, 3);
        Assert.False(session.Raid.Arcs.Sleeps(arc));
        Assert.Equal((ArcAiState.Idle, 0UL), (session.Raid.Arcs.AiState(arc).Alertness, session.Raid.Arcs.AiState(arc).Target));
    }

    [Fact]
    public void A_shot_is_heard_within_gunshot_range_of_the_shooter_or_when_the_bullet_passes_close()
    {
        ScriptedPlayer session = new(loadout: WeaponTests.WithWeapons());
        session.Possess();
        Assert.Null(session.Member.Motion);
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc arc = ArcHitTests.SpawnOnRoute(session);
        arcs.Advance(1000);
        Vector3D at = arcs.Pose(arc).Location;
        IBulletHitSink sink = session.Raid.BulletHits.Sink!;

        // Fired 250 m away: too far to hear, and so is where its bullet hits the ground there. Before its movement is known,
        // the shooter is where the bullet started.
        Vector3D far = at with { X = at.X + 25000 };
        arcs.HearShot(session.Player.AiTarget, far, GunshotLoudness.Ordinary, 1000);
        sink.Hit(WorldShot(session.Member.Id, far, far with { Z = far.Z - 1000 }));
        Assert.Equal(ArcPerception.None, arcs.Perception(arc));

        // From 150 m: heard, the shot's source to look at, too far to fly to; too far to tell it who shot or from where.
        Vector3D distant = at with { X = at.X + 15000 };
        arcs.HearShot(session.Player.AiTarget, distant, GunshotLoudness.Ordinary, 1000);
        ArcPerception heard = arcs.Perception(arc);
        Assert.Equal((ArcAiState.Idle, 0UL, distant, false, null), (heard.Alertness, heard.Target, heard.Stimulus!.Value, heard.Investigate, heard.LastKnownLocation));
        Assert.Empty(arcs.AlertnessEvents);

        // From 50 m: alert at once, the shooter its target, last known where they shot from, close enough to fly to.
        Vector3D near = at with { X = at.X + 5000 };
        arcs.HearShot(session.Player.AiTarget, near, GunshotLoudness.Ordinary, 1000);
        heard = arcs.Perception(arc);
        Assert.Equal((ArcAiState.Alert, session.Player.AiTarget, near, true, near), (heard.Alertness, heard.Target, heard.Stimulus!.Value, heard.Investigate, heard.LastKnownLocation!.Value));
        ArcAlertnessLogEntry logged = Assert.Single(arcs.AlertnessEvents);
        Assert.Equal((arc.Index, ArcAiState.Alert, session.Player.AiTarget, "gunshot"), (logged.Arc, logged.Change.To, logged.Change.ToTarget, logged.Change.Cause.Name));

        // From 250 m, the bullet passing 5 m from it: heard too, as something to look at.
        WorldArc other = arcs.Spawn(Arcs.Wasp, at with { Y = at.Y + 3000 }, default)!;
        Vector3D passing = at with { Y = at.Y + 3500 };
        sink.Hit(WorldShot(session.Member.Id, far with { Y = passing.Y }, passing with { X = passing.X - 1000 }));
        Assert.Equal((far with { Y = passing.Y }, 0UL), (arcs.Perception(other).Stimulus!.Value, arcs.Perception(other).Target));
    }

    [Fact]
    public void A_wasp_in_combat_alerts_the_wasps_of_its_spawner_and_no_others()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        session.Possess();
        (uint frame, double time) = session.Settle(30, 100, at);
        (frame, time) = Stand(session, frame, time, at, 16);
        WorldArcs arcs = session.Raid.Arcs;
        ArcSpawner spawner = TestGameData.Raid.ArcSpawners.First(item => item is { EnemyTable: "EGT_StaticWorld_WaspSingle", Routes.Count: 1 });
        ArcSpawner elsewhere = TestGameData.Raid.ArcSpawners.Where(item => item.Routes.Count == 1).MaxBy(item => ArcRoutes.Distance(item.Location, at))!;
        ArcMovementProfile movement = TestGameData.Arc(Arcs.Wasp).Profile.Flight!;
        WorldArc first = arcs.Spawn(Arcs.Wasp, spawner, TestGameData.Dam.SplinePaths, movement, null, 5)!;
        WorldArc second = arcs.Spawn(Arcs.Wasp, spawner, TestGameData.Dam.SplinePaths, movement, null, 6)!;
        WorldArc stranger = arcs.Spawn(Arcs.Wasp, elsewhere, TestGameData.Dam.SplinePaths, movement, null, 7)!;
        (frame, time) = Stand(session, frame, time, at, 1);
        Assert.Equal(ArcPerception.None, arcs.Perception(second));

        // Shot by the player: the first wasp's alert reaches the second within a second, with where the player was.
        ulong player = session.Player.AiTarget;
        Vector3D shooter = session.Member.Motion!.Motion.Position;
        arcs.Provoke(first, player, shooter, time);
        Stand(session, frame, time, at, 1.5);
        ArcPerception told = arcs.Perception(second);
        Assert.True(told.Alertness >= ArcAiState.Alert, "the second wasp is alert");
        Assert.Equal((player, shooter), (told.Target, told.LastKnownLocation!.Value));
        Assert.Equal(ArcPerception.None, arcs.Perception(stranger));
    }

    private static BulletHit WorldShot(long shooter, Vector3D start, Vector3D end)
    {
        HitResult result = new() { BlockingHit = true, Location = end, ImpactPoint = end, TraceStart = start, TraceEnd = end };
        return new BulletHit(shooter, FunctionNames.ServerHandleClientHitOnPawn, 1, BulletHitTarget.World, 0, null, result, 19000, null, 1000);
    }

    private static bool Spawns(ChannelBunch bunch, WorldArc arc)
    {
        if (!bunch.Opened || bunch.CloseReason is not null || !bunch.MustBeMapped)
        {
            return false;
        }

        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        MustMapGuids.Read(reader);
        return NetGuid.Read(reader) == arc.Guid;
    }

    private static (ObjectExports Exports, IReadOnlyList<ulong> Roots) Exports(ChannelBunch bunch) => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits));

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
}
