using System.Collections.Immutable;
using Ares.Common.Maps;

namespace Ares.Raid.World.Collision;

/// <content>
/// The placed bodies that come and go. A placement index beyond the map's own placements is one of the raid's arrivals.
/// </content>
public sealed partial class CollisionWorld
{
    // What comes down during the raid, or null in a raid without any.
    private readonly ArrivalCollision? _arrivals;

    /// <summary>
    /// The placed bodies that went away since the last call: parts of doors that moved, ice blockers that broke or melted,
    /// and what left the raid. What rested on them has to fall. Call it every tick: what came down since then is in the way
    /// from this call on.
    /// </summary>
    /// <returns>Their placements, as <see cref="Touches"/> takes them; empty when nothing went away.</returns>
    public IReadOnlyList<int> TakeGone()
    {
        IReadOnlyList<int> parts = Doors?.TakeGone() ?? [];
        IReadOnlyList<int> ice = IceBlockers?.TakeGone() ?? [];
        IReadOnlyList<int> left = _arrivals?.Advance() ?? [];
        return ice.Count == 0 && left.Count == 0
            ? parts
            : [.. parts, .. ice, .. left.Select(placement => Map.Placements.Length + placement)];
    }

    private ref readonly BodyPlacement PlacementAt(int index)
    {
        ImmutableArray<BodyPlacement> own = Map.Placements;
        return ref index < own.Length ? ref own.ItemRef(index) : ref _arrivals!.Placed.Placements.ItemRef(index - own.Length);
    }

    private CollisionBody BodyAt(int index) => (index < Map.Placements.Length ? Map : _arrivals!.Placed).Bodies[PlacementAt(index).BodyIndex];

    private WorldBox BoundsAt(int index)
    {
        ref readonly BodyPlacement placement = ref PlacementAt(index);
        return new WorldBox(Double3.From(placement.WorldMinimum), Double3.From(placement.WorldMaximum));
    }

    // Whether a placement is there: parts of doors, ice blockers and arrivals come and go.
    private bool Stands(int index) =>
        index < Map.Placements.Length
            ? Doors?.Stands(index) != false && IceBlockers?.Stands(index) != false
            : _arrivals!.Stands(index - Map.Placements.Length);
}
