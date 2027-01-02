using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.WalkTraining.Places;

/// <summary>A push an ARC gets on its way.</summary>
/// <param name="At">When, in seconds after it started.</param>
/// <param name="Right">How much faster it goes to its right from it, in centimetres per second; negative to its left.</param>
public readonly record struct WalkPush(double At, double Right);

/// <summary>A place to walk over, always in the same way.</summary>
/// <param name="Name">What it is called in tables and videos.</param>
/// <param name="Way">The corners of the way, on the ground, in centimetres. An ARC starts at the first one.</param>
/// <param name="Seconds">How long it has for it.</param>
public sealed record WalkPlace(string Name, IReadOnlyList<Vector3D> Way, double Seconds)
{
    /// <summary>The boxes of made-up ground; none for level ground at height 0 or the ground of a map.</summary>
    public IReadOnlyList<WalkBlock> Blocks { get; init; } = [];

    /// <summary>The pushes it gets there.</summary>
    public IReadOnlyList<WalkPush> Pushes { get; init; } = [];

    /// <summary>Whether it is to get to the end of the way in time. Elsewhere the way goes on farther than it gets.</summary>
    public bool Ends { get; init; }

    /// <summary>The ground, as a raid asks it; null for level ground at height 0.</summary>
    internal CollisionWorld? World { get; init; }

    /// <summary>The ground with its boxes built, as a raid asks it. That takes a moment, so keep it for more than one walk.</summary>
    /// <returns>The ground; null for level ground at height 0.</returns>
    internal CollisionWorld? Ground() => World ?? (Blocks.Count == 0 ? null : WalkBlock.World(Name, Blocks));
}
