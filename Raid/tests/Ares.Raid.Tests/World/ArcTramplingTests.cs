using System.Reflection;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>What the feet of a giant do to a player near them.</summary>
public sealed class ArcTramplingTests
{
    private const double Step = 1.0 / 30;
    private const ulong Player = 0x5151;
    private const int Leg = 0;

    // Weakens evenly up to its radius.
    private static readonly FloatCurveKey[] s_falloff = [new(0, 1, CurveInterpolation.Linear, 0, 0), new(1, 0, CurveInterpolation.Linear, 0, 0)];

    private static readonly ArcTrample s_trample = new("Stomp", new ArcAttackDamage(ArcDamageType.Blunt, 25), new BlastArea("Feet", 250, s_falloff, Occluded: false), 100,
        BlastPush.Even(250, ForceMagnitude.Heavy, ForceMagnitude.Medium), ArcTrampleDefaults.Swing);

    // One whose feet do nothing on their way.
    private static readonly ArcTrample s_landingOnly = s_trample with { Swing = s_trample.Swing with { MinimumSpeed = 1e6, FullSpeed = 2e6 } };

    [Fact]
    public void A_foot_that_comes_down_hurts_and_pushes_who_is_near_it_once()
    {
        // The player always stands a metre beside the place the foot lands on next.
        (List<(double At, ArcBlastPlayerHit Hit)> hits, int landings) = Walk(s_landingOnly, stride => stride.Footing(Leg).Place + new Double3(0, 100, 0));

        Assert.True(landings > 3, "the foot steps");
        Assert.Equal(landings, hits.Count);
        Assert.All(hits, hit => Assert.InRange(Assert.Single(hit.Hit.Hit.Damage).Amount, 5, 20));
        Assert.All(hits, hit => Assert.NotEqual(ForceMagnitude.None, hit.Hit.Push.Strength));
    }

    [Fact]
    public void Far_from_its_feet_it_does_nothing()
    {
        (List<(double At, ArcBlastPlayerHit Hit)> hits, int landings) = Walk(s_trample, stride => stride.Footing(Leg).Place + new Double3(-100, -5000, 0));

        Assert.True(landings > 3, "the foot steps");
        Assert.Empty(hits);
    }

    [Fact]
    public void A_foot_on_its_way_hits_a_player_and_then_all_feet_spare_them_for_a_while()
    {
        (List<(double At, ArcBlastPlayerHit Hit)> hits, _) = Walk(s_trample, stride => stride.FootAt(Leg) + new Double3(0, 60, -90));

        Assert.True(hits.Count > 2, "it is hit again and again");
        Assert.Contains(hits, hit => hit.Hit.Hit.Damage[0].Amount >= s_trample.Swing.LeastDamage);
        double free = double.NegativeInfinity;
        foreach ((double at, ArcBlastPlayerHit hit) in hits)
        {
            Assert.True(at >= free, "the feet spare who one of them just hit");
            if (hit.Hit.Damage[0].Amount >= s_trample.Swing.LeastDamage)
            {
                free = at + s_trample.Swing.ImmuneSeconds;
            }
        }
    }

    [Fact]
    public void The_feet_of_a_wreck_do_nothing() =>
        Assert.Empty(Walk(s_trample, stride => stride.FootAt(Leg), dead: true).Hits);

    [Theory]
    [InlineData("queen")]
    [InlineData("matriarch")]
    public void In_a_raid_its_feet_hit_the_players_it_walks_over(string name)
    {
        // It walks straight to a player far ahead, over a row of others where its front right foot treads.
        WalkerYard yard = new(Arcs.Find(name)!, shutIn: false);
        yard.Player(8000);
        for (int index = 0; index < 13; index++)
        {
            yard.Players.Add(yard.Players[0] with { Target = (ulong)(100 + index), Location = new Vector3D(WalkerYard.Place.X + 1800 + (index * 200), WalkerYard.Place.Y + 900, WalkerYard.FloorHeight) });
        }

        yard.Fight();
        yard.Until(() => yard.Blasts.Exists(blast => blast.Player.Target != WalkerYard.Target), 30);

        ArcBlastLanding landing = yard.Blasts.First(blast => blast.Player.Target != WalkerYard.Target);
        Assert.Equal(yard.Arc.Index, landing.Arc.Index);
        Assert.InRange(landing.Player.Hit.Damage[0].Amount, 1, s_trample.Swing.MostDamage);
    }

