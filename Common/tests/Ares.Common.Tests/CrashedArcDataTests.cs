using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>The wrecks that spawners put on the maps, in the real game data.</summary>
public sealed class CrashedArcDataTests
{
    private const string None = "the game data is older than the crashed ARCs";

    [Fact]
    public void Couriers_and_Probes_are_breached_before_anyone_searches_them()
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipWhen(data.CrashedArcs.Count == 0, None);

        Assert.Equal((10.0, CrashedArcClasses.CourierLoot), Kind(CrashedArcClasses.Courier));
        Assert.Equal((15.0, CrashedArcClasses.ProbeLoot), Kind(CrashedArcClasses.Probe));
        return;

        (double BreachSeconds, string LootType) Kind(string package)
        {
            CrashedArc kind = KindOf(data, package);
            HuskContainer container = Assert.Single(kind.Husk.Containers);
            Assert.Single(kind.Searches);
            Assert.Equal((0.0, false), (container.Container.HoldSeconds, container.Container.EquipsRaiderTool));
            Assert.True(kind.Husk.Breach!.KeepsProgress);
            Assert.NotNull(data.Loot.FindBreachItemList(kind.Husk.Breach.BreachItems!));

            // Within a raider's reach from the ground beside the wreck.
            Assert.InRange(kind.Breach!.Location.Z, 50, 150);
            return (kind.Husk.Breach.Interaction.HoldSeconds, container.Container.LootType);
        }
    }

    [Fact]
    public void Rocketeers_and_Wasps_are_the_same_wrecks_the_maps_place()
    {
        GameDataSet data = Husks();
        Assert.Equal(CrashedArcClasses.Blueprints.Count, data.CrashedArcs.Count);
        Assert.All((string[])[HuskClasses.Rocketeer, HuskClasses.Wasp], package =>
        {
            CrashedArc kind = KindOf(data, package);
            HuskModel placed = data.Maps.SelectMany(map => map.Husks?.Models ?? []).First(model => model.Class == kind.Husk.Class);
            Assert.Equal((null, null, null), (kind.Breach, kind.Husk.Breach, kind.Alarm));
            BeaconContainer own = Assert.Single(kind.Husk.Containers).Container;
            BeaconContainer other = Assert.Single(placed.Containers).Container;
            Assert.Equal((other.LootType, other.HoldSeconds, other.SlotCount), (own.LootType, own.HoldSeconds, own.SlotCount));
            Assert.InRange(Assert.Single(kind.Searches).Location.Z, 0, 150);
        });
    }

    /// <summary>Raids leave these places empty for now, so the data has to tell them from the ordinary ones, and how often a spawner draws them.</summary>
    [Fact]
    public void Some_spawners_draw_between_a_wreck_and_one_that_shocks()
    {
        GameDataSet data = Husks();
        Assert.Equal(["Loot.Activity.Husk.Stunning.Rocketeer", "Loot.Activity.Husk.Stunning.Wasp"],
            data.CrashedArcs.Values.Where(kind => HuskClasses.IsStunning(kind.Husk.Class)).Select(kind => Assert.Single(kind.Husk.Containers).Container.LootType).Order(StringComparer.Ordinal));
        DynamicLootSpawner[] mixed = [.. data.Maps.SelectMany(map => map.CrashedArcSpawners).Where(spawner => spawner.Classes.Any(entry => HuskClasses.IsStunning(entry.Class)))];
        Assert.NotEmpty(mixed);
        Assert.All(mixed, spawner => Assert.Contains(spawner.Classes, entry => !HuskClasses.IsStunning(entry.Class)));
        Assert.All(mixed.SelectMany(spawner => spawner.Classes), entry => Assert.True(entry.Weight > 0));
    }

    /// <summary>Raids place them before anything else is in the way, at the points of their spawners.</summary>
    [Fact]
    public void The_spawners_of_the_maps_put_them_at_points()
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipWhen(data.CrashedArcs.Count == 0, None);

        MapData[] maps = [.. data.Maps.Where(map => !map.CrashedArcSpawners.IsEmpty)];
        Assert.Contains(maps, map => map.WorldName == GameNames.Maps.Dam);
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

    private static GameDataSet Husks()
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipUnless(data.CrashedArcs.Keys.Any(HuskClasses.IsStunning), "the game data is older than the husks of the spawners");
        return data;
    }

    private static CrashedArc KindOf(GameDataSet data, string package) => data.CrashedArcs.Values.Single(arc => arc.Husk.Class.StartsWith($"{package}.", StringComparison.Ordinal));
}
