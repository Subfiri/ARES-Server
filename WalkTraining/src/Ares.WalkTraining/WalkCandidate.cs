using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;

namespace Ares.WalkTraining;

/// <summary>A way of walking that is measured: each run gets a body of its own that walks that way.</summary>
public sealed class WalkCandidate
{
    private readonly Func<WalkSubject, CollisionWorld?, int, IArcRig> _make;

    private WalkCandidate(string name, double decisionsPerSecond, Func<WalkSubject, CollisionWorld?, int, IArcRig> make) => (Name, DecisionsPerSecond, _make) = (name, decisionsPerSecond, make);

    /// <summary>What it is called in tables and videos.</summary>
    public string Name { get; }

    /// <summary>How often a network decides in a second of its walk; 0 for a walk without one.</summary>
    public double DecisionsPerSecond { get; }

    /// <summary>The walk the raid works out from the ARC's profile, without any physics.</summary>
    /// <param name="name">What it is to be called.</param>
    /// <returns>The candidate.</returns>
    public static WalkCandidate Computed(string name = "computed") => new(name, 0, static (subject, world, _) => new ArcStride(subject.Profile, subject.Walker, world));

    /// <summary>A walk that was learned: a network moves the ARC's joints, and physics moves the ARC.</summary>
    /// <param name="name">What it is to be called.</param>
    /// <param name="gaits">The ways of walking, with their networks.</param>
    /// <returns>The candidate.</returns>
    public static WalkCandidate Learned(string name, ArcTrainedGaits gaits)
    {
        ArgumentNullException.ThrowIfNull(gaits);
        return new WalkCandidate(name, gaits.Choose(ArcTrainedGait.Walk, maimed: false).Walk.DecisionsPerSecond,
            (subject, world, seed) => new ArcTrainedRig(subject.Profile, gaits, new ArcWalkScratch(), world, null, seed));
    }

    /// <summary>Makes a body that walks this way.</summary>
    /// <param name="subject">The ARC.</param>
    /// <param name="world">What it walks on; null for level ground.</param>
    /// <param name="seed">Seed of what is random about it.</param>
    /// <returns>The body.</returns>
    internal IArcRig Make(WalkSubject subject, CollisionWorld? world, int seed) => _make(subject, world, seed);
}
