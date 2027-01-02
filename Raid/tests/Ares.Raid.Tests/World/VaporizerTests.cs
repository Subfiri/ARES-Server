using System.Numerics;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>A Vaporizer fighting scripted players over a floor: how it flies, its three lasers and the shield it puts up by itself.</summary>
public sealed class VaporizerTests
{
    private const double Step = 1.0 / 30;
    private const ulong Target = 0x5151;
    private const ulong Other = 0x5252;
    private const double Floor = 500;

    private static readonly Vector3D s_vaporizer = new(100000, 100000, Floor + 600);

    [Fact]
    public void It_keeps_its_distance_and_height_and_leans_into_its_way()
    {
        Fight fight = new();
        fight.Player(Target, 7000);
        List<(double Lean, double Speed)> flown = [];
        fight.Until(() =>
        {
            ArcPose pose = fight.Pose;
            flown.Add((double.RadiansToDegrees(double.Hypot(pose.Pitch, pose.Roll)), double.Hypot(pose.Velocity.X, pose.Velocity.Y)));
            return false;
        }, 12, required: false);

        // It tips over to pick up speed, and by about its largest lean at most.
        Assert.InRange(flown.Max(each => each.Speed), 800, 2500);
        Assert.InRange(flown.Max(each => each.Lean), 10, 45);
        Assert.All(flown.Zip(flown.Skip(1)), pair => Assert.InRange(Math.Abs(pair.Second.Lean - pair.First.Lean), 0, 6));

        ArcPose there = fight.Pose;
        Assert.InRange(fight.DistanceTo(Target), 2000, 4300);
        Assert.InRange(there.Location.Z - Floor, 400, 900);
        Assert.InRange(Math.Abs(ArcGunnery.YawTo(there, there.Location, fight.Place(Target))), 0, 25);
    }

    [Theory]
    [InlineData("ThrusterRoot_L_01")]
    [InlineData("ThrusterRoot_R_01")]
    [InlineData("ThrusterRoot_L_02")]
    [InlineData("ThrusterRoot_R_02")]
    public void Losing_a_thruster_throws_it_off_and_it_catches_itself_and_fights_on(string bone)
    {
        Fight fight = new();
        fight.Player(Target, 3000);
        fight.Run(6);
        ArcPose before = fight.Pose;
        fight.Arcs.Break(fight.Vaporizer, bone);
        double tipped = 0;
        fight.Until(() =>
        {
            tipped = Math.Max(tipped, double.RadiansToDegrees(double.Hypot(fight.Pose.Pitch - before.Pitch, fight.Pose.Roll - before.Roll)));
            return false;
        }, 2, required: false);
        Assert.InRange(tipped, 5, 180);

        int fired = fight.Starts(null);
        double lowest = double.MaxValue;
        fight.Until(() =>
        {
            lowest = Math.Min(lowest, fight.Pose.Location.Z - Floor);
            return false;
        }, 25, required: false);
        Assert.False(fight.Arcs.IsWreck(fight.Vaporizer));
        Assert.True(lowest > 150, $"it sank to {lowest:0} cm");
        Assert.True(fight.Starts(null) > fired, "it stopped shooting");
    }

    [Fact]
    public void Destroyed_it_falls_to_a_wreck_that_comes_to_rest()
    {
        Fight fight = new();
        fight.Player(Target, 3000);
        fight.Run(5);
        Assert.True(fight.Arcs.Kill(fight.Vaporizer));
        fight.Run(15);
        Assert.True(fight.Arcs.IsWreck(fight.Vaporizer));
        Assert.True(fight.Arcs.WreckAtRest(fight.Vaporizer));
        Assert.InRange(fight.Pose.Location.Z, Floor - 50, Floor + 300);
    }

    [Theory]
    [InlineData(2500, VaporizerLasers.TrackingCapabilityId)]
    [InlineData(6000, VaporizerLasers.FocusedCapabilityId)]
    public void It_burns_the_ground_after_a_near_player_and_shoots_at_a_far_one(double distance, byte capability)
    {
        Fight fight = new(Hovers);
        fight.Player(Target, distance);
        fight.Until(() => fight.Starts(null) == 1, 25);

        // Never in the first two seconds of a fight, however good the distance.
        Assert.InRange(fight.Now, 1.9, 25);
        fight.Until(() => fight.Starts(null) >= 2, 25);
        Assert.Equal(2, fight.Starts(capability));
    }