    [Fact]
    public void A_faster_foot_pushes_harder_and_hurts_more()
    {
        ArcFootSwing swing = ArcTrampleDefaults.Swing;

        Assert.Equal(ForceMagnitude.None, swing.PushAt(499));
        Assert.Equal((ForceMagnitude.Medium, 15), (swing.PushAt(500), swing.DamageOf(swing.PushAt(500))));
        Assert.Equal((ForceMagnitude.Heavy, 20), (swing.PushAt(1600), swing.DamageOf(swing.PushAt(1600))));
        Assert.Equal((ForceMagnitude.VeryHeavy, 25), (swing.PushAt(9000), swing.DamageOf(swing.PushAt(9000))));
    }

    // A giant walks for a while with a player at a place that goes by its legs. Gives the hits, and how often the foot came down.
    private static (List<(double At, ArcBlastPlayerHit Hit)> Hits, int Landings) Walk(ArcTrample trample, Func<IArcTreader, Double3> place, bool dead = false)
    {
        ArcProfile profile = ShippedContent.Value.ArcProfiles[Arcs.Queen];
        ArcWalkingProfile walk = (ArcWalkingProfile)profile.Movement!;
        ArcWalking walker = new(walk, GiantShape.Walker, new Vector3D(0, 0, walk.Height), 0, null, null, null, 1) { LowerLegs = QueenArc.Class.Feet!.LowerLegs };
        ArcTrampling feet = new(trample, profile.Trample!, (IArcTreader)walker.Stride);
        WorldArc arc = new(0, Arcs.Queen, 2, default, default);
        ArcPerception heard = new(ArcAiState.Alert, 7, null, false, new Vector3D(20000, 0, 0), 0, null, false);
        // The class of the proxy is made while the test runs: it derives from Surroundings and implements what the feet ask.
        object proxy = DispatchProxy.Create<IArcSurroundings, Surroundings>();
        IArcSurroundings world = (IArcSurroundings)proxy;
        Surroundings around = (Surroundings)proxy;
        int landings = 0;
        bool stood = true;
        for (int step = 1; step < 30 * 40; step++)
        {
            around.Now = step * Step;
            walker.Advance(around.Now, heard, false);
            around.Players = [new ArcSensedPlayer(Player, place((IArcTreader)walker.Stride).ToVector3D(), default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive }];
            feet.Update(around.Now, arc, new ArcSituation(dead, [], false, walker.Pose.Location), world);
            bool stands = walker.Stride.Stands(Leg);
            landings += stands && !stood ? 1 : 0;
            stood = stands;
        }

        return (around.Hits, landings);
    }

    /// <summary>A flat empty world with one player, which notes who is hit; a giant's feet ask it for nothing else.</summary>
    private class Surroundings : DispatchProxy
    {
        private readonly ArcBlast _blast = new(null, PlayerStartCapsule.Group);

        public IReadOnlyList<ArcSensedPlayer> Players { get; set; } = [];

        public double Now { get; set; }

        public List<(double At, ArcBlastPlayerHit Hit)> Hits { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod?.Name)
            {
                case "get_" + nameof(IArcSurroundings.Players):
                    return Players;
                case nameof(IArcSurroundings.Reach) or nameof(IArcSurroundings.WouldReach):
                    return _blast.Resolve((ArcExplosion)args![1]!, (Vector3D)args[2]!, Players, []);
                case nameof(IArcSurroundings.Hurt):
                    Hits.AddRange(((ArcBlastHits)args![3]!).Players.Select(hit => (Now, hit)));
                    return null;
                default:
                    throw new NotSupportedException(targetMethod?.Name);
            }
        }
    }
}
