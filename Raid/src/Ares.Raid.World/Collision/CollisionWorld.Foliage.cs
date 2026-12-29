using Ares.Common.Maps;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Collision;

/// <summary>The world without its trees and shrubs, for movement that flies through foliage.</summary>
public sealed partial class CollisionWorld
{
    /// <summary>
    /// The same world without its foliage: placed bodies from a vegetation or trees folder of the game's assets, or with
    /// a tree-log surface. Buildings, rocks, props and the landscape stay. It is built on first use and shared.
    /// </summary>
    public CollisionWorld WithoutFoliage
    {
        get
        {
            if (field is { } built)
            {
                return built;
            }

            CollisionWorld world = new(this, index => !IsFoliage(PlacementAt(index), BodyAt(index)));
            return Interlocked.CompareExchange(ref field, world, null) ?? world;
        }

        private set;
    }

    // A world of the placements of another one that pass a filter, sharing its landscape and the map's trees.
    private CollisionWorld(CollisionWorld source, Func<int, bool> keep)
    {
        _trees = source._trees;
        _tiles = source._tiles;
        _tileBounds = source._tileBounds;
        _tileTree = source._tileTree;
        _arrivals = source._arrivals;
        _raised = source._raised;
        _placements = [.. source._placements.Where(keep)];
        _placementTree = BoundingVolumeHierarchy.Build([.. _placements.Select(BoundsAt)]);
        WithoutFoliage = this;
        Air = source.Air;
        Blockers = source.Blockers;
        Doors = source.Doors;
    }

    private static bool IsFoliage(in BodyPlacement placement, CollisionBody body) => placement.Surface == PhysicalSurfaceType.TreeLog
        || body.Name.Contains("/Vegetation/", StringComparison.OrdinalIgnoreCase) || body.Name.Contains("/Trees/", StringComparison.OrdinalIgnoreCase);
}
