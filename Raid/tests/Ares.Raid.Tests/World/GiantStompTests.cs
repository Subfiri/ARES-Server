using Ares.Common.Game.Enemies;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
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

        // Its body went along as far as the leg needs.
        Assert.InRange(Level(stood, yard.Pose.Location), 100, 600);
        Assert.InRange(Level(blows[0].Origin, yard.Pose.Location), 1450, 1800);
        Assert.Contains(States(yard).Success, yard.States());
        yard.Until(() => yard.States()[^1] == States(yard).Idle, 1);

        // Nor does it on its way back.
        yard.Run(2);
        Assert.Equal(before + 2, yard.Blasts.Count);
    }

    [Theory]
    [InlineData("queen")]
    [InlineData("matriarch")]
    public void Without_a_choice_of_its_own_it_stomps_again_after_a_while_and_not_before(string name)
    {
        WalkerYard yard = YardByProfile(name);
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
    public void Its_foot_gets_to_a_target_farther_away_and_its_body_follows(string name)
    {
        // The game has no limit of its own: it only weighs how far away its target is. The leg stretches, and the stomp pulls the body along.
        WalkerYard yard = Yard(name);
        yard.Player(2300, 500);
        yard.Fight();
        yard.Run(0.5);
        double far = Level(yard.Pose.Location, yard.Players[0].Location);
        yard.Until(() => Stomps(yard).Count > 0, 10);

        ArcBlastLanding blow = Stomps(yard)[0];
        Assert.InRange(Level(blow.Origin, yard.Players[0].Location), 0, 5);
        Assert.InRange(Damage(blow), 40, 50);
        Assert.InRange(Level(blow.Origin, yard.Pose.Location), 1450, far);
        yard.Run(1.8);
        Assert.InRange(Level(blow.Origin, yard.Pose.Location), 1450, far - 250);
    }

    [Theory]
    [InlineData("queen")]
    [InlineData("matriarch")]
    public void It_does_not_stomp_at_a_target_far_away(string name)
    {
        WalkerYard yard = Yard(name);
        yard.Player(4000);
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
        Assert.Equal(States(yard).Idle, yard.States()[^1]);

        // A foot that treads beside them may hurt them, but none came down on them.
        Assert.All(Stomps(yard), blow => Assert.True(Level(blow.Origin, yard.Players[0].Location) > 50));
    }

    [Fact]
    public void The_queen_starts_no_other_attack_during_it()
    {
        WalkerYard yard = new(Arcs.Queen, shutIn: false);
        SkipWithout(yard);
        yard.Player(NearAhead, NearAside);
        yard.Fight();

        // It stomps and uses others. None starts from when its foot is to go up until that stood for two seconds.
        (int stomps, int others, double stomped) = (0, 0, double.NegativeInfinity);
        while (yard.Now < 100)
        {
            int before = yard.Started().Count;
            yard.Run(Tick);
            foreach (byte started in yard.Started().Skip(before))
            {
                Assert.True(yard.Now - stomped > 4, $"{started} started {yard.Now - stomped:0.0} s after a stomp");
                (stomps, others, stomped) = started == QueenArc.StompCapabilityId ? (stomps + 1, others, yard.Now) : (stomps, others + 1, stomped);
            }
        }

        Assert.True(stomps > 1);
        Assert.True(others > 1);
    }

    [Fact]
    public void One_foot_goes_high_up_and_down_while_the_others_stand()
    {
        IArcStomper body = Body();
        Double3[] feet = [.. Enumerable.Range(0, body.Legs.Count).Select(body.FootAt)];
        Double3 place = feet[FrontLeft] + new Double3(200, 150, 0);
        ArcFooting ground = Assert.NotNull(body.StompAt(FrontLeft, place));
        body.Stomp(FrontLeft, ground, 2);
        double highest = 0;
        for (int step = 0; step < 30 * 4; step++)
        {
            // Told to walk away, it stays all the same.
            body.Step(Tick, new ArcStrideOrder(new Double3(-9000, 3000, 0), 500, 9000, null));
            highest = Math.Max(highest, body.FootAt(FrontLeft).Z);
            Assert.Equal(step >= 59, body.Stands(FrontLeft));
        }

        Assert.InRange(highest, 600, 700);
        Assert.InRange((body.FootAt(FrontLeft) - place).Length(), 0, 1);

        // Its body is where the leg needs it, and did not go where it was told to.
        Assert.InRange(((body.Location - place) with { Z = 0 }).Length(), 1450, 1800);
        Assert.InRange((body.Location with { Z = 0 }).Length(), 0, 600);

        // It takes the foot back at its ease and stands as before.
        body.EndStomp(FrontLeft);
        for (int step = 0; step < 30 * 8; step++)
        {
            body.Step(Tick, ArcStrideOrder.Stand());
        }

        Assert.True(body.Stands(FrontLeft));
        Assert.False(body.Stomps(FrontLeft));
        double reach = ((body.FootAt(FrontLeft) - body.Location) with { Z = 0 }).Length();
        Assert.InRange(reach - (feet[FrontLeft] with { Z = 0 }).Length(), -300, 300);
    }

    [Fact]
    public void It_stomps_however_far_a_place_is_but_not_without_the_leg()
    {
        // Its body comes nearer for it.
        IArcStomper body = Body();
        Double3 foot = body.FootAt(FrontLeft);
        foreach (Double3 place in new[] { foot, foot + new Double3(1500, 0, 0) })
        {
            Assert.InRange((Assert.NotNull(body.StompAt(FrontLeft, place)).Place - place).Length(), 0, 1);
        }

        // All that is below its knee.
        int[] gone = [.. TestGameData.Data.ArcWalkers.ByClass[Arcs.Queen.Class.Class].Gait!.Legs.Limbs[FrontLeft].Footings.SkipLast(1).SelectMany(static footing => footing.Needs)];
        body.Break(part => !gone.Contains(part));
        Assert.Null(body.StompAt(FrontLeft, foot));
    }

    // The Queen's body on level ground.
    private static IArcStomper Body()
    {
        ArcWalker walker = TestGameData.Data.ArcWalkers.ByClass[Arcs.Queen.Class.Class];
        Assert.SkipWhen(walker.Gait?.Stomp is null, "The game data was extracted before it had how giants stomp");
        IArcStomper body = Assert.IsType<IArcStomper>(ArcWalking.RigOf((ArcWalkingProfile)ShippedContent.Value.ArcProfiles[Arcs.Queen].Movement!, walker, null, null), exactMatch: false);
        body.Place(default, 0);
        return body;
    }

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

    [Theory]
    [InlineData("queen")]
    [InlineData("matriarch")]
    public void With_game_data_of_an_older_version_it_walks_and_never_stomps(string name)
    {
        WalkerYard yard = new(Arcs.Find(name)!, shutIn: false, Old);
        yard.Player(7000);
        yard.Fight();
        double far = Level(yard.Pose.Location, yard.Players[0].Location);
        yard.Run(30);
        Assert.InRange(Level(yard.Pose.Location, yard.Players[0].Location), 0, far - 1000);

        yard.Players[0] = yard.Players[0] with { Location = yard.Pose.Location with { X = yard.Pose.Location.X + Ahead, Z = yard.Players[0].Location.Z } };
        yard.Run(20);
        Assert.DoesNotContain(yard.Arc.Class.Stomp!.CapabilityId, yard.Started());
        ArcBuild build = TestGameData.Arc(yard.Arc.Class);
        Assert.True(Old(build).LacksAttacks);
        Assert.True(Old(build).LacksGait(yard.Arc.Class));
        return;

        static ArcBuild Old(ArcBuild build) => Alone(build) with { Walker = build.Walker is { } walker ? walker with { Gait = null, Moves = null } : null };
    }

    // A giant whose only attack is its stomp.
    private static WalkerYard Yard(string name, params (Vector3D At, Vector3 Half)[] walls)
    {
        WalkerYard yard = new(Arcs.Find(name)!, shutIn: false, static build => WalkerYard.OnlyUses(Alone(build), build.Stomp?.CapabilityId ?? -1), walls);
        SkipWithout(yard);
        yard.Run(1);
        return yard;
    }

    // The same one where the game data does not say how it chooses, so its profile says when it stomps.
    private static WalkerYard YardByProfile(string name)
    {
        WalkerYard yard = new(Arcs.Find(name)!, shutIn: false, static build => Alone(build) with { Walker = build.Walker is { } walker ? walker with { Moves = null } : null });
        SkipWithout(yard);
        yard.Run(1);
        return yard;
    }

    private static ArcBuild Alone(ArcBuild build) => build with { Profile = build.Profile with { Shooting = null, Shockwaves = [], Backup = null, Shield = null } };

    private static void SkipWithout(WalkerYard yard)
    {
        string path = yard.Arc.Class.Class.Class;
        Assert.SkipUnless(TestGameData.Data.ArcExplosions.ByClass.TryGetValue(path, out ArcExplosionSet? set) && set.Explosions.Any(static explosion => explosion.Stomp is not null),
            "The game data was extracted before it had stomps");
        Assert.NotNull(TestGameData.Arc(yard.Arc.Class).Stomp);
        Assert.SkipWhen(TestGameData.Data.ArcWalkers.ByClass[path].Gait?.Stomp is null, "The game data was extracted before it had how giants stomp");
    }
}
