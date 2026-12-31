using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World;

/// <summary>The parts of the map the raid turns on, by its lighting and its round.</summary>
public sealed partial class RaidWorld
{
    // The selected lighting layer, the game mode's and the round's layers present on this map (gameplay, locked doors, toxic
    // swamp…) and the layers active from the start are active; the other layers that start loaded stay loaded. A layer the
    // round excludes is neither, whatever else names it. A map without lightings has no lighting layer.
    private static (string[] Active, string[] Loaded) DataLayerNames(MapData map, string? lighting, RoundConfiguration round)
    {
        LightingScenario? scenario = lighting is null ? null : map.LightingScenarios.Single(row => row.Tag == lighting);
        string[] lightingLayers = [.. map.DataLayers.Where(layer => Package(layer) == scenario?.DataLayerPackage).Select(layer => layer.Name)];
        if (scenario is not null && lightingLayers.Length != 1)
        {
            throw new WorldPreparationException("The lighting has no unique data layer");
        }

        HashSet<string> packages = [.. map.GameMode.DataLayers, .. round.DataLayers.Select(layer => layer.Package)];
        HashSet<string> excluded = [.. (round.ExcludedDataLayers ?? []).Select(layer => layer.Package)];
        DataLayer[] layers = [.. map.DataLayers.Where(layer => !excluded.Contains(Package(layer)))];
        string[] selected = [.. lightingLayers, .. layers.Where(layer => packages.Contains(Package(layer))).Select(layer => layer.Name)];
        string[] active = [.. selected.Concat(layers.Where(layer => layer.InitialRuntimeState == DataLayerRuntimeState.Activated).Select(layer => layer.Name))
            .Distinct().Order(StringComparer.Ordinal)];
        string[] loaded = [.. layers.Where(layer => layer.InitialRuntimeState == DataLayerRuntimeState.Loaded && !selected.Contains(layer.Name))
            .Select(layer => layer.Name).Order(StringComparer.Ordinal)];
        return (active, loaded);

        static string Package(DataLayer layer) => layer.Asset[..layer.Asset.LastIndexOf('.')];
    }

    // The actor that shows the lighting. A map without lightings brings its own, so its script is not told of any.
    private static StaticWorldActor LevelScript(ReplicationContext replication, MapData map, ulong guid, string? lighting)
    {
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
        };
        if (lighting is not null)
        {
            values[PropertyNames.SelectedLighting] = new GameplayTag(lighting);
        }

        return new StaticWorldActor(ChannelLayout.LevelScript, guid, map.World.LevelScriptClass, [replication.Encode(ClassPaths.PioneerLevelScript, values)]);
    }

    // Every data layer is a root layer, so the effective state is the target state.
    private static StaticWorldActor DataLayers(ReplicationContext replication, ulong guid, IReadOnlyList<string> activeNames, IReadOnlyList<string> loadedNames)
    {
        object?[] active = [.. activeNames.Select(object? (name) => new NetworkName(name, 0))];
        object?[] loaded = [.. loadedNames.Select(object? (name) => new NetworkName(name, 0))];
        return new StaticWorldActor(ChannelLayout.DataLayers, guid, MapWorldClasses.WorldDataLayers, [replication.Encode(MapWorldClasses.WorldDataLayers, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.RepActiveDataLayerNames] = active,
            [PropertyNames.RepLoadedDataLayerNames] = loaded,
            [PropertyNames.RepEffectiveActiveDataLayerNames] = active,
            [PropertyNames.RepEffectiveLoadedDataLayerNames] = loaded,
        })]);
    }
}
