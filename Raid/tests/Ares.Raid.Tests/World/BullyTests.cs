using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Structs.Core;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>A Bully on a floor among scripted players, through the raid's ARCs.</summary>
public sealed class BullyTests
{
    [Fact]
    public void It_runs_up_to_a_player_who_is_too_far_away_to_fire_at()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(18000);
        yard.Fight();
        yard.Run(2);
        double from = yard.Pose.Location.X;
        yard.Run(1);
        double ran = yard.Pose.Location.X - from;
        Assert.InRange(ran, 1300, 1750);
        yard.Until(() => Shells(yard) == 1, 10);
        Assert.InRange(yard.Distance(18000), 2500, 12200);
    }

    [Fact]
    public void Its_feet_stay_where_its_legs_reach_while_it_runs()
    {
        ArcBuild build = Built();
        ArcStride stride = new((ArcWalkingProfile)build.Profile.Movement!, build.Walker!, null);
        stride.Place(default, 0);
        double worst = 0;
        for (int step = 0; step < 300; step++)
        {
            double speed = step < 150 ? 350 : 1700;
            stride.Step(ArcWalking.StepSeconds, new ArcStrideOrder(stride.Ground + new Double3(1000, 0, 0), speed, 100000, null));
            for (int leg = 0; leg < stride.Legs.Count; leg++)
            {
                worst = Math.Max(worst, stride.Stands(leg) ? stride.Misses(leg) : 0);
            }
        }

        Assert.InRange(stride.Velocity.X, 1600, 1750);
        Assert.InRange(worst, 0, 20);
    }

    [Fact]
    public void Its_head_sits_at_the_end_of_its_neck()
    {
        ArcBuild build = Built();
        ArcHead head = new(((ArcWalkingProfile)build.Profile.Movement!).Head!, build.Walker!, 90);
        Double3 place = head.Place(default, Quaternion.Identity).Location;
        Assert.InRange(place.X, 2, 3);
        Assert.InRange(place.Y, -0.5, 0.5);
        Assert.InRange(place.Z, 32.5, 33.5);

        // What the head carries turns with it: a quarter turn puts what was ahead of the head on its right.
        (Double3 whole, Quaternion turned) = head.Carried(default, Quaternion.Identity);
        Double3 muzzle = whole + ArcHoverMath.Rotate(turned, place + new Double3(100, 0, 0));
        Assert.InRange(muzzle.X - place.X, -1, 1);
        Assert.InRange(muzzle.Y - place.Y, 99, 101);
    }

    [Fact]
    public void Its_shell_bursts_into_grenades_that_go_off_around_the_player()
    {
        WalkerYard yard = new(Arcs.Bully, shutIn: false, WalkerYard.NeverCharges);
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Until(() => Shells(yard) == 1, 10);
        double first = yard.Now;
        yard.Until(() => yard.Arcs.Missiles.Count(missile => missile.EndedAt is null) >= 8, 6);
        yard.Until(() => yard.Blasts.Count > 0, 8);
        Assert.Equal(WalkerYard.Target, yard.Blasts[0].Player.Target);

        // A second and a half of wind-up, and six seconds between shells.
        yard.Until(() => Shells(yard) == 2, 15);
        Assert.InRange(yard.Now - first, 7, 9);
    }

    [Fact]
    public void It_lobs_nothing_at_someone_who_is_too_near()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(2000);
        yard.Fight();
        yard.Run(10);
        Assert.Equal(0, Shells(yard));
    }

    [Fact]
    public void Its_shotgun_hits_a_player_near_it_with_a_few_of_its_pellets()
    {
        WalkerYard yard = Shooting(1500);
        yard.Until(() => Shots(yard) == 1, 10);
        yard.Run(1.5);

        // Two or three by the distance, and one more at most; some of the rest may still fly into them by chance.
        Assert.InRange(yard.Bullets.Count, 2, 5);
        Assert.All(yard.Bullets, hit => Assert.Equal((WalkerYard.Target, 15.0), (hit.Target, hit.Weapon.Damage.Amount)));
        Assert.Equal(0, Shells(yard));

        // It fires again once it has cooled down, for as long as they stay.
        yard.Until(() => Shots(yard) == 3, 10);
    }

    [Theory]
    [InlineData(3400)]
    [InlineData(6000)]
    public void Its_shotgun_leaves_a_player_farther_away_to_the_launcher(double ahead)
    {
        WalkerYard yard = Shooting(ahead);
        yard.Until(() => Shells(yard) == 1, 10);
        Assert.Equal(0, Shots(yard));
    }

    [Fact]
    public void Its_shotgun_does_not_reach_a_player_behind_a_wall()
    {
        WalkerYard yard = new(Arcs.Bully, shutIn: false, WalkerYard.StaysThere, (WalkerYard.Place with { X = WalkerYard.Place.X + 1000 }, new System.Numerics.Vector3(50, 2000, 1000)));
        yard.Run(1);
        yard.Player(1500);
        yard.Fight();
        yard.Run(8);
        Assert.Empty(yard.Bullets);
    }

    [Fact]
    public void It_gets_ready_when_it_starts_to_fight_and_calms_down_afterwards()
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        Assert.Equal(BullyArc.AnimationCount, yard.Animations.Count);
        Assert.All(yard.Animations, animation => Assert.Equal(ArcAnimationPlayMode.Stopped, animation.PlayMode));
        yard.Fight();
        yard.Run(0.1);
        Assert.Equal(ArcAnimationPlayMode.Forward, yard.Animations[BullyArc.AlertedAnimation + 1].PlayMode);
        Assert.Equal(ArcAnimationPlayMode.Stopped, yard.Animations[BullyArc.CalmedAnimation + 1].PlayMode);
        Assert.True(yard.Arcs.ForceAlertness(yard.Arc, new ArcForcedAlertness(ArcAiState.Idle, 0)));
        yard.Run(0.1);
        Assert.Equal((ArcAnimationPlayMode.Stopped, ArcAnimationPlayMode.Forward),
            (yard.Animations[BullyArc.CalmedAnimation].PlayMode, yard.Animations[BullyArc.CalmedAnimation + 1].PlayMode));
    }

    [Fact]
    public void It_raises_its_launcher_to_fire_and_lowers_it_afterwards()
    {
        WalkerYard yard = Shooting(6000);
        yard.Until(() => yard.States().Contains(BullyLauncher.States.Windup), 10);
        yard.Run(0.1);
        ArcAnimation raised = yard.Animations[BullyArc.RaiseLauncherAnimation];
        Assert.Equal((ArcAnimationPlayMode.Forward, ArcAnimationPlayMode.Stopped), (raised.PlayMode, yard.Animations[BullyArc.LowerLauncherAnimation].PlayMode));
        Assert.InRange(raised.StartTime, yard.Now - 0.4, yard.Now + 0.1);
        yard.Until(() => yard.States().Contains(BullyLauncher.States.Cooldown), 5);
        yard.Run(0.1);
        Assert.Equal(ArcAnimationPlayMode.Forward, yard.Animations[BullyArc.LowerLauncherAnimation].PlayMode);
        Assert.Equal(ArcAnimationPlayMode.Stopped, yard.Animations[BullyArc.OpenHeadAnimation].PlayMode);
    }

    [Fact]
    public void Its_head_opens_for_its_shotgun_and_closes_once_it_has_fired()
    {
        WalkerYard yard = Shooting(1500);
        yard.Until(() => yard.Animations[BullyArc.OpenHeadAnimation].PlayMode == ArcAnimationPlayMode.Forward, 10);
        Assert.Equal(0, Shots(yard));
        yard.Until(() => yard.Animations[BullyArc.OpenHeadAnimation].PlayMode == ArcAnimationPlayMode.Backward, 5);
        Assert.Equal(1, Shots(yard));
    }

    [Fact]
    public void It_charges_through_a_player_and_burns_and_hits_them_on_the_way()
    {
        WalkerYard yard = Charging();
        yard.Run(1);
        yard.Player(5000);
        yard.Fight();
        yard.Until(() => Charges(yard) == 1, 5);

        // It stood still to wind up, and nobody near it burned yet.
        Assert.InRange(yard.Distance(0), 0, 700);
        Assert.Empty(yard.Burns);
        double started = yard.Now;
        yard.Until(() => yard.Burns.Count > 0, 10);
        Assert.InRange(yard.Distance(5000), 420, 525);
        Assert.Equal((WalkerYard.Target, BurningEffects.BullyCharge.Definition.EffectClass), (yard.Burns[0].Target, yard.Burns[0].Effect));

        // Twenty metres past them, or a little less for a leg or a body it stops at; it is over before its ten seconds are.
        yard.Until(() => Ends(yard) == 1, 12);
        Assert.InRange(yard.Now - started, 3, 10);
        Assert.InRange(yard.Pose.Location.X - WalkerYard.Place.X, 6500, 7800);
        Assert.Contains(yard.Bumps, bump => bump.Target == WalkerYard.Target && bump.Hit.Damage[0].Amount > 5 && bump.Push.Strength is ForceMagnitude.Heavy or ForceMagnitude.VeryHeavy);
    }

    [Fact]
    public void It_lobs_nothing_while_it_charges()
    {
        WalkerYard yard = Charging();
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Until(() => yard.States().Contains(Arcs.Bully.Ram!.States.WindUp), 5);
        int before = Launches(yard);
        yard.Until(() => Ends(yard) == 1, 15);
        Assert.Equal(before, Launches(yard));
        return;

        static int Launches(WalkerYard yard) => yard.States().Count(state => state == BullyLauncher.States.Windup);
    }

    [Fact]
    public void Its_charge_does_not_burn_a_player_behind_a_wall()
    {
        Assert.SkipWhen(TestGameData.Arc(Arcs.Bully).Ram is null, "The game data was extracted before it had the Bully's charge");
        const ulong Shielded = WalkerYard.Target + 1;
        const ulong Exposed = WalkerYard.Target + 2;
        Vector3D place = WalkerYard.Place;
        WalkerYard yard = new(Arcs.Bully, shutIn: false, (new Vector3D(place.X + 3500, place.Y + 400, place.Z), new System.Numerics.Vector3(200, 10, 1000)));
        yard.Run(1);
        yard.Player(5000);
        yard.Players.Add(yard.Players[0] with { Target = Shielded, Location = new Vector3D(place.X + 3500, place.Y + 450, WalkerYard.FloorHeight) });
        yard.Players.Add(yard.Players[0] with { Target = Exposed, Location = new Vector3D(place.X + 3500, place.Y - 450, WalkerYard.FloorHeight) });
        yard.Fight();
        yard.Until(() => Ends(yard) == 1, 20);
        Assert.Contains(yard.Burns, burn => burn.Target == Exposed);
        Assert.DoesNotContain(yard.Burns, burn => burn.Target == Shielded);
    }

    [Fact]
    public void It_shoots_until_it_may_charge_again()
    {
        WalkerYard yard = Charging();
        yard.Run(1);
        yard.Player(6000);
        yard.Fight();
        yard.Until(() => Ends(yard) == 1, 20);
        double over = yard.Now;
        yard.Until(() => Charges(yard) == 2, 40);
        double rest = TestGameData.Arc(Arcs.Bully).Profile.Ram!.RestSeconds;
        Assert.True(yard.Now - over >= rest, $"it charged again after {yard.Now - over} s");
        Assert.NotEqual(0, Shells(yard) + Shots(yard));
    }

    [Theory]
    [InlineData(700)]
    [InlineData(9500)]
    public void It_does_not_charge_at_someone_too_near_or_too_far_away(double ahead)
    {
        WalkerYard yard = Charging();
        yard.Run(1);
        yard.Player(ahead);
        yard.Fight();
        yard.Run(0.5);
        Assert.DoesNotContain(Arcs.Bully.Ram!.States.WindUp, yard.States());
    }

    [Fact]
    public void Someone_near_its_charge_burns_and_no_one_else()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        Vector3D place = new(0, 0, 300);
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Comet, place, default)!;
        ArcBurnLanding near = new(arc, session.Player.AiTarget, BurningEffects.BullyCharge.Definition.EffectClass, place, default);

        session.Raid.ApplyArcBurn(near with { Target = 0xdead });
        session.Raid.ApplyArcBurn(near with { Effect = "/Game/GE_None.GE_None_C" });
        Assert.False(session.Member.Burning.IsBurning);
        session.Raid.ApplyArcBurn(near);
        Assert.Equal(BurningEffects.BullyCharge, Assert.Single(session.Member.Burning.Burns).Effect);
        double before = session.Member.Vitals.Health + session.Member.Vitals.Shield.Health;
        session.Service(at + 1);
        Assert.True(session.Member.Vitals.Health + session.Member.Vitals.Shield.Health < before);
    }

    [Fact]
    public void A_raid_lets_its_charge_burn_and_hit_a_player()
    {
        Assert.SkipWhen(TestGameData.Arc(Arcs.Bully).Ram is null, "The game data was extracted before it had the Bully's charge");
        // Every raid of the same map starts the player at the same place.
        Vector3D start = new ScriptedPlayer(gameData: OnFlatGround(default)).Member.Spawn.Location;
        RaidGameData data = OnFlatGround(start);

        // From some distances its legs pass on both sides of someone right in its way: then it only burns them.
        (Push pushed, double lost) = (Push.None, 0);
        for (double ahead = 4000; ahead < 6000 && pushed.Strength == ForceMagnitude.None; ahead += 200)
        {
            (pushed, lost) = ChargeInRaid(data, start, ahead);
        }

        Assert.InRange(pushed.Strength, ForceMagnitude.Heavy, ForceMagnitude.VeryHeavy);
        Assert.True(lost > 5, $"it lost {lost}");
    }

    // Lets a Bully charge at the player of a new raid, whom it has to burn: how it pushed them, and what they lost at that moment.
    private static (Push Pushed, double Lost) ChargeInRaid(RaidGameData data, Vector3D start, double ahead)
    {
        ScriptedPlayer session = new(gameData: data);
        Assert.Equal(start, session.Member.Spawn.Location);
        session.Possess();
        double now = 100;
        for (uint frame = 30; frame < 45; frame += 3, now += 0.1)
        {
            session.Input(frame, frame + 3, position: start);
            session.Service(now);
        }

        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Bully, new Vector3D(start.X + ahead, start.Y, start.Z + 300), default)!;
        Assert.True(session.Raid.Arcs.ForceAlertness(arc, new ArcForcedAlertness(ArcAiState.Combat, session.Player.AiTarget)));
        (bool burned, Push pushed, double lost) = (false, Push.None, 0);
        for (double end = now + 12; now < end && pushed.Strength == ForceMagnitude.None; now += 1.0 / 30)
        {
            double before = Left();
            session.Now = now;
            session.Raid.Tick(now);
            burned |= session.Member.Burning.IsBurning;
            (pushed, lost) = (session.Member.TakePush(), before - Left());
        }

        Assert.True(burned, $"from {ahead} the Bully came to {session.Raid.Arcs.Pose(arc).Location}, the player is at {start}");
        return (pushed, lost);

        double Left() => session.Member.Vitals.Health + session.Member.Vitals.Shield.Health;
    }

    // The raid rules of a map with the Dam's first places and nothing but level ground around a place for a Bully.
    private static RaidGameData OnFlatGround(Vector3D place)
    {
        MapData dam = TestGameData.Dam;
        (float x, float y, float z) = ((float)place.X, (float)place.Y, (float)place.Z);
        const float Half = 200000;
        return new RaidGameData(TestGameData.Data, new SyntheticGameData().WithMap(content => content with
        {
            World = dam.World,
            GameMode = dam.GameMode,
            DataLayers = dam.DataLayers,
            PlayerStarts = dam.PlayerStarts,
            PlayableAreas = dam.PlayableAreas,
            Rounds = dam.Rounds,
            LightingScenarios = dam.LightingScenarios,
            RoundLightingGroups = [.. dam.RoundLightingGroups.Select(group => new RoundLightingGroup(group.Key, group.Value))],
            ExtractionHatch = dam.ExtractionHatch,
            LootSocketMeshes = [],
            LootSockets = [],
            LooseItemSockets = [],
            PlacedLoot = [],
            Ladders = [],
            GroundNavigation = new MapGroundNavigation(GameBuild.GameDataBuildId, dam.WorldName,
                [SyntheticGround.Build([SyntheticGround.Rectangle(x - Half, y - Half, x + Half, y + Half, z)], agent: Arcs.Bully.GroundAgent!)]),
        }).Build().Maps[0], ShippedContent.Value);
    }

    private static WalkerYard Charging()
    {
        Assert.SkipWhen(TestGameData.Arc(Arcs.Bully).Ram is null, "The game data was extracted before it had the Bully's charge");
        return new WalkerYard(Arcs.Bully, shutIn: false);
    }

    private static int Charges(WalkerYard yard) => yard.States().Count(state => state == Arcs.Bully.Ram!.States.Active);

    private static int Ends(WalkerYard yard) => yard.States().Count(state => state == Arcs.Bully.Ram!.States.WindDown);

    private static WalkerYard Shooting(double ahead)
    {
        WalkerYard yard = Yard();
        yard.Run(1);
        yard.Player(ahead);
        yard.Fight();
        return yard;
    }

    private static int Shots(WalkerYard yard) => yard.States().Count(state => state == Arcs.Bully.Shotgun!.States.Active);

    private static int Shells(WalkerYard yard) => yard.States().Count(state => state == BullyLauncher.States.Shot);

    private static ArcBuild Built()
    {
        Assert.SkipWhen(TestGameData.Arc(Arcs.Bully).Walker is null, "The game data was extracted before it had the Bully");
        return TestGameData.Arc(Arcs.Bully);
    }

    // One that only shoots, unless it is about its charge.
    private static WalkerYard Yard() => new(Arcs.Bully, shutIn: false, WalkerYard.StaysThere);
}
