using Ares.Common.Game.Enemies;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Vector3 = System.Numerics.Vector3;

namespace Ares.Raid.Tests.World;

/// <summary>The stomp of the Queen and the Matriarch.</summary>
public sealed class GiantStompTests
{
    private const double Tick = 1.0 / 30;

    // In front of the right front foot, where its leg reaches.
    private const double Ahead = 1900;
    private const double Aside = 700;

    // Where the leg still reaches once it has turned to its target.
    private const double NearAhead = 1700;
    private const double NearAside = 400;

    private const int FrontLeft = 0;

    [Theory]
    [InlineData("queen")]
    [InlineData("matriarch")]
    public void Its_foot_comes_down_on_its_target_and_hurts_it_once(string name)
    {
        WalkerYard yard = Yard(name);
        yard.Player(Ahead, Aside);

        // One 5 meters off takes less, one 12 meters off nothing.
        yard.Players.Add(yard.Players[0] with { Target = 11, Location = yard.Players[0].Location with { X = yard.Players[0].Location.X + 500 } });
        yard.Players.Add(yard.Players[0] with { Target = 12, Location = yard.Players[0].Location with { X = yard.Players[0].Location.X + 1200 } });
        yard.Fight();
        yard.Until(() => yard.States().Contains(States(yard).Active), 5);
        (double raised, int before, Vector3D stood) = (yard.Now, yard.Blasts.Count, yard.Pose.Location);
        yard.Until(() => Stomps(yard).Count > 0, 5);

        Assert.InRange(yard.Now - raised, 2 - (2 * Tick), 2 + (3 * Tick));
        ArcBlastLanding[] blows = [.. Stomps(yard)];
        ulong[] reached = [.. blows.Select(blow => blow.Player.Target).Order()];
        Assert.Equal([11, WalkerYard.Target], reached);
        Assert.InRange(Level(blows[0].Origin, yard.Players[0].Location), 0, 5);
        Assert.InRange(blows[0].Origin.Z - WalkerYard.FloorHeight, 45, 55);
        double near = Damage(blows.Single(blow => blow.Player.Target == WalkerYard.Target));
        double far = Damage(blows.Single(blow => blow.Player.Target == 11));
        Assert.InRange(near, 40, 50);
        Assert.InRange(far, 15, 35);

        // The foot stays there for two seconds, and what it does as a foot that treads does not come on top.
        yard.Run(1.8);
        Assert.Equal(before + 2, yard.Blasts.Count);
        Assert.Equal(1, Raised(yard));
        Assert.InRange(Level(stood, yard.Pose.Location), 0, 30);
        Assert.Contains(States(yard).Success, yard.States());
        yard.Until(() => yard.States()[^1] == States(yard).Idle, 1);

        // Nor does it on its way back.
        yard.Run(2);
        Assert.Equal(before + 2, yard.Blasts.Count);
    }

    [Theory]
    [InlineData("queen")]
    [InlineData("matriarch")]
    public void It_stomps_again_after_a_while_and_not_before(string name)
    {
        WalkerYard yard = Yard(name);
        yard.Player(NearAhead, NearAside);
        yard.Fight();
        yard.Until(() => Raised(yard) == 1, 8);
        double first = yard.Now;
        yard.Until(() => Raised(yard) == 2, 25);

        // It takes two seconds to come down, and only then the eight it waits begin.
        Assert.InRange(yard.Now - first, 2 + 8, 15);
    }

    [Fact]
    public void Its_foot_follows_a_target_that_walks_away_until_shortly_before_it_comes_down()
    {
        WalkerYard yard = Yard("matriarch");
        yard.Player(Ahead, Aside);
        yard.Fight();
        yard.Until(() => yard.States().Contains(States(yard).Active), 5);

        // Its other feet stand by then, and stay there: none of them tramples who comes near.
        yard.Run(0.2);
        Vector3D there = yard.Players[0].Location;
        Vector3D moved = there with { X = there.X - 300 };
        yard.Players[0] = yard.Players[0] with { Location = moved };
        yard.Run(1.6);
        yard.Players[0] = yard.Players[0] with { Location = there };
        yard.Until(() => Stomps(yard).Count > 0, 1);
        Assert.InRange(Level(Assert.Single(Stomps(yard)).Origin, moved), 0, 5);
    }

