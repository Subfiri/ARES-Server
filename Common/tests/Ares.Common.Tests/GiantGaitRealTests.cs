using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Tests;

/// <summary>Real-data tier: how the giants walk and choose what they do, as the extractor reads it.</summary>
public sealed class GiantGaitRealTests
{
    public static TheoryData<string> Giants => [nameof(Arcs.Queen), nameof(Arcs.Matriarch)];

    [RealDataTheory]
    [MemberData(nameof(Giants))]
    public void A_giant_walks_on_six_legs_in_groups_that_take_turns(string name)
    {
        ArcGait gait = Walker(name).Gait!;
        Assert.Equal(6, gait.Legs.Limbs.Count);
        Assert.NotEmpty(gait.Groups);
        Assert.InRange(gait.Heights.Least, 1, gait.Heights.Most);
        Assert.InRange(gait.Heights.Most, gait.Heights.Least, gait.Heights.Reach);
        Assert.True(gait.Speeds.VerySlow < gait.Speeds.VeryFast);
        Assert.All(gait.Legs.Limbs, static limb => Assert.NotEmpty(limb.Footings));
    }

    [RealDataTheory]
    [MemberData(nameof(Giants))]
    public void Its_stomp_brings_the_foot_down_at_the_end_of_its_time(string name)
    {
        ArcGaitStomp stomp = Walker(name).Gait!.Stomp!;
        Assert.Equal(0, FloatCurve.Evaluate(stomp.Along, 0, -1), 2);
        Assert.Equal(1, FloatCurve.Evaluate(stomp.Along, 1, -1), 2);
        Assert.InRange(FloatCurve.Evaluate(stomp.Height, 1, -1), -1, 1);
        Assert.InRange(stomp.Height.Max(static key => key.Value), 500, 800);

        // It stands higher for that than it walks, as far off as its leg is long.
        Assert.InRange(stomp.Body.Move.Z.Max(static key => key.Value), 1000, 1400);
        Assert.InRange(FloatCurve.Evaluate(stomp.Distance, 1, 0), 1500, 1800);
    }

    [RealDataTheory]
    [MemberData(nameof(Giants))]
    public void A_giant_chooses_between_attacks_it_has_and_places_to_go(string name)
    {
        ArcWalker walker = Walker(name);
        ArcMoves moves = walker.Moves!;
        int stomp = RealGameData.Data.ArcExplosions.ByClass[walker.ArcClass].Explosions.First(static explosion => explosion.Stomp is not null).CapabilityId;

        Assert.Equal(moves.Combat.Select(static move => move.Name).Order(StringComparer.Ordinal), moves.Combat.Select(static move => move.Name));
        Assert.Single(moves.Combat, move => move.Attack?.CapabilityId == stomp);
        Assert.Contains(moves.Combat, static move => move is { Trip: not null, Attack: null });
        Assert.All(moves.Combat, static move => Assert.All(move.Scores.Concat(move.Factors), static score => Assert.True(score.Curve.Count > 0 || score.Others is { Count: > 0 })));
        ArcTrip[] trips = [.. moves.Combat.Select(static move => move.Trip).OfType<ArcTrip>(), moves.Calm, moves.Alert];
        Assert.All(trips, static trip => Assert.InRange(trip.Speed, 1, 2000));
        Assert.All(trips, static trip => Assert.NotEmpty(trip.Places.Rings));

        // There is always something left to do, if only to turn to its target.
        Assert.Contains(moves.Combat, static move => move is { Trip: null, Attack: null, Turn: not null, Scores: [{ Measure: ArcMoveMeasure.Always }] });
    }

    private static ArcWalker Walker(string name)
    {
        ArcWalker walker = RealGameData.Data.ArcWalkers.ByClass[Arcs.Find(name)!.Class.Class];
        Assert.SkipWhen(walker.Gait is null || walker.Moves is null, "The game data was extracted before it had how giants walk");
        return walker;
    }
}
