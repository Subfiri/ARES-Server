using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>A Wasp placed by hand firing its rifle at a scripted player, through the raid's ARCs (no movement, no collision).</summary>
public sealed class ArcFireControlTests
{
    private const double Step = 1.0 / 30;
    private const ulong Player = 0x5151;
    private const double Tolerance = 1e-9;

    private static readonly Vector3D s_wasp = new(100000, 100000, 1000);

    // Four metres ahead of it and lower: within its instant identify radius, so it goes into combat at its first look.
    private static readonly Vector3D s_near = new(100400, 100000, 850);

    private static ArcWeapon Rifle => TestGameData.Arc(Arcs.Wasp).Weapon!;

    private static ArcShootingProfile Profile => TestGameData.Arc(Arcs.Wasp).Profile.Shooting!;

    [Fact]
    public void A_wasp_in_combat_winds_up_fires_its_pattern_cools_down_and_starts_again()
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players) = Raid();
        players.Add(Standing(s_near));
        Clock clock = new(arcs);
        clock.Until(() => arcs.AiState(arc).Alertness == ArcAiState.Combat, 2);
        double combat = clock.Time;
        clock.Until(() => arcs.FireLog(arc).End > 0, 5);
        clock.Until(() => Entries(arcs.FireLog(arc)).Count(entry => entry.Label == "Start") == 2, 20);
        List<Entry> log = Entries(arcs.FireLog(arc));

        // Start: the player's target component, the aim height above their feet; the first one a drawn delay into combat.
        CapabilityEvent start = ((ArcCapabilityEventMessage)arcs.FireLog(arc).Since(0).First()).Event;
        Assert.Equal((CapabilityEventType.Start, Player, Rifle.CapabilityId), (start.Type, start.Target, (int)start.CapabilityId));
        Assert.Equal(s_near with { Z = s_near.Z + Profile.AimHeight }, start.Location);
        double started = log[0].Time;
        Assert.InRange(started - combat, Profile.FirstDelayMinSeconds - Step, Profile.FirstDelayMaxSeconds + Step);

        // Winding up on the next update, ready once wound up (with the lock time), the activation with the first shot.
        Assert.Equal(("Start", "Windup"), (log[0].Label, log[1].Label));
        Assert.Equal(started + Step, log[1].Time, 1e-6);
        Entry ready = log.First(entry => entry.Label == "Ready");
        Assert.InRange(ready.Time - started, Rifle.WindUpSeconds + Profile.WindUpExtraSeconds, Rifle.WindUpSeconds + Profile.WindUpExtraSeconds + Step + 1e-6);
        int activation = log.FindIndex(entry => entry.Label == "Activation");
        Assert.Equal(("Shot", "Bullet"), (log[activation + 1].Label, log[activation + 2].Label));
        Assert.True(log[activation].Time > ready.Time);

        // As many shots as the pattern the activation describes; each a shot state and its bullet, then a wait on the next
        // update, each at least its delay after the previous one.
        ProceduralActivationCall call = log[activation].Activation!;
        ProceduralPattern pattern = ProceduralPattern.Generate(Rifle.Pattern, new ProceduralActivation(call.CalculationData, call.Seed));
        Entry stop = log.First(entry => entry.Label == "Stop");
        List<Entry> shots = [.. log.Where(entry => entry.Label == "Shot" && entry.Time < stop.Time)];
        Assert.Equal(pattern.Delays.Count, shots.Count);
        Assert.Equal(shots.Count, log.Count(entry => entry.Label == "Bullet" && entry.Time < stop.Time));
        double previous = ready.Time;
        for (int index = 0; index < shots.Count; index++)
        {
            Assert.True(shots[index].Time - previous > pattern.Delays[index] - Tolerance, $"shot {index} waits its delay");
            Assert.Contains(log, entry => entry.Label == "Wait" && Math.Abs(entry.Time - (shots[index].Time + Step)) < 1e-6);
            previous = shots[index].Time;
        }

        // The last wait, then the pattern's end and the cool-down an update apart; the stop once wound down.
        Entry end = log.First(entry => entry.Label == "PatternEnd");
        Entry cooldown = log.First(entry => entry.Label == "Cooldown");
        Assert.Equal((shots[^1].Time + (2 * Step), end.Time + Step), (end.Time, cooldown.Time), new TimeTolerance());
        Assert.InRange(stop.Time - cooldown.Time, Rifle.WindDownSeconds + Profile.WindDownExtraSeconds, Rifle.WindDownSeconds + Profile.WindDownExtraSeconds + Step + 1e-6);

        // Stopping: the cool-down state again and idle as one call, then the stop event (the start's location, no target),
        // numbered cool-down, stop, idle.
        ArcFireMessage[] messages = [.. arcs.FireLog(arc).Since(0)];
        int stopAt = Array.FindIndex(messages, message => message is ArcCapabilityEventMessage { Event.Type: CapabilityEventType.Stop });
        CapabilityStateChange[] stopping = [.. ((ArcCapabilityStatesMessage)messages[stopAt - 1]).States];
        CapabilityEvent stopped = ((ArcCapabilityEventMessage)messages[stopAt]).Event;
        Assert.Equal((WaspRifle.States.Cooldown, WaspRifle.States.Idle), (stopping[0].State, stopping[1].State));
        Assert.Equal((stopping[0].Sequence + 1, stopping[0].Sequence + 2), (stopped.Sequence, stopping[1].Sequence));
        Assert.Equal((0UL, start.Location), (stopped.Target, stopped.Location));

        // States and events share one sequence: every number once, none skipped.
        int[] sequences = [.. messages.SelectMany(Sequences)];
        Assert.Equal(Enumerable.Range(0, sequences.Length), sequences.Order());

        // The next pattern starts the re-engage delay after the stop.
        Entry again = log.Where(entry => entry.Label == "Start").ElementAt(1);
        Assert.InRange(again.Time - stop.Time, Profile.ReengageSeconds - 1e-6, Profile.ReengageSeconds + Step + 1e-6);
        ArcShotLogEntry logged = Assert.Single(arcs.ShotEvents);
        Assert.Equal((Player, pattern.Delays.Count, pattern.Delays.Count, null), (logged.Pattern.Target, logged.Pattern.Planned, logged.Pattern.Shots, logged.Pattern.Interruption));
        Assert.Equal(pattern.Delays.Count, logged.Pattern.ReachedTarget);
        Assert.Equal("raid_arc_shot", WorldArcs.ShotEventName);
        Assert.Equal(4.3, (double)logged.ToJson()["distance_m"]!, 1);
    }

    [Fact]
    public void Advancing_again_to_the_same_time_adds_no_fire()
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players) = Raid();
        players.Add(Standing(s_near));
        Clock clock = new(arcs);
        clock.Until(() => Entries(arcs.FireLog(arc)).Any(entry => entry.Label == "Wait"), 10);
        for (int index = 0; index < 60; index++)
        {
            clock.Tick();
            arcs.Advance(clock.Time);
            long end = arcs.FireLog(arc).End;
            arcs.Advance(clock.Time);
            arcs.Advance(clock.Time - Step);
            Assert.Equal(end, arcs.FireLog(arc).End);
        }
    }

    [Fact]
    public void A_wasp_does_not_fire_while_idle_alert_dead_or_despawned()
    {
        // Idle: no one around.
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players) = Raid();
        Clock clock = new(arcs);
        clock.Run(8);
        Assert.Equal(0, arcs.FireLog(arc).End);
        Assert.Equal(ArcTurretAim.None, arcs.TurretAim(arc));

        // Held alert on the player in front of it.
        players.Add(Standing(s_near));
        Assert.True(arcs.ForceAlertness(arc, new ArcForcedAlertness(ArcAiState.Alert, Player)));
        clock.Run(8);
        Assert.Equal(0, arcs.FireLog(arc).End);

        // A wreck: neither on its own nor forced.
        Assert.True(arcs.ForceAlertness(arc, null));
        Assert.True(arcs.Kill(arc));
        clock.Run(8);
        Assert.Equal(0, arcs.FireLog(arc).End);
        Assert.False(arcs.ForceFire(arc, Player));

        // Despawned in combat, before it starts.
        (WorldArcs others, WorldArc other, List<ArcSensedPlayer> near) = Raid();
        near.Add(Standing(s_near));
        Clock later = new(others);
        later.Run(0.5);
        Assert.Equal(ArcAiState.Combat, others.AiState(other).Alertness);
        Assert.Equal(1, others.DespawnAll());
        later.Run(8);
        Assert.Equal(0, others.FireLog(other).End);
    }

    [Fact]
    public void Losing_sight_while_winding_up_still_fires_the_whole_pattern_at_where_it_last_saw_the_target()
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players) = Raid();
        players.Add(Standing(s_near));
        Clock clock = new(arcs);
        clock.Until(() => Entries(arcs.FireLog(arc)).Any(entry => entry.Label == "Windup"), 5);

        // The player goes 60 m off, past what it tracks: out of sight. It keeps winding up and fires every shot.
        players[0] = Standing(s_near with { X = s_near.X + 6000 });
        clock.Until(() => Entries(arcs.FireLog(arc)).Any(entry => entry.Label == "Stop"), 15);
        List<Entry> log = Entries(arcs.FireLog(arc));
        Assert.DoesNotContain(log, entry => entry.Label == "Interrupted");
        ArcShotLogEntry logged = Assert.Single(arcs.ShotEvents);
        Assert.Equal(((string?)null, logged.Pattern.Planned), (logged.Pattern.Interruption, (int?)logged.Pattern.Shots));
        Assert.True(logged.Pattern.Shots > 0);
        ArcShotMessage first = arcs.FireLog(arc).Since(0).OfType<ArcShotMessage>().First();
        Vector3D aim = s_near with { Z = s_near.Z + Profile.AimHeight };
        double along = Math.Atan2(first.Velocity.Y, first.Velocity.X) - Math.Atan2(aim.Y - first.Start.Y, aim.X - first.Start.X);
        // Out of sight it fires ahead where it looks, which is about where it last saw them.
        Assert.InRange(Math.Abs(along), 0, Math.PI / 36);
    }

    [Fact]
    public void Losing_sight_while_winding_up_cuts_the_pattern_short_when_the_profile_says_so()
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players) = Raid(Profile with { InterruptOnSightLossInWindUp = true });
        players.Add(Standing(s_near));
        Clock clock = new(arcs);
        clock.Until(() => Entries(arcs.FireLog(arc)).Any(entry => entry.Label == "Windup"), 5);

        // The player goes 60 m off, past what it tracks: out of sight.
        double gone = clock.Time;
        players[0] = Standing(s_near with { X = s_near.X + 6000 });
        clock.Until(() => Entries(arcs.FireLog(arc)).Any(entry => entry.Label == "Stop"), 10);
        List<Entry> log = Entries(arcs.FireLog(arc));
        Assert.Equal(["Start", "Windup", "Interrupted", "Reset", "Interrupted", "Idle", "Stop"], log.Select(entry => entry.Label));
        Assert.InRange(log[2].Time - gone, Profile.SightLossGraceSeconds, Profile.SightLossGraceSeconds + 0.2);
        Assert.InRange(log[4].Time - log[2].Time, Rifle.WindDownSeconds + Profile.WindDownExtraSeconds, Rifle.WindDownSeconds + Profile.WindDownExtraSeconds + Step + 1e-6);

        // Numbered reset, interrupted, then interrupted, stop, idle; sent states first.
        ArcFireMessage[] messages = [.. arcs.FireLog(arc).Since(0)];
        Assert.Equal([0, 1, 3, 2, 4, 6, 5], messages.SelectMany(Sequences).Select(number => (int)number));
        ArcShotLogEntry logged = Assert.Single(arcs.ShotEvents);
        Assert.Equal(("sight", 0, (int?)null), (logged.Pattern.Interruption, logged.Pattern.Shots, logged.Pattern.Planned));
    }

    [Fact]
    public void Its_shots_follow_a_target_it_sees_moving_through_the_burst()
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players) = Raid();
        players.Add(Standing(s_near));
        Clock clock = new(arcs);
        clock.Until(() => Shots(arcs, arc).Count > 0, 10);
        ArcShotMessage first = Shots(arcs, arc)[0];

        // The player steps three metres aside, still in sight: the next shots go where they are now.
        Vector3D moved = s_near with { Y = s_near.Y + 300 };
        players[0] = Standing(moved);
        clock.Until(() => arcs.Perception(arc).TargetLocation is { } seen && Math.Abs(seen.Y - moved.Y) < 1, 2);
        int fired = Shots(arcs, arc).Count;
        clock.Until(() => Shots(arcs, arc).Count > fired, 2);
        ArcShotMessage later = Shots(arcs, arc)[^1];
        Assert.InRange(Off(later, moved with { Z = moved.Z + Profile.AimHeight }), 0, 1.5);
        Assert.True(Off(first, moved with { Z = moved.Z + Profile.AimHeight }) > 10);
    }

    [Fact]
    public void Out_of_sight_mid_burst_it_fires_straight_ahead_where_it_looks()
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players) = Raid();
        players.Add(Standing(s_near));
        Clock clock = new(arcs);
        clock.Until(() => Shots(arcs, arc).Count > 0, 10);

        // The player goes 60 m off, out of sight: the next shot flies along its heading.
        players[0] = Standing(s_near with { X = s_near.X + 6000 });
        clock.Until(() => !arcs.Perception(arc).TargetVisible, 2);
        int fired = Shots(arcs, arc).Count;
        clock.Until(() => Shots(arcs, arc).Count > fired, 3);
        ArcShotMessage blind = Shots(arcs, arc)[^1];
        double heading = arcs.Pose(arc).Yaw;
        double flight = Math.Atan2(blind.Velocity.Y, blind.Velocity.X);
        Assert.InRange(Math.Abs(Math.IEEERemainder(flight - heading, 2 * Math.PI)) * 180 / Math.PI, 0, Profile.SpreadDegrees + 0.5);
    }

    [Fact]
    public void Its_death_mid_pattern_stops_it_at_once()
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players) = Raid();
        players.Add(Standing(s_near));
        Clock clock = new(arcs);
        clock.Until(() => Entries(arcs.FireLog(arc)).Any(entry => entry.Label == "Shot"), 10);
        Assert.True(arcs.Kill(arc));
        long end = arcs.FireLog(arc).End;
        clock.Tick();
        arcs.Advance(clock.Time);
        // The bullet it had fired before still hits.
        ArcFireMessage[] last = [.. arcs.FireLog(arc).Since(end).Where(message => message is not ArcPlayerHitMessage)];
        Assert.Equal(3, last.Length);
        Assert.Equal([WaspRifle.States.Interrupted, WaspRifle.States.Idle], ((ArcCapabilityStatesMessage)last[0]).States.Select(state => state.State));
        Assert.Equal([CapabilityEventType.Reset, CapabilityEventType.Stop], last.Skip(1).Select(message => ((ArcCapabilityEventMessage)message).Event.Type));
        Assert.Equal(ArcTurretAim.None, arcs.TurretAim(arc));
        clock.Run(10);
        Assert.Equal(3, arcs.FireLog(arc).Since(end).Count(message => message is not ArcPlayerHitMessage));
        Assert.Equal("death", Assert.Single(arcs.ShotEvents).Pattern.Interruption);
    }

    [Fact]
    public void A_stun_cuts_its_pattern_short_and_it_starts_none_until_that_is_over()
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players) = Raid();
        players.Add(Standing(s_near));
        Clock clock = new(arcs);
        clock.Until(() => Entries(arcs.FireLog(arc)).Any(entry => entry.Label == "Shot"), 10);
        double over = clock.Time + 7;
        Assert.True(arcs.Stun(arc, over, 0.3));
        clock.Run(6.5);
        Assert.True(arcs.IsStunned(arc));
        Assert.Equal("weapon", Assert.Single(arcs.ShotEvents).Pattern.Interruption);
        Assert.Single(Entries(arcs.FireLog(arc)), entry => entry.Label == "Start");

        clock.Until(() => Entries(arcs.FireLog(arc)).Count(entry => entry.Label == "Start") == 2, 20);
        Assert.False(arcs.IsStunned(arc));
        Assert.True(clock.Time >= over);
        Assert.True(arcs.Kill(arc));
        Assert.False(arcs.Stun(arc, over + 60, 0.3));
    }

    [Fact]
    public void Forced_fire_runs_one_pattern_at_a_player_out_of_sight_then_gives_the_wasp_back()
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players) = Raid();
        Vector3D far = s_near with { X = s_near.X + 6000 };
        players.Add(Standing(far));
        Clock clock = new(arcs);
        clock.Run(2);
        Assert.Equal(ArcAiState.Idle, arcs.AiState(arc).Alertness);
        Assert.False(arcs.ForceFire(arc, 0));
        Assert.True(arcs.ForceFire(arc, Player));
        Assert.False(arcs.ForceFire(arc, Player));

        // Held in combat on the player at once; the start on the next advance, at the player's real location.
        Assert.Equal((ArcAiState.Combat, Player), (arcs.AiState(arc).Alertness, arcs.AiState(arc).Target));
        clock.Tick();
        arcs.Advance(clock.Time);
        CapabilityEvent start = ((ArcCapabilityEventMessage)arcs.FireLog(arc).Since(0).Single()).Event;
        Assert.Equal((CapabilityEventType.Start, far with { Z = far.Z + Profile.AimHeight }), (start.Type, start.Location));
        Assert.False(arcs.ForceFire(arc, Player));

        // One full pattern, then the hold is gone and it stops (out of sight it does not start again).
        clock.Until(() => Entries(arcs.FireLog(arc)).Any(entry => entry.Label == "Stop"), 15);
        Assert.Null(Entries(arcs.FireLog(arc)).FirstOrDefault(entry => entry.Label is "Interrupted" or "Reset"));
        Assert.NotEqual((ArcAiState.Combat, Player), (arcs.AiState(arc).Alertness, arcs.AiState(arc).Target));
        long end = arcs.FireLog(arc).End;
        clock.Run(6);
        Assert.Equal(end, arcs.FireLog(arc).End);
        ArcShotLogEntry logged = Assert.Single(arcs.ShotEvents);
        Assert.True(logged.Pattern.Forced);
        Assert.Equal(logged.Pattern.Planned, logged.Pattern.Shots);
    }

    [Fact]
    public void The_turret_aim_tracks_from_the_start_then_holds_the_locked_aim_until_the_stop()
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players) = Raid();
        players.Add(Standing(s_near));
        Clock clock = new(arcs);
        ArcBlackboard blackboard = Arcs.Wasp.Blackboard;
        clock.Until(() => arcs.FireLog(arc).End > 0, 5);

        // Tracking from the start: one entry per rifle part, the default aim point, neutral offsets, the target.
        ArcTurretAim tracking = ArcTurretAim.Read(arcs.State(arc)[blackboard.TurretAimSlot].Value);
        Assert.Equal(Rifle.PartIds, tracking.Guns.Select(gun => gun.PartId));
        int stamp = (int)Math.Floor(ArcPartFacing.StampsPerSecond * clock.Time);
        double origin = ArcTurretAim.AimPointRange.Value(ArcTurretAim.AimPointRange.Quantize(0));
        Assert.All(tracking.Guns, gun => Assert.Equal(
            (ArcTurretAim.Tracking, new Vector3D(origin, origin, origin), (ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset), stamp, Player),
            (gun.Mode, gun.AimPoint, gun.UnknownOffsets, gun.UnknownStamp, gun.Target)));

        // Locked at ready on the standing player's aim height (no lead), as the blackboard quantizes it.
        clock.Until(() => Entries(arcs.FireLog(arc)).Any(entry => entry.Label == "Ready"), 5);
        ArcGunAim locked = ArcTurretAim.Read(arcs.State(arc)[blackboard.TurretAimSlot].Value).Guns[0];
        Assert.Equal(ArcTurretAim.Locked, locked.Mode);
        Vector3D aim = s_near with { Z = s_near.Z + Profile.AimHeight };
        Assert.Equal(aim.X, locked.AimPoint.X, 0.2);
        Assert.Equal(aim.Z, locked.AimPoint.Z, 0.2);
        Assert.True(locked.UnknownStamp > stamp);

        // Bullets leave the left rifle's muzzle toward it, within the spread cone, at the muzzle speed.
        clock.Until(() => Entries(arcs.FireLog(arc)).Any(entry => entry.Label == "Bullet"), 2);
        ArcShotMessage bullet = arcs.FireLog(arc).Since(0).OfType<ArcShotMessage>().First();
        Vector3D muzzle = Rifle.Muzzles[0].Transform.Translation;
        Assert.Equal(new Vector3D(s_wasp.X + muzzle.X, s_wasp.Y + muzzle.Y, s_wasp.Z + muzzle.Z), bullet.Start);
        Assert.Equal(Rifle.Ability.MuzzleSpeed, bullet.Velocity.Length(), 0.5);
        Assert.Equal(((float)Rifle.Ability.Range, (float)Rifle.Ability.GravityScale, Rifle.Ability.ProjectileClass), (bullet.Range, bullet.GravityScale, bullet.ProjectileClass));
        Vector3D toward = new(aim.X - bullet.Start.X, aim.Y - bullet.Start.Y, aim.Z - bullet.Start.Z);
        double cosine = ((toward.X * bullet.Velocity.X) + (toward.Y * bullet.Velocity.Y) + (toward.Z * bullet.Velocity.Z))
            / (Math.Sqrt((toward.X * toward.X) + (toward.Y * toward.Y) + (toward.Z * toward.Z)) * bullet.Velocity.Length());
        Assert.InRange(Math.Acos(Math.Min(cosine, 1)) * 180 / Math.PI, 0, Profile.SpreadDegrees + 0.01);

        // None once stopped.
        clock.Until(() => Entries(arcs.FireLog(arc)).Any(entry => entry.Label == "Stop"), 10);
        Assert.Equal(ArcTurretAim.None, arcs.TurretAim(arc));
        Assert.Empty(ArcTurretAim.Read(arcs.State(arc)[blackboard.TurretAimSlot].Value).Guns);
    }

    [Fact]
    public void The_lock_leads_a_moving_target_it_sees()
    {
        // Twelve metres ahead, moving sideways: the aim leads by the bullet's flight time.
        Vector3D feet = s_wasp with { X = s_wasp.X + 1200, Z = s_wasp.Z - 150 };
        Vector3D centre = feet with { Z = feet.Z + Profile.AimHeight };
        Vector3D muzzle = new(s_wasp.X + Rifle.Muzzles[0].Transform.Translation.X, s_wasp.Y + Rifle.Muzzles[0].Transform.Translation.Y,
            s_wasp.Z + Rifle.Muzzles[0].Transform.Translation.Z);
        Vector3D led = LockedAim(feet, new Vector3D(0, 400, 0));
        double flight = Math.Sqrt(Math.Pow(centre.X - muzzle.X, 2) + Math.Pow(centre.Y + (400 * Distance(muzzle, centre) / Rifle.Ability.MuzzleSpeed) - muzzle.Y, 2)
            + Math.Pow(centre.Z - muzzle.Z, 2)) / Rifle.Ability.MuzzleSpeed;
        Assert.Equal(centre.Y + (400 * flight * Rifle.Ability.PredictionWeight), led.Y, 0.3);
        Assert.Equal(centre.X, led.X, 0.3);
    }

    [Fact]
    public void The_shipped_shooting_profile_and_rifle_match_the_official_wasp()
    {
        ArcShootingProfile profile = Profile;
        Assert.Equal((1.5, 2.2, 1.87, true), (profile.FirstDelayMinSeconds, profile.FirstDelayMaxSeconds, profile.ReengageSeconds, profile.SightRequired));
        Assert.Equal((0.4, 0.37, 0.5), (profile.WindUpExtraSeconds, profile.WindDownExtraSeconds, profile.SightLossGraceSeconds));
        Assert.Equal((false, false), (profile.InterruptOnSightLossInWindUp, profile.InterruptOnSightLossInBurst));
        Assert.Equal((100.0, 1.0, true, 30.0), (profile.AimHeight, profile.SpreadDegrees, profile.TrackInBurst, profile.AimStampPerSecond));
        Assert.Equal((13000.0, 5000.0), (profile.BulletEffectRange, profile.ImpactEffectRange));
        (WorldArcs arcs, WorldArc arc, _) = Raid();
        Assert.Equal((13000.0, 5000.0), arcs.ShotAudience(arc));
        Assert.Equal((0, 3.0, 3.0, true, 0.5), (Rifle.CapabilityId, Rifle.WindUpSeconds, Rifle.WindDownSeconds, Rifle.LockBeforeActivation, Rifle.RequiredIntactness));
    }

    [Fact]
    public void A_weapon_whose_state_machine_is_not_known_is_reported_and_not_fired()
    {
        Assert.All(TestGameData.Raid.ArcBuilds.Values, arc => Assert.Null(arc.UnknownWeapon));

        ArcWeapon other = Rifle with { StateMachineClass = "/Game/Test/CSM_Other.CSM_Other_C" };
        ArcBuild wasp = TestGameData.Arc(Arcs.Wasp).Armed(Arcs.Wasp, [other]);
        Assert.Equal(other, wasp.UnknownWeapon);
        Assert.Null(wasp.Weapon);
    }

    // The raid's ARCs perceiving the listed players, with a wasp placed by hand facing along X.
    private static (WorldArcs Arcs, WorldArc Arc, List<ArcSensedPlayer> Players) Raid(ArcShootingProfile? profile = null)
    {
        List<ArcSensedPlayer> players = [];
        WorldArcs arcs = new ArcYard
        {
            Moves = false,
            Players = () => players,
            Change = shipped => shipped with { Profile = shipped.Profile with { Shooting = profile ?? shipped.Profile.Shooting } },
        }.Build();
        WorldArc arc = arcs.Spawn(Arcs.Wasp, s_wasp, default)!;
        return (arcs, arc, players);
    }

    private static List<ArcShotMessage> Shots(WorldArcs arcs, WorldArc arc) => [.. arcs.FireLog(arc).Since(0).OfType<ArcShotMessage>()];

    // Degrees between a shot's flight and the line from its muzzle to a point.
    private static double Off(ArcShotMessage shot, Vector3D point)
    {
        Vector3D to = new(point.X - shot.Start.X, point.Y - shot.Start.Y, point.Z - shot.Start.Z);
        double dot = (to.X * shot.Velocity.X) + (to.Y * shot.Velocity.Y) + (to.Z * shot.Velocity.Z);
        double lengths = Math.Sqrt((to.X * to.X) + (to.Y * to.Y) + (to.Z * to.Z)) * shot.Velocity.Length();
        return Math.Acos(Math.Clamp(dot / lengths, -1, 1)) * 180 / Math.PI;
    }

    private static ArcSensedPlayer Standing(Vector3D feet) => new(Player, feet, default, CharacterStance.Stand, false, LocoMode.Still, null);

    // Where a wasp held in combat on a player it sees locks its aim (its first gun's entry at ready).
    private static Vector3D LockedAim(Vector3D feet, Vector3D velocity)
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players) = Raid();
        players.Add(new ArcSensedPlayer(Player, feet, velocity, CharacterStance.Stand, false, LocoMode.Walking, null));
        Assert.True(arcs.ForceAlertness(arc, new ArcForcedAlertness(ArcAiState.Combat, Player)));
        Clock clock = new(arcs);
        clock.Until(() => Entries(arcs.FireLog(arc)).Any(entry => entry.Label == "Ready"), 8);
        return arcs.TurretAim(arc).Guns[0].AimPoint;
    }

    private static double Distance(Vector3D a, Vector3D b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));

    private static IEnumerable<byte> Sequences(ArcFireMessage message) => message switch
    {
        ArcCapabilityStatesMessage states => states.States.Select(state => state.Sequence),
        ArcCapabilityEventMessage events => [events.Event.Sequence],
        _ => [],
    };

    // The log flattened: each event, state change, activation and bullet with its time.
    private static List<Entry> Entries(ArcFireLog log) => [.. log.Since(0).SelectMany(message => message switch
    {
        ArcCapabilityEventMessage events => [new Entry(message.Time, events.Event.Type.ToString(), null)],
        ArcCapabilityStatesMessage states => states.States.Select(state => new Entry(message.Time, Name(state.State), null)),
        ArcActivationMessage activation => [new Entry(message.Time, "Activation", activation.Activation)],
        ArcPlayerHitMessage => [],
        _ => (IEnumerable<Entry>)[new Entry(message.Time, "Bullet", null)],
    })];

    private static readonly Dictionary<CapabilityStatePath, string> s_stateNames = new()
    {
        [WaspRifle.States.Windup] = "Windup",
        [WaspRifle.States.Ready] = "Ready",
        [WaspRifle.States.Shot] = "Shot",
        [WaspRifle.States.Wait] = "Wait",
        [WaspRifle.States.PatternEnd] = "PatternEnd",
        [WaspRifle.States.Cooldown] = "Cooldown",
        [WaspRifle.States.Idle] = "Idle",
        [WaspRifle.States.Interrupted] = "Interrupted",
    };

    private static string Name(CapabilityStatePath state) => s_stateNames.GetValueOrDefault(state) ?? state.ToString();

    // One that stops to fire stays where it can, but not where something keeps its gun off its target for longer than the grace time.
    [Fact]
    public void One_that_holds_its_place_leaves_it_when_its_gun_stays_blocked()
    {
        ArcFireControl control = new(Rifle, Arcs.Wasp.TurretStates[Rifle.StateMachineClass], Profile with { HoldsPosition = true }, new ArcCapabilitySequence(), new ArcFireLog(), 0, 1);
        FreeGunner gunner = new();
        ArcFireSituation free = new(true, false, ArcAiState.Combat, Player, true, s_near, true);
        double now = 0;
        Update(free, () => control.HoldsPosition);
        Update(free, () => control.Phase == ArcFirePhase.Idle);
        Assert.True(control.HoldsPosition);

        // Blocked for a moment, it stays.
        double blocked = now;
        Update(free with { Points = false }, () => now - blocked > Profile.SightLossGraceSeconds / 2);
        Assert.True(control.HoldsPosition);
        Update(free with { Points = false }, () => !control.HoldsPosition);
        Assert.InRange(now - blocked, Profile.SightLossGraceSeconds, Profile.SightLossGraceSeconds + (3 * Step));

        // So does one whose gun is only blocked while it fires.
        Update(free, () => control.Phase == ArcFirePhase.WindingUp);
        Assert.True(control.HoldsPosition);
        Update(free with { Points = false }, () => control.Phase is ArcFirePhase.WindingDown or ArcFirePhase.Idle);
        Assert.False(control.HoldsPosition);
        return;

        void Update(ArcFireSituation situation, Func<bool> done)
        {
            for (int step = 0; step == 0 || !done(); step++)
            {
                Assert.True(step < 1000, "it happens in time");
                now += Step;
                control.Update(now, situation, gunner);
            }
        }
    }

    [Fact]
    public void Nothing_starts_while_the_ARC_does_something_that_is_in_the_way()
    {
        ArcFireControl control = new(Rifle, Arcs.Wasp.TurretStates[Rifle.StateMachineClass], Profile, new ArcCapabilitySequence(), new ArcFireLog(), 0, 1);
        FreeGunner gunner = new();
        ArcFireSituation free = new(true, false, ArcAiState.Combat, Player, true, s_near, true);
        double now = 0;
        for (; now < Profile.FirstDelayMaxSeconds + 1; now += Step)
        {
            control.Update(now, free with { Held = true }, gunner);
        }

        // An operator's order waits as well.
        control.ForcePending = true;
        control.Update(now, free with { Held = true }, gunner);
        Assert.Equal((ArcFirePhase.Idle, true), (control.Phase, control.ForcePending));

        control.Update(now + Step, free, gunner);
        Assert.Equal((ArcFirePhase.Starting, true), (control.Phase, control.Forced));

        // One that runs goes on.
        control.Update(now + (2 * Step), free with { Held = true }, gunner);
        Assert.Equal(ArcFirePhase.WindingUp, control.Phase);
    }

    /// <summary>The ARCs with a gun, by name.</summary>
    public static TheoryData<string> Shooters =>
        [.. new[] { Arcs.Wasp, Arcs.Hornet, Arcs.Rocketeer, Arcs.Skulker, Arcs.Turret, Arcs.Sentinel, Arcs.Bastion, Arcs.Bombardier, Arcs.Bully }.Select(static arc => arc.Name)];

    // Guns have a lot of health: a hit that leaves one whole changes nothing.
    [Theory]
    [MemberData(nameof(Shooters))]
    public void A_gun_that_was_hit_fires_until_it_breaks(string name)
    {
        ArcClass type = Arcs.All.First(arc => arc.Name == name);
        WorldArcs arcs = new ArcYard { Moves = false }.Build();
        WorldArc arc = arcs.Spawn(type, s_wasp, default)!;
        ArcWeapon weapon = TestGameData.Arc(type).Weapon!;
        ArcHealth health = arcs.Health(arc)!;
        double[] full = [.. health.Health];
        foreach (int part in weapon.PartIds)
        {
            arcs.Shoot(arc, health.Model.Parts[part].Bone, ArcDamageSamples.FerroI, 1000, s_wasp, 7);
            Assert.InRange(health.Health[part], 1, full[part] - 1);
        }

        Assert.True(arcs.ForceFire(arc, Player));

        WorldArc broken = arcs.Spawn(type, s_wasp, default)!;
        foreach (int part in weapon.PartIds)
        {
            Assert.NotNull(arcs.Break(broken, health.Model.Parts[part].Bone));
        }

        Assert.False(arcs.ForceFire(broken, Player));
    }

    [Fact]
    public void A_flying_wasp_facing_away_from_its_target_does_not_fire()
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players) = Raid();
        // Enter combat with the player in front, then move the player directly behind the wasp (which faces +X).
        players.Add(Standing(s_near));
        Clock clock = new(arcs);
        clock.Until(() => arcs.AiState(arc).Alertness == ArcAiState.Combat, 5);
        int shotsBefore = Shots(arcs, arc).Count;
        players[0] = Standing(s_wasp with { X = s_wasp.X - 400, Z = s_wasp.Z - 150 });
        clock.Run(8);
        Assert.Equal(shotsBefore, Shots(arcs, arc).Count);
    }

    private sealed record Entry(double Time, string Label, ProceduralActivationCall? Activation);

    // Compares pairs of times to a microsecond.
    private sealed class TimeTolerance : IEqualityComparer<(double, double)>
    {
        public bool Equals((double, double) x, (double, double) y) => Math.Abs(x.Item1 - y.Item1) < 1e-6 && Math.Abs(x.Item2 - y.Item2) < 1e-6;

        public int GetHashCode((double, double) obj) => 0;
    }

    // The raid clock, advanced a frame at a time.
    // Has a free way to its target wherever it is, and fires into the air.
    private sealed class FreeGunner : IArcGunner
    {
        public Vector3D? AimAt(ulong target) => s_near;

        public Vector3D AimAhead(ulong target) => s_near;

        public (ArcShotMessage? Shot, bool ReachesTarget) Fire(double now, Vector3D aimPoint, ulong target) => (null, false);

        public double DistanceTo(Vector3D location) => ArcRoutes.Distance(s_wasp, location);

        public bool Reaches(ulong target) => true;

        public int CountTargets(ulong target) => 1;
    }

    private sealed class Clock(WorldArcs arcs)
    {
        private int _frame;

        public double Time => _frame * Step;

        public void Tick() => _frame++;

        public void Run(double seconds)
        {
            for (int end = _frame + (int)Math.Round(seconds / Step); _frame < end;)
            {
                Tick();
                arcs.Advance(Time);
            }
        }

        public void Until(Func<bool> condition, double seconds)
        {
            for (int end = _frame + (int)Math.Round(seconds / Step); !condition();)
            {
                Assert.True(_frame < end, "it happens in time");
                Tick();
                arcs.Advance(Time);
            }
        }
    }
}
