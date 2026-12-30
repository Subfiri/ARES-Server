using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Quaternion = System.Numerics.Quaternion;

namespace Ares.Raid.World.Collision;

/// <content>
/// The placed bodies that come and go. A placement index beyond the map's own placements is one of the raid's arrivals, and one
/// beyond those is of what raiders put up.
/// </content>
public sealed partial class CollisionWorld
{
    // What comes down during the raid, or null in a raid without any.
    private readonly ArrivalCollision? _arrivals;

    // What raiders put up, or null in a raid without the shapes of any.
    private readonly RaisedCollision? _raised;

    /// <summary>
    /// The placed bodies that went away since the last call: parts of doors that moved, what left the raid, and what raiders put
    /// up that is gone. What rested on them has to fall. Call it every tick: what came down since then is in the way from this call on.
    /// </summary>
    /// <returns>Their placements, as <see cref="Touches"/> takes them; empty when nothing went away.</returns>
    public IReadOnlyList<int> TakeGone()
    {
        IReadOnlyList<int> parts = Doors?.TakeGone() ?? [];
        IReadOnlyList<int> left = _arrivals?.Advance() ?? [];
        IReadOnlyList<int> taken = _raised?.TakeGone() ?? [];
        return left.Count + taken.Count == 0
            ? parts
            : [.. parts, .. left.Select(placement => Map.Placements.Length + placement), .. taken.Select(placement => FirstRaised + placement)];
    }

    /// <summary>
    /// Sweeps a sphere against the standing arrivals (such as landed extractors and probes) and what raiders put up alone,
    /// returning the first surface it touches on the given channel, or null when none of them blocks the move.
    /// </summary>
    /// <param name="start">World centre of the sphere at the start, in centimetres.</param>
    /// <param name="end">World centre of the sphere at the end.</param>
    /// <param name="radius">Sphere radius, in centimetres.</param>
    /// <param name="channel">The channel it moves on.</param>
    /// <param name="complexity">What it hits of each body.</param>
    /// <returns>The first surface of theirs it touches, or null.</returns>
    public CollisionHit? SweepArrivals(Vector3D start, Vector3D end, double radius, CollisionChannel channel, CollisionComplexity complexity = CollisionComplexity.Simple)
    {
        if (_arrivals is null && Raised is null)
        {
            return null;
        }

        Double3 from = FinitePosition(start, nameof(start));
        Double3 motion = FinitePosition(end, nameof(end)) - from;
        if (motion.Length() == 0)
        {
            return null;
        }

        PlacementFlags mask = CollisionChannelMask.Of(channel);
        SweepTest test = new(from, CapsuleAxis(Quaternion.Identity, radius, radius), radius, motion, false);
        for (int index = Map.Placements.Length; index < FirstRaised; index++)
        {
            if (_arrivals!.Stands(index - Map.Placements.Length))
            {
                TestAt(index, ref test);
            }
        }

        foreach (int body in Raised?.Standing ?? [])
        {
            TestAt(FirstRaised + body, ref test);
        }

        return test.Found ? Hit(test, motion) : null;

        void TestAt(int index, ref SweepTest sweep)
        {
            ref readonly BodyPlacement placement = ref PlacementAt(index);
            if ((placement.Flags & mask) == 0)
            {
                return;
            }

            sweep.Enter(CollisionHitKind.Placement, index, Double3.From(placement.Translation), placement.Rotation);
            _ = TestPlacement(index, complexity, ref sweep);
        }
    }

    /// <summary>Puts something up that stands in the way from now on, wherever a raider did.</summary>
    /// <param name="package">Package its shapes are of, a cell of the arrivals' collision.</param>
    /// <param name="location">Where it stands, in centimetres.</param>
    /// <param name="rotation">Its rotation there, in degrees.</param>
    /// <returns>Its placements, as <see cref="Touches"/> takes them; empty when its shapes are not known.</returns>
    public IReadOnlyList<int> Raise(string package, Vector3D location, Rotator rotation) =>
        _raised is null ? [] : [.. _raised.Raise(package, location, rotation).Select(body => FirstRaised + body)];

    /// <summary>Takes something away that a raider put up. The next <see cref="TakeGone"/> tells of it.</summary>
    /// <param name="placements">Its placements, as <see cref="Raise"/> gave them.</param>
    public void Remove(IReadOnlyList<int> placements)
    {
        ArgumentNullException.ThrowIfNull(placements);
        _raised?.Remove([.. placements.Select(placement => placement - FirstRaised)]);
    }

    /// <summary>Whether something that was hit is one a raider put up.</summary>
    /// <param name="hit">The hit.</param>
    /// <returns>Whether it is.</returns>
    public bool IsRaised(CollisionHit hit) => hit.Kind == CollisionHitKind.Placement && hit.Index >= FirstRaised;

