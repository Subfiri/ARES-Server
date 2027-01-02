using Ares.Raid.World.Collision;
using Ares.WalkTraining.Places;

namespace Ares.WalkTraining.Learning;

/// <summary>The grounds ARCs learn on. Each is built once, when one first gets there, and shared by all.</summary>
/// <param name="variants">How many grounds there are of each kind and level.</param>
/// <param name="seed">Seed of the grounds: other ones than those a walk is measured at.</param>
/// <param name="maps">Finds the ground of the maps, for each level, once one first gets there; none without it.</param>
internal sealed class WalkGroundPool(int variants, int seed, Func<IReadOnlyList<IReadOnlyList<WalkPlace>>>? maps = null)
{
    // Far from the seeds of the grounds a walk is measured at (WalkLadder).
    private const int FirstSeed = 1000000;

    private readonly Lazy<IReadOnlyList<IReadOnlyList<WalkPlace>>> _maps = new(maps ?? (static () => throw new InvalidOperationException("These ARCs have no maps to learn on")));

    private readonly Lazy<(WalkPlace Place, CollisionWorld? World)>[] _grounds =
    [
        .. from kind in WalkGrounds.Kinds
           from level in Enumerable.Range(0, WalkGrounds.Levels)
           from variant in Enumerable.Range(0, variants)
           select new Lazy<(WalkPlace, CollisionWorld?)>(() =>
           {
               WalkPlace place = WalkGrounds.Make(kind, level, FirstSeed + (seed * 1000) + (variant * WalkGrounds.Levels) + level);
               return (place, place.Ground());
           }),
    ];

    // Level ground by its name among the kinds.
    private const string Level = "open";

    // The ground of the maps.
    private const string Maps = "maps";

    /// <summary>The kinds of hard ground to learn on: those that are made up, and the maps.</summary>
    public static IReadOnlyList<string> Kinds { get; } = [.. WalkGrounds.Kinds, Maps];

    /// <summary>Whether level ground comes next.</summary>
    /// <param name="shares">How often each kind comes, against the others; <c>open</c> is level ground.</param>
    /// <param name="random">By chance.</param>
    /// <returns><see langword="true"/> for level ground.</returns>
    public static bool IsOpen(IReadOnlyDictionary<string, double> shares, Random random) => random.NextDouble() * shares.Values.Sum() < shares.GetValueOrDefault(Level);

    /// <summary>Picks a kind of hard ground.</summary>
    /// <param name="shares">How often each kind comes, against the others.</param>
    /// <param name="random">Which.</param>
    /// <returns>Its index, or -1 when there is only level ground.</returns>
    public static int Pick(IReadOnlyDictionary<string, double> shares, Random random)
    {
        double left = random.NextDouble() * (shares.Values.Sum() - shares.GetValueOrDefault(Level));
        for (int kind = 0; kind < Kinds.Count; kind++)
        {
            left -= shares.GetValueOrDefault(Kinds[kind]);
            if (left < 0)
            {
                return kind;
            }
        }

        return -1;
    }

    /// <summary>A ground.</summary>
    /// <param name="kind">The index of its kind.</param>
    /// <param name="level">How hard it is.</param>
    /// <param name="random">Which one.</param>
    /// <returns>The place and its ground.</returns>
    public (WalkPlace Place, CollisionWorld? World) Get(int kind, int level, Random random)
    {
        if (kind < WalkGrounds.Kinds.Count)
        {
            return _grounds[(((kind * WalkGrounds.Levels) + level) * variants) + random.Next(variants)].Value;
        }

        IReadOnlyList<WalkPlace> stretches = _maps.Value[level];
        WalkPlace stretch = stretches[random.Next(stretches.Count)];
        return (stretch, stretch.World);
    }
}
