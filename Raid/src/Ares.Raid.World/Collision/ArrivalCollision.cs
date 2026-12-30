using System.Collections.Frozen;
using Ares.Common.Maps;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Quaternion = System.Numerics.Quaternion;

namespace Ares.Raid.World.Collision;

/// <summary>Something that comes down during a raid, at one place it can stand.</summary>
/// <param name="Package">Package its shapes are of, a cell of the arrivals' collision.</param>
/// <param name="Location">Where it stands, in centimetres.</param>
/// <param name="Rotation">Its rotation there, in degrees.</param>
/// <param name="Stands">Whether it stands there now: not while it comes down or leaves.</param>
public sealed record Arrival(string Package, Vector3D Location, Rotator Rotation, Func<bool> Stands)
{
    /// <summary>
    /// What says which of its parts are there while it stands (<see cref="MapCollision.DoorParts"/>). A part none of them knows
    /// is as its level has it: a leaf shut, and what can break whole.
    /// </summary>
    public IReadOnlyList<IArrivalParts> Parts { get; init; } = [];
}

/// <summary>Things aboard an <see cref="Arrival"/> whose bodies come, go or move while it stands: doors, hatches, shields.</summary>
public interface IArrivalParts
{
    /// <summary>Finds one of them.</summary>
    /// <param name="actor">The name its parts have (<see cref="DoorPart.Door"/>).</param>
    /// <returns>Its index, or null for something else.</returns>
    int? Find(string actor);

    /// <summary>Whether a part of one of them is there now. It is asked for when something may touch it, so a change counts at once.</summary>
    /// <param name="index">Its index.</param>
    /// <param name="kind">The part.</param>
    /// <returns>Whether it is.</returns>
    bool Stands(int index, DoorPartKind kind);

    /// <summary>The parts that went away since the last call: what rested on them has to fall.</summary>
    /// <returns>The parts; empty when nothing changed.</returns>
    IReadOnlyList<(int Index, DoorPartKind Kind)> TakeGone();
}

/// <summary>
/// The bodies of what comes down during a raid, at each place where it can stand: a raid knows those when it is made, so its
/// <see cref="CollisionWorld"/> has them from the start, and they are in the way only while the thing stands there. Some of
/// its parts come and go on their own (<see cref="IArrivalParts"/>).
/// </summary>
public sealed class ArrivalCollision
{
    private readonly IReadOnlyList<Arrival> _arrivals;
    private readonly bool[] _stands;

    // The arrival each placement is of.
    private readonly int[] _owners;

    // What each placement is a part of that comes and goes on its own; null for all others, which most are.
    private readonly Part?[] _parts;
    private readonly ILookup<(IArrivalParts Of, int Index, DoorPartKind Kind), int> _partPlacements;
    private readonly IArrivalParts[] _sources;

    /// <summary>Places the shapes of a raid's arrivals.</summary>
    /// <param name="shapes">Their shapes: a cell for each package, with its bodies relative to where the thing stands.</param>
    /// <param name="arrivals">What can come down, and where. One whose package has no shapes is never in the way.</param>
    public ArrivalCollision(MapCollision shapes, IReadOnlyList<Arrival> arrivals)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        _arrivals = arrivals ?? throw new ArgumentNullException(nameof(arrivals));
        _stands = new bool[arrivals.Count];
        FrozenDictionary<string, int[]> bodies = shapes.Placements.Index().GroupBy(placement => shapes.Cells[placement.Item.CellIndex].PackageName, placement => placement.Index, StringComparer.Ordinal)
            .ToFrozenDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        FrozenDictionary<int, DoorPart> doorParts = shapes.DoorParts.ToFrozenDictionary(part => part.Placement);
        MapCollisionBuilder builder = new(shapes.GameBuildId, shapes.MapName);
        List<int> owners = [];
        List<Part?> parts = [];
        foreach ((int index, Arrival arrival) in arrivals.Index())
        {
            int cell = builder.AddCell(arrival.Package, []);
            foreach (int placement in bodies.GetValueOrDefault(arrival.Package) ?? [])
            {
                BodyPlacement body = shapes.Placements[placement];
                builder.AddPlacement(builder.AddBody(shapes.Bodies[body.BodyIndex]), cell, Place(arrival, body), body.Flags, body.Surface, body.MaterialSurfaces);
                owners.Add(index);
                if (!doorParts.TryGetValue(placement, out DoorPart door))
                {
                    parts.Add(null);
                    continue;
                }

                builder.MakeDoorPart(door.Door, door.Kind);
                parts.Add(PartOf(arrival, door));
            }
        }

