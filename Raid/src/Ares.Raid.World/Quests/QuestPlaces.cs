using System.Collections.Frozen;
using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Quests;

/// <summary>The areas of a map that goals name, found by their ids. Several volumes may be the same area.</summary>
/// <param name="areas">The volumes, each with the id of an area it is.</param>
public sealed class QuestPlaces(IEnumerable<(long Id, MapQuestArea Area)> areas)
{
    private readonly FrozenDictionary<long, ImmutableArray<MapQuestArea>> _areas =
        areas.GroupBy(entry => entry.Id, entry => entry.Area).ToFrozenDictionary(area => area.Key, area => area.ToImmutableArray());

    /// <summary>The areas of a map.</summary>
    /// <param name="targets">What the numbers in goals stand for, areas among it.</param>
    /// <param name="map">The map.</param>
    /// <returns>The areas.</returns>
    public static QuestPlaces Of(QuestTargets targets, MapData map)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(map);
        return new QuestPlaces(targets.ById.Values.SelectMany(target => map.QuestAreas.Of(target.Name), (target, area) => (target.AssetId, area)));
    }

    /// <summary>Whether a point is in an area.</summary>
    /// <param name="id">The area's id.</param>
    /// <param name="point">The point, in world centimetres.</param>
    /// <returns>False when the map has no such area.</returns>
    public bool Contains(long id, Vector3D point) => _areas.TryGetValue(id, out ImmutableArray<MapQuestArea> areas) && areas.Any(area => area.Contains(point));

    /// <summary>Whether whoever is at a point visits an area: the game only notices visits to the named areas of a map.</summary>
    /// <param name="id">The area's id.</param>
    /// <param name="point">The point, in world centimetres.</param>
    /// <returns>False when the map has no such area.</returns>
    public bool Visits(long id, Vector3D point) =>
        _areas.TryGetValue(id, out ImmutableArray<MapQuestArea> areas) && areas.Any(area => area.CountsVisits && area.Contains(point));
}
