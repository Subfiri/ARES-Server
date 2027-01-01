using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>The three lasers of the Queen: when she fires which, where they go and whom they hurt.</summary>
public sealed class QueenLaserTests
{
    private const double Distance = 6000;

    [Theory]
    [InlineData(QueenLasers.TrackingCapabilityId)]
    [InlineData(QueenLasers.SwipeCapabilityId)]
    [InlineData(QueenLasers.FocusedCapabilityId)]
    public void A_laser_goes_through_its_states_and_stays_in_the_one_of_success_while_its_beam_is_out(byte capability)
    {
        (WalkerYard yard, ArcLaser laser) = Yard(capability);
        AbilityStates states = Arcs.Queen.Lasers.Single(ability => ability.CapabilityId == capability).States;
        yard.Until(() => yard.States().Contains(states.WindUp), 10);
        double started = yard.Now;
        yard.Until(() => yard.States().Contains(states.Success), 10);
        Assert.InRange(yard.Now - started, laser.WindUpSeconds, laser.WindUpSeconds + 0.2);
        double beam = yard.Now;
        yard.Until(() => yard.States().Contains(states.Ending), 10);
        Assert.InRange(yard.Now - beam, ((laser.Beams - 1) * laser.BeamGapSeconds) + laser.BeamSeconds - 0.1, (laser.Beams * Math.Max(laser.BeamGapSeconds + 0.04, laser.BeamSeconds)) + 0.1);
        double ended = yard.Now;
        yard.Until(() => yard.States().Contains(states.Idle), 10);
        Assert.InRange(yard.Now - ended, laser.WindDownSeconds, laser.WindDownSeconds + 0.2);

        CapabilityStatePath[] beams = [.. Enumerable.Repeat<CapabilityStatePath[]>([states.Active, states.Success], laser.Beams).SelectMany(static pair => pair)];
        Assert.Equal([states.WindUp, states.Ready, .. beams, states.Ending, states.WindDown, states.WindDown, states.Idle], yard.States());
        Assert.Equal(yard.Numbers().Select((_, index) => (byte)index), yard.Numbers().Order());
    }

    [Fact]
    public void The_tracking_beam_reaches_a_player_who_stands_still_and_falls_behind_one_who_runs()
    {
        (WalkerYard still, ArcLaser laser) = Yard(QueenLasers.TrackingCapabilityId);
        Fire(still, laser);
        Assert.InRange(still.Lasers.Sum(hit => hit.Doses), 35, 40);
        Assert.All(still.Lasers, hit => Assert.Equal((WalkerYard.Target, 1), (hit.Target, hit.Doses)));

        // Faster than the beam follows, across its way.
        (WalkerYard running, _) = Yard(QueenLasers.TrackingCapabilityId);
        double from = double.NaN;
        running.Until(() =>
        {
            if (running.Started().Count == 0)
            {
                return false;
            }

            from = double.IsNaN(from) ? running.Now : from;
            running.Players[0] = running.Players[0] with { Location = new Vector3D(WalkerYard.Place.X + Distance, WalkerYard.Place.Y + (800 * (running.Now - from)), WalkerYard.FloorHeight) };
            return Done(running, laser);
        }, 30);
        Assert.Empty(running.Lasers);
    }

    [Fact]
    public void A_laser_aims_at_a_lure_itself_and_not_above_it()
    {
        (WalkerYard yard, ArcLaser laser) = Yard(QueenLasers.FocusedCapabilityId);
        Vector3D place = yard.Players[0].Location with { Z = WalkerYard.FloorHeight + 10 };
        yard.Players.Clear();
        yard.Lures.Add(new ArcLure(WalkerYard.Target, place, 2 * Distance));
        yard.Until(() => yard.Started().Contains((byte)laser.CapabilityId), 20);
        yard.Run(0.2);
        Assert.Equal(place, yard.Arcs.TurretAim(yard.Arc).Guns.Single(aim => aim.PartId == laser.PartIds[0]).AimPoint);
    }