    [Fact]
    public void Its_tracking_laser_warns_goes_after_its_target_and_burns_the_ground()
    {
        Fight fight = new(build => Only(Hovers(build), VaporizerLasers.TrackingCapabilityId));
        ArcLaser laser = Laser(VaporizerLasers.TrackingCapabilityId);
        AbilityStates states = Arcs.Vaporizer.Lasers[0].States;
        fight.Player(Target, 2500);
        fight.Until(() => fight.States().Contains(states.Idle), 20);

        (double Time, CapabilityStatePath State)[] log = [.. fight.TimedStates()];
        Assert.Equal([states.WindUp, states.Ready, states.Active, states.Success, states.Ending, states.WindDown, states.WindDown, states.Idle], log.Select(each => each.State));
        Assert.Equal(laser.WindUpSeconds, log[2].Time - log[0].Time, 0.1);
        Assert.Equal(laser.BeamSeconds, log[4].Time - log[3].Time, 0.1);

        // Two blunt damage ten times a second, for who stands still.
        Assert.InRange(fight.Hits.Sum(hit => hit.Doses), 30, 51);
        Assert.Equal(2, Assert.Single(laser.Damage).Amount);
    }

    [Fact]
    public void Its_tracking_laser_falls_behind_who_runs_and_burns_the_ground_they_ran_over()
    {
        Fight fight = new(build => Only(Hovers(build), VaporizerLasers.TrackingCapabilityId));
        AbilityStates states = Arcs.Vaporizer.Lasers[0].States;
        fight.Player(Target, 2500, -2000);
        fight.Until(() => fight.States().Contains(states.Active), 20);
        fight.Until(() =>
        {
            fight.Move(Target, new Vector3D(0, 900, 0));
            return fight.States().Contains(states.Ending);
        }, 7);
        Assert.InRange(fight.Hits.Sum(hit => hit.Doses), 0, 10);
        Assert.InRange(fight.Scorched.Count, 3, 30);
        Assert.All(fight.Scorched, spot => Assert.Equal(Floor, spot.Z, 1.0));
    }

    [Fact]
    public void Its_focused_beams_go_out_when_clients_work_them_out_to_and_push_it_back()
    {
        Fight fight = new(build => Only(Hovers(build), VaporizerLasers.FocusedCapabilityId, recoil: 200));
        fight.Player(Target, 6000);
        AbilityStates states = Arcs.Vaporizer.Lasers[1].States;
        fight.Until(() => fight.States().Contains(states.Ready), 20);
        Assert.Empty(fight.Messages.OfType<ArcActivationMessage>());
        ArcPose before = fight.Pose;
        fight.Until(() => fight.States().Contains(states.Idle), 10);

        ArcActivationMessage drawn = Assert.Single(fight.Messages.OfType<ArcActivationMessage>());
        Assert.Equal(VaporizerLasers.FocusedCapabilityId, drawn.Activation.CapabilityId);
        double[] beams = [.. fight.TimedStates().Where(each => each.State == states.Active).Select(each => each.Time)];
        Assert.InRange(beams.Length, 1, 4);
        Assert.All(beams.Zip(beams.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, 0.25 - Step, 0.35 + Step));
        Assert.Equal(beams.Length, fight.Messages.OfType<ArcTargetLocationMessage>().Count());
        Assert.Equal(beams.Length, fight.Hits.Count);
        Assert.Equal(10, Assert.Single(fight.Hits[0].Laser.Damage).Amount);

        // The player stands ahead along X: it is pushed away from them.
        Assert.True(fight.Slowest < before.Velocity.X - 100, $"it went {fight.Slowest:0} cm/s from {before.Velocity.X:0}");
    }