    [Fact]
    public void Its_foot_follows_the_target_it_has_once_it_is_up()
    {
        // It winds up for one player and turns to another before the foot goes up.
        WalkerYard yard = Yard("matriarch");
        yard.Player(Ahead, Aside);
        yard.Players.Add(yard.Players[0] with { Target = 11 });
        yard.Fight();
        yard.Until(() => yard.States().Contains(States(yard).WindUp), 5);
        Assert.True(yard.Arcs.ForceAlertness(yard.Arc, new ArcForcedAlertness(ArcAiState.Combat, 11)));
        yard.Until(() => yard.States().Contains(States(yard).Active), 5);
        yard.Run(0.2);
        Assert.Equal(11UL, yard.Arcs.Perception(yard.Arc).Target);
        Vector3D moved = yard.Players[1].Location with { X = yard.Players[1].Location.X - 300 };
        yard.Players[1] = yard.Players[1] with { Location = moved };
        yard.Until(() => Stomps(yard).Count > 0, 3);
        Assert.InRange(Level(Stomps(yard)[0].Origin, moved), 0, 5);
    }

    [Theory]
    [InlineData("queen")]
    [InlineData("matriarch")]
    public void With_the_other_front_foot_shot_off_it_never_stomps(string name)
    {
        // The target is at the right front foot, which is whole.
        WalkerYard yard = Yard(name);
        yard.Player(Ahead, Aside);
        Assert.NotNull(yard.Arcs.Break(yard.Arc, "Foot_01_L_01"));
        yard.Fight();
        yard.Run(15);
        Assert.True(yard.Arcs.Perception(yard.Arc).TargetVisible);
        Assert.Empty(yard.States());
    }

    [Fact]
    public void Its_foot_misses_who_runs_far_enough()
    {
        WalkerYard yard = Yard("matriarch");
        yard.Player(Ahead, Aside);
        yard.Fight();
        yard.Until(() => yard.States().Contains(States(yard).Active), 5);
        yard.Players[0] = yard.Players[0] with { Location = yard.Players[0].Location with { X = yard.Players[0].Location.X + 1600 } };
        yard.Run(5);

        // Its foot came down all the same, where it could reach.
        Assert.Contains(States(yard).Success, yard.States());
        Assert.Empty(Stomps(yard));
    }

    [Theory]
    [InlineData("queen")]
    [InlineData("matriarch")]
    public void It_does_not_stomp_at_a_target_its_leg_does_not_reach(string name)
    {
        WalkerYard yard = Yard(name);
        yard.Player(2800);
        yard.Fight();
        yard.Run(15);
        Assert.Empty(Stomps(yard));
        Assert.Empty(yard.States());
    }

    [Fact]
    public void It_does_not_stomp_through_a_roof_over_its_target()
    {
        WalkerYard yard = Yard("matriarch", (new Vector3D(WalkerYard.Place.X + Ahead, WalkerYard.Place.Y + Aside, WalkerYard.FloorHeight + 300), new Vector3(250, 250, 10)));
        yard.Player(Ahead, Aside);
        yard.Fight();
        yard.Run(15);
        Assert.True(yard.Arcs.Perception(yard.Arc).TargetVisible);
        Assert.Empty(yard.States());
    }