    [Fact]
    public void The_swipe_goes_from_before_the_player_over_where_they_were_when_it_started()
    {
        (WalkerYard yard, ArcLaser laser) = Yard(QueenLasers.SwipeCapabilityId);
        AbilityStates states = States(laser);
        List<double> places = [];
        yard.Until(() =>
        {
            // They step aside as it starts, which it does not follow.
            if (!yard.States().Contains(states.Active))
            {
                return false;
            }

            yard.Players[0] = yard.Players[0] with { Location = yard.Players[0].Location with { Y = WalkerYard.Place.Y + 1000 } };
            places.Add(yard.Arcs.TurretAim(yard.Arc).Guns.Single(aim => aim.PartId == laser.PartIds[0]).AimPoint.X - WalkerYard.Place.X - Distance);
            return yard.States().Contains(states.Ending);
        }, 30);
        Assert.Empty(yard.Lasers);
        Assert.InRange(places[0], -1100, -900);
        Assert.InRange(places[^1], 700, 900);
        Assert.Equal(places.Order(), places);
    }

    [Fact]
    public void The_swipe_hurts_who_stays()
    {
        (WalkerYard yard, ArcLaser laser) = Yard(QueenLasers.SwipeCapabilityId);
        Fire(yard, laser);
        Assert.InRange(yard.Lasers.Sum(hit => hit.Doses), 1, 10);
    }

    [Fact]
    public void Each_focused_beam_goes_where_clients_are_told_and_hurts_once()
    {
        (WalkerYard yard, ArcLaser laser) = Yard(QueenLasers.FocusedCapabilityId, static profile => profile with { SpreadDegrees = 0 });
        List<ArcFireMessage> log = [];
        long read = 0;
        yard.Until(() =>
        {
            ArcFireLog told = yard.Arcs.FireLog(yard.Arc);
            log.AddRange(told.Since(read));
            read = told.End;
            return Done(yard, laser);
        }, 30);
        Assert.Equal(laser.Beams, yard.Lasers.Count);
        Assert.All(yard.Lasers, hit => Assert.Equal(1, hit.Doses));

        // Each place is told before the beam goes out.
        AbilityStates states = States(laser);
        ArcFireMessage[] told = [.. log.Where(message => message is ArcTargetLocationMessage || (message is ArcCapabilityStatesMessage changed && changed.States[0].State == states.Active))];
        Assert.Equal(2 * laser.Beams, told.Length);
        Assert.All(told.Chunk(2), pair => Assert.IsType<ArcTargetLocationMessage>(pair[0]));
        Assert.All(told.OfType<ArcTargetLocationMessage>(), place => Assert.Equal(QueenLasers.FocusedCapabilityId, place.CapabilityId));
    }

    [Fact]
    public void She_starts_none_without_a_clear_line_and_hits_the_player_where_the_beam_enters()
    {
        (WalkerYard yard, ArcLaser laser) = Yard(QueenLasers.TrackingCapabilityId, null, (new Vector3D(WalkerYard.Place.X + 4000, WalkerYard.Place.Y, WalkerYard.FloorHeight + 1500), new Vector3(20, 6000, 1500)));
        yard.Run(10);
        Assert.DoesNotContain((byte)laser.CapabilityId, yard.Started());
        Assert.Empty(yard.Lasers);

        (WalkerYard open, _) = Yard(QueenLasers.TrackingCapabilityId);
        open.Until(() => open.Lasers.Count > 0, 20);
        Assert.All(open.Lasers, hit => Assert.InRange(hit.Impact.X, WalkerYard.Place.X + Distance - 200, WalkerYard.Place.X + Distance));
    }

    [Fact]
    public void She_takes_turns_with_her_lasers_and_her_grenades()
    {
        WalkerYard yard = new(Arcs.Queen, shutIn: false, static build => Calm(build, null));
        SkipWithout(build: TestGameData.Arc(Arcs.Queen));
        yard.Run(1);
        yard.Player(8000);
        yard.Fight();
        yard.Run(45);
        Assert.Equal([QueenGrenades.CapabilityId, .. QueenLasers.All.Select(static laser => laser.CapabilityId)], yard.Started().Take(4).Order().ToArray().OrderBy(static id => id != QueenGrenades.CapabilityId));
    }