    [Fact]
    public void Dead_eye_takes_on_each_of_several_players_ahead_once()
    {
        Fight fight = new(Hovers);
        ArcLaserVolley volley = Laser(VaporizerLasers.DeadEyeCapabilityId).Volley!;
        fight.Player(Target, 2000);
        fight.Player(Other, 2600, 500);
        fight.Player(0x5353, 3000, -700);
        fight.Player(0x5454, -2000);
        fight.Until(() => fight.States().Contains(Arcs.Vaporizer.DeadEye!.States.WindDown), 20);

        ArcTargetEventMessage[] warnings = [.. fight.Events(CapabilityTargetEventType.Warning)];
        ArcTargetEventMessage[] shots = [.. fight.Events(CapabilityTargetEventType.Shot)];
        ulong[] order = [Target, Other, 0x5353];
        Assert.Equal(order, warnings.Select(warning => warning.Target));
        Assert.Equal(order, shots.Select(shot => shot.Target));
        Assert.All(warnings.Zip(warnings.Skip(1)), pair => Assert.Equal(volley.WarningGapSeconds, pair.Second.Time - pair.First.Time, Step + 0.001));
        Assert.Equal(volley.AimSeconds, shots[0].Time - warnings[^1].Time, Step + 0.001);
        Assert.All(shots.Zip(shots.Skip(1)), pair => Assert.Equal(volley.ShotGapSeconds, pair.Second.Time - pair.First.Time, Step + 0.001));
        ArcLaserLanding[] hits = [.. fight.Hits.Where(hit => hit.Laser.CapabilityId == VaporizerLasers.DeadEyeCapabilityId)];
        Assert.Equal(order, hits.Select(hit => hit.Target));
        Assert.All(hits, hit => Assert.Equal((1, 40.0), (hit.Doses, Assert.Single(hit.Laser.Damage).Amount)));
    }

    [Theory]
    [InlineData(900, CharacterStance.Stand, false, 90)]
    [InlineData(600, CharacterStance.Slide, false, 60)]
    [InlineData(600, CharacterStance.Stand, true, 60)]
    [InlineData(600, CharacterStance.Stand, false, 0)]
    public void Dead_eye_fires_behind_who_runs_slides_or_rolls_across_its_line_of_fire(double speed, CharacterStance stance, bool rolls, double behind)
    {
        Fight fight = new(Hovers);
        fight.Player(Target, 2000);
        fight.Player(Other, 2500);
        fight.Until(() => fight.Events(CapabilityTargetEventType.Warning).Count() == 2, 20);
        fight.Until(() =>
        {
            fight.Move(Other, new Vector3D(0, speed, 0), stance, rolls);
            return fight.Events(CapabilityTargetEventType.Shot).Count() == 2;
        }, 3);

        // The player went on by one frame since.
        ArcTargetEventMessage shot = fight.Events(CapabilityTargetEventType.Shot).Last();
        Assert.Equal(behind + (speed * Step), fight.Place(Other).Y - shot.Location!.Value.Y, 2.0);
        ulong[] hit = behind > 0 ? [Target] : [Target, Other];
        Assert.Equal(hit, fight.Hits.Where(each => each.Laser.CapabilityId == VaporizerLasers.DeadEyeCapabilityId).Select(each => each.Target));
    }

    [Fact]
    public void Dead_eye_fires_at_the_last_place_of_who_is_gone()
    {
        Fight fight = new(Hovers);
        fight.Player(Target, 2000);
        fight.Player(Other, 2500, 500);
        fight.Until(() => fight.Events(CapabilityTargetEventType.Warning).Count() == 2, 20);
        Vector3D last = fight.Place(Other);
        fight.Leave(Other);
        fight.Until(() => fight.Events(CapabilityTargetEventType.Shot).Count() == 2, 3);
        ArcTargetEventMessage shot = fight.Events(CapabilityTargetEventType.Shot).Last();
        Assert.Equal((last.X, last.Y), (shot.Location!.Value.X, shot.Location.Value.Y));
        Assert.Equal([Target], fight.Hits.Where(hit => hit.Laser.CapabilityId == VaporizerLasers.DeadEyeCapabilityId).Select(hit => hit.Target));
        fight.Until(() => fight.States().Last() == Arcs.Vaporizer.DeadEye!.States.Idle, 10);
    }

    [Fact]
    public void One_player_alone_gets_no_dead_eye()
    {
        Fight fight = new(Hovers);
        fight.Player(Target, 2000);
        fight.Player(0x5454, -2000);
        fight.Run(25);
        Assert.Equal(0, fight.Starts(VaporizerLasers.DeadEyeCapabilityId));
        Assert.True(fight.Starts(null) > 1);
    }