    [Fact]
    public void Stunned_it_does_not_start_and_one_on_its_way_hurts_no_one()
    {
        WalkerYard yard = Yard("matriarch");
        yard.Player(Ahead, Aside);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 5, 1));
        yard.Fight();
        yard.Run(4.9);
        Assert.Empty(yard.States());

        yard.Until(() => yard.States().Contains(States(yard).Active), 8);
        yard.Run(1);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 5, 1));
        yard.Run(4.9);
        Assert.Empty(Stomps(yard));
        Assert.Equal(States(yard).Idle, yard.States()[^1]);
    }

    [Fact]
    public void The_queen_starts_no_other_attack_during_it()
    {
        WalkerYard yard = new(Arcs.Queen, shutIn: false);
        SkipWithout(yard);
        yard.Player(NearAhead, NearAside);
        yard.Fight();
        yard.Until(() => yard.Blasts.Exists(blast => blast.Effect == ElectrifiedEffects.GiantStun.EffectClass), 30);
        yard.Run(20);

        Assert.True(Raised(yard) > 1);
        CapabilityStatePath[] starts = [States(yard).WindUp, QueenGrenades.States.Windup, QueenGrenades.States.Crowded!.Windup];
        CapabilityStatePath[] ends = [States(yard).Idle, QueenGrenades.States.Idle, QueenGrenades.States.Crowded!.Idle];
        for (int index = 1; index < yard.States().Count; index++)
        {
            if (starts.Contains(yard.States()[index]))
            {
                Assert.Contains(yard.States()[index - 1], ends);
            }
        }
    }

    [Fact]
    public void One_foot_goes_high_up_and_down_while_the_others_stand()
    {
        ArcStride stride = Stride();
        Double3[] feet = Feet(stride);
        Double3 place = feet[FrontLeft] + new Double3(200, 150, 0);
        ArcFooting ground = Assert.NotNull(stride.StompAt(FrontLeft, place));
        stride.Stomp(FrontLeft, ground, 2);
        double highest = 0;
        for (int step = 0; step < 30 * 4; step++)
        {
            // Told to walk away, it stays all the same.
            stride.Step(Tick, new ArcStrideOrder(new Double3(-9000, 3000, 0), 500, 9000, null));
            highest = Math.Max(highest, stride.FootAt(FrontLeft).Z);
            Assert.Equal(step >= 59, stride.Stands(FrontLeft));
            Assert.InRange((stride.FootAt(1) - feet[1]).Length(), 0, 1);
        }

        Assert.InRange(highest, 600, 700);
        Assert.InRange((stride.FootAt(FrontLeft) - place).Length(), 0, 1);
        Assert.InRange((stride.Location with { Z = 0 }).Length(), 0, 1);

        // It takes the foot back at its ease and stands as before.
        stride.EndStomp(FrontLeft);
        for (int step = 0; step < 30 * 8; step++)
        {
            Double3 last = stride.FootAt(FrontLeft);
            stride.Step(Tick, ArcStrideOrder.Stand());
            Assert.InRange((stride.FootAt(FrontLeft) - last).Length() / Tick, 0, 1000);
        }

        Assert.True(stride.Still);
        Assert.InRange((stride.FootAt(FrontLeft) - feet[FrontLeft]).Length(), 0, 30);
    }

    [Fact]
    public void Without_the_leg_or_too_far_away_there_is_no_place_to_stomp()
    {
        ArcStride stride = Stride();
        Double3 foot = stride.FootAt(FrontLeft);
        Assert.Null(stride.StompAt(FrontLeft, foot + new Double3(1000, 0, 0)));
        Assert.NotNull(stride.StompAt(FrontLeft, foot));
        stride.Lose(FrontLeft);
        Assert.Null(stride.StompAt(FrontLeft, foot));
    }

    private static ArcStride Stride()
    {
        ArcStride stride = new((ArcWalkingProfile)ShippedContent.Value.ArcProfiles[Arcs.Queen].Movement!, GiantShape.Walker, null);
        stride.Place(default, 0);
        return stride;
    }

    private static Double3[] Feet(ArcStride stride) => [.. Enumerable.Range(0, stride.Legs.Count).Select(stride.FootAt)];

    private static AbilityStates States(WalkerYard yard) => yard.Arc.Class.Stomp!.States;

    private static List<ArcBlastLanding> Stomps(WalkerYard yard) =>
        [.. yard.Blasts.Where(blast => blast.Effect == TestGameData.Arc(yard.Arc.Class).Stomp!.DamageEffect)];

    private static int Raised(WalkerYard yard) => yard.States().Count(state => state == States(yard).Active);

    private static double Damage(ArcBlastLanding blow)
    {
        PlayerDamagePart part = Assert.Single(blow.Player.Hit.Damage);
        Assert.Equal(ArcDamageType.Blunt, part.Type);
        return part.Amount;
    }

    private static double Level(Vector3D from, Vector3D to) => double.Hypot(to.X - from.X, to.Y - from.Y);

    // A giant whose only attack is its stomp.
    private static WalkerYard Yard(string name, params (Vector3D At, Vector3 Half)[] walls)
    {
        WalkerYard yard = new(Arcs.Find(name)!, shutIn: false, static build => build with { Profile = build.Profile with { Shooting = null, Shockwaves = [], Backup = null, Shield = null } }, walls);
        SkipWithout(yard);
        yard.Run(1);
        return yard;
    }

    private static void SkipWithout(WalkerYard yard)
    {
        string path = yard.Arc.Class.Class.Class;
        Assert.SkipUnless(TestGameData.Data.ArcExplosions.ByClass.TryGetValue(path, out ArcExplosionSet? set) && set.Explosions.Any(static explosion => explosion.Stomp is not null),
            "The game data was extracted before it had stomps");
        Assert.NotNull(TestGameData.Arc(yard.Arc.Class).Stomp);
    }
}
