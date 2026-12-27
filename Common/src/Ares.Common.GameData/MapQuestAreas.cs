using System.Collections.Immutable;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>A volume of a map that is an area of quests, with its shape.</summary>
/// <param name="Actor">Name of the volume's actor.</param>
/// <param name="Quests">Asset names of what the area counts as.</param>
/// <param name="Hulls">Its convex parts in world space; a point inside any part is inside the area.</param>
/// <param name="CountsVisits">Whether walking into it is a visit: it is a named area of the map.</param>
public sealed record MapQuestArea(string Actor, ImmutableArray<string> Quests, IReadOnlyList<LootVolumeHull> Hulls, bool CountsVisits)
{
    /// <summary>Whether a point is inside the area; one with a coordinate that is not finite never is.</summary>
    /// <param name="point">World location, in centimetres.</param>
    /// <returns>True when the point is inside one of its parts.</returns>
    public bool Contains(Vector3D point) => double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z)
        && Hulls.Any(hull => hull.Planes.All(plane => (plane.Normal.X * point.X) + (plane.Normal.Y * point.Y) + (plane.Normal.Z * point.Z) <= plane.Distance));
}

/// <summary>The areas of a map that quests refer to (<see cref="MapTables.QuestAreas"/>).</summary>
public sealed class MapQuestAreas
{
    private readonly ILookup<string, MapQuestArea> _byQuest;

    private MapQuestAreas(ImmutableArray<MapQuestArea> all)
    {
        All = all;
        _byQuest = all.SelectMany(area => area.Quests.Select(quest => (quest, area))).ToLookup(entry => entry.quest, entry => entry.area, StringComparer.Ordinal);
    }

    /// <summary>Every area.</summary>
    public ImmutableArray<MapQuestArea> All { get; }

    /// <summary>The volumes that are one area. A map can have several, and a point in any of them is in the area.</summary>
    /// <param name="quest">Asset name of the area (<see cref="QuestTarget.Name"/>).</param>
    /// <returns>The volumes; none when the area is not on the map.</returns>
    public IEnumerable<MapQuestArea> Of(string quest) => _byQuest[quest];

    /// <summary>The areas with their shapes, or null when one without a shape of its own is no point of interest.</summary>
    internal static MapQuestAreas? Of(ImmutableArray<QuestArea> areas, ImmutableArray<PointOfInterest> named)
    {
        ILookup<string, LootVolumeHull> shapes = named.SelectMany(area => area.Hulls.Select(hull => (area.Actor, hull)))
            .ToLookup(part => part.Actor, part => part.hull, StringComparer.Ordinal);
        return areas.All(area => area.Hulls is not null || shapes.Contains(area.Actor))
            ? new MapQuestAreas([.. areas.Select(area => new MapQuestArea(area.Actor, area.Quests, area.Hulls ?? [.. shapes[area.Actor]], area.Hulls is null))])
            : null;
    }
}
