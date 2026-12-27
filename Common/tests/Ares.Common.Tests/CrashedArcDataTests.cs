using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>The crashed ARC Couriers and Probes in the real game data.</summary>
public sealed class CrashedArcDataTests
{
    private const string None = "the game data is older than the crashed ARCs";

    [Fact]
    public void Couriers_and_Probes_are_breached_before_anyone_searches_them()
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipWhen(data.CrashedArcs.Count == 0, None);

        Assert.Equal(CrashedArcClasses.Blueprints.Count, data.CrashedArcs.Count);
        Assert.Equal((10.0, CrashedArcClasses.CourierLoot), Kind(CrashedArcClasses.Courier));
        Assert.Equal((15.0, CrashedArcClasses.ProbeLoot), Kind(CrashedArcClasses.Probe));
        return;

        (double BreachSeconds, string LootType) Kind(string package)
        {
            CrashedArc kind = data.CrashedArcs.Values.Single(arc => arc.Husk.Class.StartsWith($"{package}.", StringComparison.Ordinal));
            HuskContainer container = Assert.Single(kind.Husk.Containers);
            Assert.Single(kind.Searches);
            Assert.Equal((0.0, false), (container.Container.HoldSeconds, container.Container.EquipsRaiderTool));
            Assert.True(kind.Husk.Breach!.KeepsProgress);
            Assert.NotNull(data.Loot.FindBreachItemList(kind.Husk.Breach.BreachItems!));

            // Within a raider's reach from the ground beside the wreck.
            Assert.InRange(kind.Breach.Location.Z, 50, 150);
            return (kind.Husk.Breach.Interaction.HoldSeconds, container.Container.LootType);
        }
    }

    /// <summary>Raids place them before anything else is in the way, at the points of their spawners.</summary>
    [Fact]
    public void The_spawners_of_the_maps_put_them_at_points()
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipWhen(data.CrashedArcs.Count == 0, None);

        MapData[] maps = [.. data.Maps.Where(map => !map.CrashedArcSpawners.IsEmpty)];
        Assert.Contains(maps, map => map.WorldName == GameNames.Maps.Dam);
        Assert.DoesNotContain(maps, map => map.WorldName == GameNames.Maps.StellaMontis);
        Assert.All(maps, map =>
        {
            Assert.NotEmpty(map.CrashedArcGroups);

            // Every raid of the map's game mode has their data layer, if they are in one.
            string[] always = [.. map.DataLayers.Where(layer => map.GameMode.DataLayers.Contains(layer.Asset[..layer.Asset.LastIndexOf('.')])).Select(layer => layer.Name)];
            Assert.Subset(always.ToHashSet(StringComparer.Ordinal), map.CrashedArcSpawners.Select(spawner => spawner.DataLayer).OfType<string>().ToHashSet(StringComparer.Ordinal));
            Assert.All(map.CrashedArcSpawners, spawner =>
            {
                Assert.Null(spawner.VolumePlacement);
                Assert.NotEmpty(spawner.Points);
                Assert.All(spawner.Classes, entry => Assert.True(data.CrashedArcs.ContainsKey(entry.Class)));
            });
        });
    }
}
