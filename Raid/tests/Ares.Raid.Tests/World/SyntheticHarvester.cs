using Ares.Common.Game.Content;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>
/// A made-up Harvester on a map with nothing else on it, so its tests need no map that has one: the game's own tables, and of
/// the Dam only what a raid cannot start without.
/// </summary>
internal static class SyntheticHarvester
{
    /// <summary>The level that places the Harvester.</summary>
    public const string Cell = "/Game/Synthetic/Cells/Harvester";

    private const string PryAnimation = "DA_InteractionAnimation_PryFromAbove";

    // How far above the character's origin the lockers' hatches are, in their order: at its height, above its head and below
    // its knees.
    private static readonly double[] s_hatchHeights = [0, 100, -75];

    private static readonly Lazy<RaidGameData> s_raid = new(Create, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The raid rules of its map.</summary>
    public static RaidGameData Raid
    {
        get
        {
            _ = RealGameData.Require();
            return s_raid.Value;
        }
    }

    private static RaidGameData Create()
    {
        Vector3D place = Start;
        string animation = Animation(PryAnimation);
        HarvesterLocker[] lockers = [.. s_hatchHeights.Select((height, index) => Locker($"Locker_{index}", new Vector3D(place.X + (500 * index), place.Y + 1000, place.Z), height, animation))];
        HarvesterCore core = HarvesterCoreStatesTests.MadeUpCore with
        {
            Containers = [.. HarvesterCoreClasses.Containers.Select(names => new HarvesterCoreContainer(names.Interaction, names.Container, place, default, 0.2, "Loot.Activity.Harvester.Core.02", 4))],
        };
        return EmptyMap(Cell, content => content with
        {
            Doors = [.. content.Doors, Door(place)],
            Harvesters = [new Harvester(null, Cell, [.. lockers], core)],
        });
    }

    /// <summary>Where a group starts on such a map.</summary>
    internal static Vector3D Start => RealGameData.Dam.PlayerStarts.First(start => start.ClassName == PlayerStartClassNames.Group).RootLocation;

    /// <summary>Path of the animation set whose name ends with <paramref name="name"/>.</summary>
    internal static string Animation(string name) => RealGameData.Data.Movement.InteractNodeContainers.First(container => container.Path.EndsWith(name, StringComparison.Ordinal)).Path;

    /// <summary>The raid rules of a map with nothing on it but what <paramref name="add"/> puts there, in the level <paramref name="cell"/>.</summary>
    internal static RaidGameData EmptyMap(string cell, Func<MapContent, MapContent> add, AresContent? content = null, QuestTargets? questTargets = null)
    {
        MapData dam = RealGameData.Dam;
        MapData map = new SyntheticGameData().WithMap(tables => add(tables with
        {
            World = dam.World,
            GameMode = dam.GameMode,
            DataLayers = dam.DataLayers,
            PlayerStarts = dam.PlayerStarts,
            PlayableAreas = dam.PlayableAreas,
            Rounds = dam.Rounds,
            LightingScenarios = dam.LightingScenarios,
            RoundLightingGroups = [.. dam.RoundLightingGroups.Select(group => new RoundLightingGroup(group.Key, group.Value))],
            ExtractionHatch = dam.ExtractionHatch,
            StreamingCells = [.. tables.StreamingCells, cell],
            LootSocketMeshes = [],
            LootSockets = [],
            LooseItemSockets = [],
            PlacedLoot = [],
            Ladders = [],
        })).Build().Maps[0];
        return new RaidGameData(RealGameData.Data, map, content ?? ShippedContent.Value, questTargets: questTargets);
    }

    private static DoorPlacement Door(Vector3D place) => new(Cell, "HarvesterDoor")
    {
        ButtonPlaces = new DoorButtonPlaces(Exterior: place, Interior: place with { Y = place.Y + 100 }),
        OpeningSeconds = 1,
        Held = new HeldDoor(Exterior: new DoorHold(0.2, 3), Interior: new DoorHold(0.8, 3), OpenSeconds: 5),
    };

    private static HarvesterLocker Locker(string actor, Vector3D place, double hatchHeight, string animation) =>
        new(actor, place, new BunkerInteraction(StandardInteractionType.Hold, 5, 0.2, animation), new Vector3D(place.X + 50, place.Y, place.Z + hatchHeight), 90, KeepsProgress: true, place,
            default, 0.2, "Loot.Activity.Harvester.SimpleLootContainer_01", 4);
}