    [Fact]
    public void Much_damage_at_once_puts_up_its_shield_which_ends_its_laser()
    {
        Fight fight = new(Hovers);
        fight.Player(Target, 2500);
        fight.Until(() => fight.Hits.Count > 0, 20);
        Assert.False(fight.Shield.Up);
        fight.Hurt(0.09);
        fight.Run(0.2);
        Assert.Equal(new ArcShieldView(true, 20, false), fight.Shield);
        int hits = fight.Hits.Count;
        int starts = fight.Starts(null);
        Assert.Equal(Arcs.Vaporizer.Lasers[0].States.Idle, fight.States().Last());
        fight.Run(5);
        Assert.Equal((hits, starts), (fight.Hits.Count, fight.Starts(null)));

        // Seven seconds later it is down and fires again, and its time cost it seven hits.
        fight.Until(() => !fight.Shield.Up, 3);
        Assert.Equal(13, fight.Shield.Hits);
        fight.Until(() => fight.Starts(null) > starts, 10);
    }

    [Fact]
    public void A_little_damage_or_much_over_a_long_time_does_not()
    {
        Fight fight = new(Hovers);
        fight.Player(Target, 2500);
        for (int shot = 0; shot < 4; shot++)
        {
            fight.Hurt(0.05);
            fight.Run(4);
        }

        Assert.DoesNotContain(fight.Arcs.DamageEvents, entry => entry.Name == "raid_arc_shield");
        Assert.False(fight.Shield.Up);
    }

    [Fact]
    public void Each_hit_makes_it_last_longer_until_it_took_twenty_and_it_needs_time_to_come_back()
    {
        Fight fight = new(Hovers);
        fight.Player(Target, 2500);
        fight.Run(3);
        fight.Hurt(0.09);
        fight.Until(() => fight.Shield.Up, 1);
        double up = fight.Now;
        for (int hit = 0; hit < 4; hit++)
        {
            Assert.True(fight.Deflect());
        }

        Assert.Equal(new ArcShieldView(true, 16, false), fight.Shield);
        fight.Until(() => !fight.Shield.Up, 12);
        Assert.InRange(fight.Now - up, 8.9, 9.1);
        Assert.Equal(9, fight.Shield.Hits);

        // Nine are too few. One comes back every two seconds, and it waits for eight seconds.
        double down = fight.Now;
        fight.Run(7.5);
        fight.Hurt(0.09);
        fight.Until(() => fight.Shield.Up, 2);
        Assert.InRange(fight.Now - down, 8, 8.2);
        Assert.Equal(13, fight.Shield.Hits);
        for (int hit = 0; hit < 13; hit++)
        {
            Assert.True(fight.Deflect());
        }

        Assert.Equal(new ArcShieldView(false, 0, true), fight.Shield);
        Assert.False(fight.Deflect());

        // What still ends at it for a shooter who doesn't know yet hits nothing, for a moment.
        Assert.True(fight.Deflect(360));
        Assert.Equal(0, fight.Shield.Hits);
        fight.Run(0.6);
        Assert.False(fight.Deflect(360));
    }

    [Fact]
    public void A_wreck_has_no_shield_and_gets_no_hits_back()
    {
        Fight fight = new(Hovers);
        fight.Player(Target, 2500);
        fight.Run(3);
        fight.Hurt(0.09);
        fight.Until(() => fight.Shield.Up, 1);
        Assert.True(fight.Deflect());
        Assert.True(fight.Arcs.Kill(fight.Vaporizer));
        fight.Run(5);
        Assert.Equal(new ArcShieldView(false, 19, false), fight.Shield);
    }

    [Fact]
    public void Its_shield_takes_what_it_moves_over()
    {
        Fight fight = new();
        fight.Player(Target, 7000);
        fight.Run(3);
        fight.Hurt(0.09);
        Vector3D before = default;
        Vector3D after = default;
        fight.Until(() =>
        {
            (before, after) = (after, fight.Arcs.PartPlace(fight.Vaporizer, 0));
            return fight.Shield.Up && after.X - before.X is > 20 and < 200;
        }, 5);

        // Ahead of where it was, and inside of where it is.
        Vector3D met = after with { X = ((before.X + after.X) / 2) + 360 };
        Assert.Null(fight.Arcs.EntersDome(met, met with { X = met.X - 1 }));
        Assert.True(fight.Arcs.StopsThrown(met, met, fight.Now));
        Vector3D within = before with { X = before.X + 300 };
        Assert.False(fight.Arcs.StopsThrown(within, within, fight.Now));
    }