    [Fact]
    public void Her_core_opens_for_a_laser_for_three_seconds()
    {
        (WalkerYard yard, ArcLaser laser) = Yard(QueenLasers.TrackingCapabilityId);
        ArcAnimationSet set = Arcs.Queen.Animations!;
        yard.Until(() => Cover() == ArcAnimationPlayMode.Forward, 10);
        Assert.Equal([laser.CapabilityId], yard.Started().Select(static id => (int)id));
        double opened = yard.Now;
        yard.Until(() => Cover() == ArcAnimationPlayMode.Backward, 10);
        Assert.InRange(yard.Now - opened, 2.9, 3.1);
        return;

        ArcAnimationPlayMode Cover() => ArcAnimations.Read(yard.Arcs.State(yard.Arc)[set.Slot].Value).Animations[set.CoreCover!.Animation].PlayMode;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_laser_ends_when_she_is_stunned_or_staggers(bool stunned)
    {
        (WalkerYard yard, ArcLaser laser) = Yard(QueenLasers.TrackingCapabilityId);
        AbilityStates states = States(laser);
        yard.Until(() => yard.Lasers.Count > 0, 20);
        Assert.True(stunned ? yard.Arcs.Stun(yard.Arc, yard.Now + 5, 1) : yard.Arcs.Break(yard.Arc, "LowerLeg_01_L_01") is not null);
        yard.Run(0.1);
        Assert.Equal([states.WindDown, states.Idle], yard.States().TakeLast(2));
        int hits = yard.Lasers.Count;
        yard.Run(3);
        Assert.Equal(hits, yard.Lasers.Count);
    }

    [Fact]
    public void A_beam_that_touches_nobody_yet_hurts_nobody_after_one_that_ended_on_a_player()
    {
        ArcBuild queen = TestGameData.Arc(Arcs.Queen);
        SkipWithout(queen);
        ArcLaserBeam beam = new(queen.Lasers[0], new ArcTargetBody(90, 35, 90));
        ArcSensedPlayer[] players = [new(WalkerYard.Target, new Vector3D(5000, 0, 0), default, default, false, default, null)];
        Double3 muzzle = new(0, 0, 90);
        beam.Start();
        Assert.Equal(1, beam.Advance(1, muzzle, new Double3(5000, 0, 90), players, null).Doses);
        beam.Start();
        Assert.Equal((0UL, 0), (beam.Advance(60, muzzle, new Double3(0, 5000, 90), players, null) is var touch ? touch.Target : 0, touch.Doses));
    }

    [Fact]
    public void The_swipe_goes_over_the_ground_under_a_roof()
    {
        // A roof three metres up over the player, whom she sees from the side.
        (WalkerYard yard, ArcLaser laser) = Yard(QueenLasers.SwipeCapabilityId, null,
            (new Vector3D(WalkerYard.Place.X + Distance, WalkerYard.Place.Y, WalkerYard.FloorHeight + 320), new Vector3(200, 200, 20)));
        List<double> heights = [];
        yard.Until(() =>
        {
            if (yard.States().Contains(States(laser).Active) && !yard.States().Contains(States(laser).Ending))
            {
                heights.Add(yard.Arcs.TurretAim(yard.Arc).Guns[^1].AimPoint.Z);
            }

            return Done(yard, laser);
        }, 30);
        Assert.NotEmpty(heights);
        Assert.All(heights, height => Assert.InRange(height, WalkerYard.FloorHeight - 1, WalkerYard.FloorHeight + 1));
    }

    [Fact]
    public void An_operator_who_holds_her_idle_ends_it()
    {
        (WalkerYard yard, ArcLaser laser) = Yard(QueenLasers.TrackingCapabilityId);
        yard.Until(() => yard.States().Contains(States(laser).WindUp), 20);
        Assert.True(yard.Arcs.ForceAlertness(yard.Arc, new ArcForcedAlertness(ArcAiState.Idle, 0)));
        yard.Run(5);
        Assert.Empty(yard.Lasers);
        Assert.Contains(States(laser).Idle, yard.States());
    }

    private static AbilityStates States(ArcLaser laser) => Arcs.Queen.Lasers.Single(ability => ability.CapabilityId == laser.CapabilityId).States;

    private static bool Done(WalkerYard yard, ArcLaser laser) => yard.States().Contains(States(laser).Idle);

    private static void Fire(WalkerYard yard, ArcLaser laser) => yard.Until(() => Done(yard, laser), 30);

    [Fact]
    public void A_beam_scorches_the_ground_it_goes_over_for_five_seconds()
    {
        (WalkerYard yard, ArcLaser laser) = Yard(QueenLasers.SwipeCapabilityId);
        yard.Until(() => yard.Arcs.Fires.Count > 0, 20);
        WorldScorch ground = Assert.IsType<WorldScorch>(Assert.Single(yard.Arcs.Fires));
        yard.Until(() => yard.States().Contains(States(laser).WindDown), 10);
        double over = yard.Now;

        // None behind the player while the beam ends at them.
        Assert.InRange(ground.Flames.Count, 3, 6);
        Assert.All(ground.Flames, flame => Assert.InRange(flame.Z, WalkerYard.FloorHeight - 1, WalkerYard.FloorHeight + 1));
        Assert.All(ground.Flames.Zip(ground.Flames.Skip(1)).SkipLast(1), pair => Assert.True(ArcRoutes.Distance(pair.First, pair.Second) > laser.Scorch!.Radius));
        yard.Until(() => !yard.Arcs.Fires.Contains(ground), 10);
        Assert.InRange(yard.Now - over, 2, laser.Scorch!.Seconds + 0.1);
    }

    [Fact]
    public void The_ground_cools_down_when_she_dies_in_the_middle_of_a_beam()
    {
        (WalkerYard yard, _) = Yard(QueenLasers.SwipeCapabilityId);
        yard.Until(() => yard.Arcs.Fires.Count > 0, 20);
        Assert.NotNull(yard.Arcs.Break(yard.Arc, TestGameData.Raid.Data.ArcDamage.ByClass[Arcs.Queen.Class.Class].Parts[QueenArc.FramePartId].Bone));
        yard.Run(6);
        Assert.Empty(yard.Arcs.Fires);
    }

    // The Queen with one laser and nothing else, fighting a player ahead of her.
    private static (WalkerYard Yard, ArcLaser Laser) Yard(byte capability, Func<ArcLaserProfile, ArcLaserProfile>? change = null, params (Vector3D At, Vector3 Half)[] walls)
    {
        ArcBuild queen = TestGameData.Arc(Arcs.Queen);
        SkipWithout(queen);
        WalkerYard yard = new(Arcs.Queen, shutIn: false, build => WalkerYard.OnlyUses(WithoutGrenades(Calm(build, capability, change)), capability), walls);
        yard.Run(1);
        yard.Player(Distance);
        yard.Fight();
        return (yard, queen.Lasers.Single(laser => laser.CapabilityId == capability));
    }

    // Without her stomp, her shockwave and her maneuvers, and with one laser if only that is wanted.
    private static ArcBuild Calm(ArcBuild build, byte? capability, Func<ArcLaserProfile, ArcLaserProfile>? change = null)
    {
        // The yard asks this of every ARC, and only she has any.
        if (build.Profile.Lasers is not { } lasers)
        {
            return build;
        }

        lasers = lasers with { Choices = [.. lasers.Choices.Where(choice => capability is null || choice.CapabilityId == capability)] };
        ArcBuild still = WalkerYard.StaysThere(build);
        return still with { Profile = still.Profile with { Stomp = null, Shockwaves = [], Lasers = change?.Invoke(lasers) ?? lasers } };
    }

    // Its lasers never wait for grenades it would rather fire.
    private static ArcBuild WithoutGrenades(ArcBuild build) => build.Profile.Lasers is { } lasers
        ? build with { Profile = build.Profile with { Lasers = lasers with { Grenades = [new ArcAttackScore(0, 0)] } } }
        : build;

    private static void SkipWithout(ArcBuild build) => Assert.SkipWhen(build.Lasers.Count == 0, "The game data was extracted before it had lasers");
}
