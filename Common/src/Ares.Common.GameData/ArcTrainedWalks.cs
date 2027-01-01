using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace Ares.Common.GameData;

/// <summary>The ways of walking the ARCs learned, checked for values that make no sense.</summary>
public sealed class ArcTrainedWalks
{
    // No layer of a network that is worth running on a server is wider.
    private const int MostValues = 1 << 16;

    /// <summary>Checks and indexes ways of walking.</summary>
    /// <param name="walks">The ways of walking.</param>
    /// <param name="walkers">The bodies of the ARCs that walk on legs.</param>
    /// <exception cref="GameDataException">One belongs to no walking ARC, or has a value out of range.</exception>
    public ArcTrainedWalks(ImmutableArray<ArcTrainedWalk> walks, ArcWalkers walkers)
    {
        ArgumentNullException.ThrowIfNull(walkers);
        All = walks;
        foreach (ArcTrainedWalk walk in All)
        {
            if (!walkers.ByClass.ContainsKey(walk.ArcClass))
            {
                throw new GameDataException($"The trained walk {walk.Name} is for {walk.ArcClass}, which does not walk on legs");
            }

            if (!IsSound(walk))
            {
                throw new GameDataException($"The trained walk {walk.Name} has a layer, a size or a time out of range, or sees nothing");
            }
        }

        _ = GameDataIndex.Unique(All.Select(walk => (walk.Name, walk)), "trained walk", StringComparer.Ordinal);
        ByClass = All.ToLookup(walk => walk.ArcClass, StringComparer.Ordinal);
    }

    /// <summary>Every way of walking, ordered by name.</summary>
    public ImmutableArray<ArcTrainedWalk> All { get; }

    /// <summary>The ways of walking by the class path of the ARC.</summary>
    public ILookup<string, ArcTrainedWalk> ByClass { get; }

    /// <summary>Reads the weights of a way of walking.</summary>
    /// <param name="directory">The game data directory.</param>
    /// <param name="walk">The way of walking.</param>
    /// <returns>The numbers of its weights file (<see cref="ArcTrainedWalk.WeightsFile"/>).</returns>
    /// <exception cref="GameDataException">The file is missing, changed since extraction, or does not fit the network.</exception>
    public static float[] ReadWeights(GameDataDirectory directory, ArcTrainedWalk walk)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(walk);
        using FileStream file = directory.OpenFile(walk.WeightsFile);
        float[] weights = new float[walk.WeightCount()];
        if (file.Length != (long)weights.Length * sizeof(float))
        {
            throw new GameDataException($"The weights of the trained walk {walk.Name} do not fit its network. Run ARES-GameDataExtract extract again to rewrite the game data.");
        }

        file.ReadExactly(MemoryMarshal.AsBytes(weights.AsSpan()));
        return weights;
    }

    private static bool IsSound(ArcTrainedWalk walk) =>
        walk is { PointLayers.IsDefaultOrEmpty: false, Layers.IsDefaultOrEmpty: false, Senses.IsDefaultOrEmpty: false, Sight.Cones.IsDefaultOrEmpty: false }
        && walk.PointLayers.Concat(walk.Layers).Append(walk.Features).Append(walk.Sight.Points).Append(walk.Sight.RaysPerStep).All(count => count is > 0 and <= MostValues)
        && walk is
        {
            BodyLength: > 0, DecisionsPerSecond: > 0, Ahead.Least: > 0, Sight: { Reach: > 0, Lengths: > 0, Lead: >= 0 },
            Drives: { Stiffness: > 0, Damping: > 0, MostForce: > 0, Range: > 0, Seconds: > 0, Twist: >= 0, Swing1: null or > 0, Grip: null or { Least: >= 0 } },
        }
        && (walk.Drives.Grip is not { } grip || grip.Most >= grip.Least)
        && walk.Ahead.Most >= walk.Ahead.Least && walk.Ahead.Arrival is null or > 0 && Enum.IsDefined(walk.Gait) && walk.Senses.All(IsSound);

    private static bool IsSound(ArcWalkSense sense) => sense switch
    {
        ArcMotionSense motion => motion is { BodySpeed: > 0, PartSpeed: > 0, FootHeight: > 0 },
        ArcPaceSense pace => pace.MostSpeed > 0,
        ArcBehaviorSense behavior => !behavior.Behaviors.IsDefaultOrEmpty,
        ArcStuckSense stuck => stuck is { Radius: > 0, Seconds: > 0 },
        ArcTurnStuckSense stuck => stuck is { Angle: > 0, Seconds: > 0 },
        ArcTurnPaceSense pace => pace is { MostSpeed: > 0, Facing: >= 0 },
        ArcGoalSense goal => goal is { Lengths: > 0, Frames: > 0 and <= MostValues },
        _ => true,
    };
}