    [Fact]
    public void Something_thrown_at_it_puts_it_up_and_is_stopped_there()
    {
        Fight fight = new(Hovers);
        fight.Player(Target, 2500);
        fight.Run(2);
        Vector3D frame = fight.Arcs.PartPlace(fight.Vaporizer, 0);
        fight.Thrown.Add((frame with { X = frame.X + 1500 }, 2000));
        fight.Thrown.Add((frame with { X = frame.X + 500 }, 50));
        fight.Run(0.3);
        Assert.False(fight.Shield.Up);

        fight.Thrown.Clear();
        fight.Thrown.Add((frame with { X = frame.X + 650 }, 2000));
        fight.Run(0.1);
        Assert.Equal(new ArcShieldView(true, 20, false), fight.Shield);
        frame = fight.Arcs.PartPlace(fight.Vaporizer, 0);
        Assert.True(fight.Arcs.StopsThrown(frame with { X = frame.X + 500 }, frame with { X = frame.X + 300 }, fight.Now));
        Assert.Equal(new ArcShieldView(true, 19, false), fight.Shield);
        Assert.False(fight.Arcs.StopsThrown(frame with { X = frame.X + 200 }, frame with { X = frame.X + 100 }, fight.Now));
    }

    [Fact]
    public void A_raid_can_spawn_it_naturally_and_an_operator_by_hand()
    {
        Assert.NotNull(TestGameData.Raid.ArcPopulation.MovementOf(Arcs.Vaporizer));
        Assert.Contains(TestGameData.Raid.ArcSpawners, spawner => spawner.EnemyTypes.Contains(Arcs.Vaporizer.EnemyType));

        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        Assert.Equal(AdminRefusal.None, session.Channels.SpawnArc(Arcs.Vaporizer, out WorldArc? arc));
        for (int step = 0; step < 10; step++)
        {
            session.Service(at += 0.1);
        }

        Assert.True(session.Channels.HasArc(arc!.Index));
        Assert.Empty(session.Channels.ArcFailures);
    }

    private static ArcLaser Laser(byte capability) => TestGameData.Arc(Arcs.Vaporizer).Lasers.Single(laser => laser.CapabilityId == capability);

    // With one laser for one target, and how much its short beams push it back.
    private static ArcBuild Only(ArcBuild build, byte capability, double recoil = 0) => build.Profile.Lasers is { DeadEye: not null } lasers
        ? build with { Profile = build.Profile with { Lasers = lasers with { Choices = [.. lasers.Choices.Where(choice => choice.CapabilityId == capability)], RecoilSpeed = recoil } } }
        : build;

    // One that stays about where it is.
    private static ArcBuild Hovers(ArcBuild build) => build.Profile is { Flight: { } flight, ReactiveShield: not null }
        ? build with { Profile = build.Profile with { Movement = flight with { Engagement = flight.Engagement with { StandOffDistance = 6000, StandOffSpread = 0, MaxStrafeSpeed = flight.Engagement.MinStrafeSpeed, MaxDashSpeed = 11, MinDashSpeed = 10, RepositionSpeed = 10, TransitSpeed = 10 } } } }
        : build;

    // A Vaporizer held in combat on the first player, the raid clock advanced a frame at a time.
    private sealed class Fight
    {
        private readonly List<ArcSensedPlayer> _players = [];
        private int _frame;

        public Fight(Func<ArcBuild, ArcBuild>? change = null)
        {
            Arcs = new ArcYard { Collision = World(), Players = () => _players, LaserLanded = Hits.Add, Thrown = () => Thrown, Change = change }.Build();
            Vaporizer = Arcs.Spawn(Structs.Game.Enemies.Arcs.Vaporizer, s_vaporizer, default)!;
        }

        public WorldArcs Arcs { get; }

        public WorldArc Vaporizer { get; }

        public List<ArcLaserLanding> Hits { get; } = [];

        public List<(Vector3D Place, double Speed)> Thrown { get; } = [];

        // Every spot of ground it burned.
        public List<Vector3D> Scorched { get; } = [];

        // How slowly it ever went along X since it first was asked to.
        public double Slowest { get; private set; } = double.MaxValue;

        public double Now => _frame * Step;

        public ArcPose Pose => Arcs.Pose(Vaporizer);

        public ArcShieldView Shield => Arcs.Shield(Vaporizer)!.Value;

