using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Collision;

/// <summary>
/// The bodies of what raiders put up during a raid. Unlike the places of an <see cref="Arrival"/>, theirs are not known when
/// the raid is made. Put up and take away on the raid's own thread; a query on another one sees what stood when it looked.
/// </summary>
/// <param name="shapes">The shapes of what can be put up: a cell for each package, with its bodies relative to where the thing stands.</param>
internal sealed class RaisedCollision(MapCollision shapes)
{
    private readonly List<int> _left = [];
    private volatile RaisedBodies _now = RaisedBodies.None;

    /// <summary>What was put up so far, and what of it still stands.</summary>
    public RaisedBodies Now => _now;

    /// <summary>Puts something up: it is in the way from now on.</summary>
    /// <param name="package">Package its shapes are of.</param>
    /// <param name="location">Where it stands, in centimetres.</param>
    /// <param name="rotation">Its rotation there, in degrees.</param>
    /// <returns>Its bodies, by index in <see cref="RaisedBodies.Placements"/>; none when the package has no shapes.</returns>
    public IReadOnlyList<int> Raise(string package, Vector3D location, Rotator rotation)
    {
        MapCollision placed = new ArrivalCollision(shapes, [new Arrival(package, location, rotation, () => true)]).Placed;
        BodyPlacement[] parts = [.. placed.Placements.Where(part => CollisionTrees.Collides(placed, part))];
        RaisedBodies now = _now;
        int[] own = [.. Enumerable.Range(now.Placements.Length, parts.Length)];
        _now = new RaisedBodies([.. now.Placements, .. parts], [.. now.Bodies, .. parts.Select(part => placed.Bodies[part.BodyIndex])], [.. now.Standing, .. own]);
        return own;
    }

    /// <summary>Takes something away: nothing hits it from now on.</summary>
    /// <param name="bodies">Its bodies, as <see cref="Raise"/> gave them.</param>
    public void Remove(IReadOnlyList<int> bodies)
    {
        RaisedBodies now = _now;
        _left.AddRange(bodies.Where(now.Standing.Contains));
        _now = new RaisedBodies(now.Placements, now.Bodies, [.. now.Standing.Except(bodies)]);
    }

    /// <summary>What was taken away since the last call: what rested on it has to fall.</summary>
    /// <returns>The bodies.</returns>
    public IReadOnlyList<int> TakeGone()
    {
        int[] left = [.. _left];
        _left.Clear();
        return left;
    }
}

/// <summary>The bodies of what raiders put up, as of one moment.</summary>
internal sealed class RaisedBodies
{
    /// <summary>Nothing put up yet.</summary>
    public static readonly RaisedBodies None = new([], [], []);

    /// <summary>Indexes the bodies.</summary>
    /// <param name="placements">Every body so far at its place in the world.</param>
    /// <param name="bodies">The shapes of each of them.</param>
    /// <param name="standing">Those that still stand, by index.</param>
    public RaisedBodies(ImmutableArray<BodyPlacement> placements, ImmutableArray<CollisionBody> bodies, ImmutableArray<int> standing)
    {
        Placements = placements;
        Bodies = bodies;
        Standing = standing;
        Tree = BoundingVolumeHierarchy.Build(
            [.. standing.Select(index => placements[index]).Select(placement => new WorldBox(Double3.From(placement.WorldMinimum), Double3.From(placement.WorldMaximum)))]);
    }

    /// <summary>Every body so far at its place in the world, with those that are gone.</summary>
    public ImmutableArray<BodyPlacement> Placements { get; }

    /// <summary>The shapes of each of <see cref="Placements"/>.</summary>
    public ImmutableArray<CollisionBody> Bodies { get; }

    /// <summary>Those of <see cref="Placements"/> that still stand, by index.</summary>
    public ImmutableArray<int> Standing { get; }

    /// <summary>The hierarchy over the bounds of <see cref="Standing"/>.</summary>
    public BoundingVolumeHierarchy Tree { get; }
}