    /// <summary>Whether something that was hit is part of an arrival that came down during the raid (such as a capsule or extractor).</summary>
    /// <param name="hit">The hit.</param>
    /// <returns>Whether it is.</returns>
    public bool IsArrival(CollisionHit hit) => hit.Kind == CollisionHitKind.Placement && hit.Index >= Map.Placements.Length && hit.Index < FirstRaised;

    /// <summary>Whether something that was hit is part of a lift.</summary>
    /// <param name="hit">The hit.</param>
    /// <returns>Whether it is.</returns>
    public bool IsLift(CollisionHit hit) => hit.Kind == CollisionHitKind.Placement && Doors is not null && Doors.IsLift(hit.Index);

    /// <summary>Which placed body was hit: one of the map, one that came down during the raid, or one a raider put up.</summary>
    /// <param name="hit">The hit.</param>
    /// <returns>Its placement, as <see cref="TakeGone"/> tells of it once it moves or goes away; null for anything else.</returns>
    public static int? PlacementOf(CollisionHit hit) => hit.Kind == CollisionHitKind.Placement ? hit.Index : null;

    /// <summary>Which thing that came down during the raid was hit.</summary>
    /// <param name="hit">The hit.</param>
    /// <returns>Its package (<see cref="Arrival.Package"/>), or null for anything else.</returns>
    public string? ArrivalPackage(CollisionHit hit) =>
        PlacementOf(hit) is { } index && index >= Map.Placements.Length && index < FirstRaised ? _arrivals!.Placed.Cells[PlacementAt(index).CellIndex].PackageName : null;

    /// <summary>What aboard something that came down during the raid was hit, for one that comes and goes on its own (<see cref="Arrival.Parts"/>).</summary>
    /// <param name="hit">The hit.</param>
    /// <returns>Its name and the part that was hit, or null for anything else.</returns>
    public (string Actor, DoorPartKind Kind)? ArrivalPart(CollisionHit hit) =>
        PlacementOf(hit) is { } index && index >= Map.Placements.Length && index < FirstRaised ? _arrivals!.PartAt(index - Map.Placements.Length) : null;

    /// <summary>The placed bodies of something aboard what comes down during the raid, whether they are in the way now or not.</summary>
    /// <param name="parts">What it is one of (<see cref="Arrival.Parts"/>).</param>
    /// <param name="index">Its index there.</param>
    /// <param name="kind">Which part of it.</param>
    /// <returns>Its placements, as <see cref="Touches"/> takes them; empty when its shapes are not known.</returns>
    public IReadOnlyList<int> PartsOf(IArrivalParts parts, int index, DoorPartKind kind) =>
        _arrivals is null ? [] : [.. _arrivals.PlacementsOf(parts, index, kind).Select(placement => Map.Placements.Length + placement)];

    // Index of the first placement of what raiders put up.
    private int FirstRaised => Map.Placements.Length + (_arrivals?.Placed.Placements.Length ?? 0);

    // What raiders put up that stands now, or null for nothing.
    private RaisedBodies? Raised => _raised?.Now is { Standing.IsEmpty: false } now ? now : null;

    private void OverlapRaised<TTest>(WorldBox bounds, ref PlacementVisitor<TTest> visitor)
        where TTest : struct, IShapeTest
    {
        if (Raised is not { } raised)
        {
            return;
        }

        visitor.Raised = raised;
        raised.Tree.Overlap(bounds, ref visitor);
    }

    // The placement an item of a hierarchy is: that of what raiders put up when given, else the world's own.
    private int PlacementOf(int item, RaisedBodies? raised) => raised is null ? _placements[item] : FirstRaised + raised.Standing[item];

    private ref readonly BodyPlacement PlacementAt(int index)
    {
        ImmutableArray<BodyPlacement> own = Map.Placements;
        if (index < own.Length)
        {
            return ref own.ItemRef(index);
        }

        return ref index < FirstRaised ? ref _arrivals!.Placed.Placements.ItemRef(index - own.Length) : ref _raised!.Now.Placements.ItemRef(index - FirstRaised);
    }

    private CollisionBody BodyAt(int index) => index < FirstRaised
        ? (index < Map.Placements.Length ? Map : _arrivals!.Placed).Bodies[PlacementAt(index).BodyIndex]
        : _raised!.Now.Bodies[index - FirstRaised];

    private WorldBox BoundsAt(int index)
    {
        ref readonly BodyPlacement placement = ref PlacementAt(index);
        return new WorldBox(Double3.From(placement.WorldMinimum), Double3.From(placement.WorldMaximum));
    }

    // Whether a placement is there: parts of doors, arrivals and what raiders put up come and go.
    private bool Stands(int index) => index < Map.Placements.Length ? Doors?.Stands(index) != false
        : index < FirstRaised ? _arrivals!.Stands(index - Map.Placements.Length)
        : _raised!.Now.Standing.Contains(index - FirstRaised);
}