        public IReadOnlyList<ArcFireMessage> Messages => [.. Arcs.FireLog(Vaporizer).Since(0)];

        public void Player(ulong target, double ahead, double aside = 0)
        {
            Vector3D feet = new(s_vaporizer.X + ahead, s_vaporizer.Y + aside, Floor);
            _players.Add(new ArcSensedPlayer(target, feet, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive });
            if (target == Target)
            {
                Assert.True(Arcs.ForceAlertness(Vaporizer, new ArcForcedAlertness(ArcAiState.Combat, Target)));
            }
        }

        public Vector3D Place(ulong target) => _players.Single(player => player.Target == target).Location;

        public double DistanceTo(ulong target) => double.Hypot(Pose.Location.X - Place(target).X, Pose.Location.Y - Place(target).Y);

        // Takes a player a frame on.
        public void Move(ulong target, Vector3D velocity, CharacterStance stance = CharacterStance.Stand, bool rolls = false)
        {
            int index = _players.FindIndex(player => player.Target == target);
            Vector3D last = _players[index].Location;
            _players[index] = _players[index] with
            {
                Location = last with { X = last.X + (velocity.X * Step), Y = last.Y + (velocity.Y * Step) },
                Velocity = velocity,
                Stance = stance,
                Rolls = rolls,
            };
        }

        public void Leave(ulong target) => _players.RemoveAll(player => player.Target == target);

        public IEnumerable<(double Time, CapabilityStatePath State)> TimedStates() =>
            Messages.OfType<ArcCapabilityStatesMessage>().SelectMany(message => message.States.Select(state => (message.Time, state.State)));

        public IEnumerable<CapabilityStatePath> States() => TimedStates().Select(each => each.State);

        // How often it started an attack, or any.
        public int Starts(byte? capability) => Messages.OfType<ArcCapabilityEventMessage>()
            .Count(message => message.Event.Type == CapabilityEventType.Start && (capability is null || message.Event.CapabilityId == capability));

        public IEnumerable<ArcTargetEventMessage> Events(CapabilityTargetEventType type) => Messages.OfType<ArcTargetEventMessage>().Where(message => message.Type == type);

        // Shoots at its body until that lost a share of its health, and a shot's worth more at most.
        public void Hurt(double share)
        {
            ArcHealth health = Arcs.Health(Vaporizer)!;
            ArcDamagePart frame = health.Model.Parts[health.Model.FramePartId];
            double left = health.FrameHealth - (share * frame.MaxHealth);
            while (health.FrameHealth > left)
            {
                Arcs.Shoot(Vaporizer, frame.Bone, ArcDamageSamples.FerroI, 1000, Pose.Location, 7);
            }
        }

        // Whether its shield stops a shot from outside that ends this far from its middle.
        public bool Deflect(double off = 0)
        {
            Vector3D frame = Arcs.PartPlace(Vaporizer, 0);
            return Arcs.Deflects(frame with { X = frame.X + 2000 }, frame with { X = frame.X + off }, Vaporizer, Now);
        }

        public void Run(double seconds) => Until(() => false, seconds, required: false);

        public void Until(Func<bool> done, double seconds, bool required = true)
        {
            for (int end = _frame + (int)Math.Round(seconds / Step); _frame < end;)
            {
                _frame++;
                Arcs.Advance(Now);
                Slowest = Math.Min(Slowest, Pose.Velocity.X);
                Scorched.AddRange(Arcs.Fires.OfType<WorldScorch>().SelectMany(ground => ground.Flames).Except(Scorched));
                if (done())
                {
                    return;
                }
            }

            Assert.False(required, $"not reached within {seconds} s");
        }

        // A floor at the players' feet.
        private static CollisionWorld World()
        {
            MapCollisionBuilder builder = SyntheticMaps.Builder();
            int cell = builder.AddCell("/Game/Cell", []);
            PlacementFlags mask = CollisionChannelMask.Of(GameCollisionChannels.Minion) | CollisionChannelMask.Of(GameCollisionChannels.AiTraceProjectile)
                | CollisionChannelMask.Of(ArcWeaponDefaults.BulletTraceChannel);
            CollisionBody box = SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
            builder.AddPlacement(builder.AddBody(box), cell, SyntheticMaps.At(s_vaporizer.X, s_vaporizer.Y, Floor - 10), mask);
            return new CollisionWorld(builder.Build());
        }
    }
}