        Placed = builder.Build();
        _owners = [.. owners];
        _parts = [.. parts];
        _partPlacements = _parts.Index().Where(part => part.Item is { Of: not null }).ToLookup(part => (part.Item!.Of!, part.Item.Index, part.Item.Kind), part => part.Index);
        _sources = [.. arrivals.SelectMany(arrival => arrival.Parts).Distinct()];
    }

    /// <summary>Leaves out the shapes of packages that never come down in a raid, so that it need not keep them.</summary>
    /// <param name="shapes">The shapes: a cell for each package.</param>
    /// <param name="absent">The packages to leave out.</param>
    /// <returns>The shapes of the others.</returns>
    internal static MapCollision Without(MapCollision shapes, IReadOnlySet<string> absent) =>
        shapes.Cells.Any(cell => absent.Contains(cell.PackageName))
            ? new ArrivalCollision(shapes, [.. shapes.Cells.Where(cell => !absent.Contains(cell.PackageName)).Select(cell => new Arrival(cell.PackageName, default, default, () => false))]).Placed
            : shapes;

    /// <summary>The bodies at their places in the world.</summary>
    internal MapCollision Placed { get; }

    /// <summary>Whether what a placed body is of stands there, as of the latest <see cref="Advance"/>, and the body is there with it.</summary>
    /// <param name="placement">Index in the placements of <see cref="Placed"/>.</param>
    /// <returns>True when it does.</returns>
    internal bool Stands(int placement) => _stands[_owners[placement]] && _parts[placement] is not { Stands: false };

    /// <summary>What comes and goes on its own that a placed body is of.</summary>
    /// <param name="placement">Index in the placements of <see cref="Placed"/>.</param>
    /// <returns>Its name and which part the body is; null for any other body.</returns>
    internal (string Actor, DoorPartKind Kind)? PartAt(int placement) => _parts[placement] is { } part ? (part.Actor, part.Kind) : null;

    /// <summary>The placed bodies of a part of something that comes and goes on its own.</summary>
    /// <param name="parts">What it is one of.</param>
    /// <param name="index">Its index there.</param>
    /// <param name="kind">The part.</param>
    /// <returns>Indices in the placements of <see cref="Placed"/>.</returns>
    internal IEnumerable<int> PlacementsOf(IArrivalParts parts, int index, DoorPartKind kind) => _partPlacements[(parts, index, kind)];

    /// <summary>Looks what stands now. Call it every tick.</summary>
    /// <returns>Placed bodies that went away since the last call, by index in the placements of <see cref="Placed"/>; what rested on them has to fall.</returns>
    internal IReadOnlyList<int> Advance()
    {
        List<int>? gone = null;
        for (int index = 0; index < _stands.Length; index++)
        {
            bool stands = _arrivals[index].Stands();
            if (_stands[index] && !stands)
            {
                gone ??= [];
                gone.AddRange(_owners.Index().Where(owner => owner.Item == index).Select(owner => owner.Index));
            }

            _stands[index] = stands;
        }

        foreach (IArrivalParts source in _sources)
        {
            foreach ((int index, DoorPartKind kind) in source.TakeGone())
            {
                gone ??= [];
                gone.AddRange(_partPlacements[(source, index, kind)]);
            }
        }

        return gone ?? (IReadOnlyList<int>)[];
    }

    private static Part PartOf(Arrival arrival, DoorPart door)
    {
        foreach (IArrivalParts parts in arrival.Parts)
        {
            if (parts.Find(door.Door) is { } index)
            {
                return new Part(parts, index, door.Door, door.Kind);
            }
        }

        return new Part(null, 0, door.Door, door.Kind);
    }

    private static Transform Place(Arrival arrival, in BodyPlacement part)
    {
        Ares.Structs.Core.Geometry.Quaternion stored = ArcHoverMath.FromRotator(arrival.Rotation);
        Quaternion rotation = new((float)stored.X, (float)stored.Y, (float)stored.Z, (float)stored.W);
        Quaternion turned = rotation * part.Rotation;
        return new Transform(new Ares.Structs.Core.Geometry.Quaternion(turned.X, turned.Y, turned.Z, turned.W),
            (Double3.From(arrival.Location) + Double3.From(part.Translation).Rotate(rotation)).ToVector3D(), new Vector3D(part.Scale.X, part.Scale.Y, part.Scale.Z));
    }

    // A body that comes and goes: what knows it, or null for nothing, its index there, its name and which part of it the body is.
    private sealed record Part(IArrivalParts? Of, int Index, string Actor, DoorPartKind Kind)
    {
        public bool Stands => Of?.Stands(Index, Kind) ?? Kind is DoorPartKind.ClosedLeaf or DoorPartKind.Breakable;
    }
}
