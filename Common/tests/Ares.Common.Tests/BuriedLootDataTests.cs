using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>The buried loot, its mine and the metal detectors in the real game data.</summary>
public sealed class BuriedLootDataTests
{
    [Fact]
    public void Every_container_is_dug_up_and_some_hold_a_trap()
    {
        (GameDataSet data, BuriedLoot buried) = Require();

        Assert.Equal(12, buried.Containers.Length);
        Assert.All(buried.Containers, container => Assert.Equal((6.0, true), (container.Dig.HoldSeconds, container.KeepsProgress)));
        Assert.All(buried.Containers, container => Assert.InRange(container.TrapChance, 0.1, 0.3));
        Assert.All(buried.Containers, container => Assert.Equal([TickArc.Class.EnemyType, null], container.Traps.Select(trap => trap.Enemy)));
        Assert.All(buried.Containers, container => Assert.Contains(
            data.Loot.FindContainerClass(container.Class)!.Components, part => part.Name == BuriedLootClasses.DigInteraction));

        // The ones that give a single item name the table it comes from.
        string[] tables = [.. buried.Containers.Select(container => container.ItemTable).OfType<string>()];
        Assert.Equal(4, tables.Length);
        Assert.All(tables, table => Assert.Contains(data.Loot.StaticValueTables, known => known.Name == table));
    }

    [Fact]
    public void A_container_is_searched_where_it_has_come_up()
    {
        (GameDataSet data, _) = Require();

        LootContainerClass bag = data.Loot.ContainerClasses.Single(type => type.Container.Class.Contains("BP_BuriedDetectableItem_MedicalBag.", StringComparison.Ordinal));

        Assert.Equal(BuriedLootClasses.Depth, bag.PromptLocation.Z, 0.001);
    }

    [Fact]
    public void The_mine_counts_down_before_it_hurts()
    {
        StepOnMine mine = Require().Buried.Mine;

        Assert.Equal((10.0, 20.0, 3.0), (mine.CountdownSeconds, mine.Health, mine.Disarm.HoldSeconds));
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Explosive, 30), mine.Damage);
        Assert.Equal(300, mine.Blast.Radius);
        Assert.InRange(mine.Touch.Radius, 50, 60);
    }

    [Fact]
    public void Both_detectors_reach_as_far_and_one_shows_the_direction()
    {
        (GameDataSet data, BuriedLoot buried) = Require();

        Assert.Equal([false, true], buried.Detectors.Select(detector => detector.FindsDirection));
        Assert.All(buried.Detectors, detector => Assert.Equal((200.0, 2500.0, 20.0, 1.25), (detector.NearRange, detector.FarRange, detector.ActivationCost, detector.PowerPerSecond)));
        Assert.All(buried.Detectors, detector => Assert.True(data.Items.ByTechnicalName[detector.TechnicalName].HasDurability));
    }

    /// <summary>Raids of six of the seven maps have them. Riven Tides picks some of its spawners; the Dam runs all of its own.</summary>
    [Fact]
    public void The_maps_have_spawners_of_them()
    {
        (GameDataSet data, BuriedLoot buried) = Require();
        HashSet<string> classes = [.. buried.Containers.Select(container => container.Class)];

        Assert.Equal((19, false), Spawners(GameNames.Maps.RivenTides));
        Assert.Equal((12, true), Spawners(GameNames.Maps.Dam));
        Assert.Equal((0, true), Spawners(GameNames.Maps.StellaMontis));
        return;

        (int Count, bool AtStart) Spawners(string world)
        {
            DynamicLootSpawner[] own = [.. data.Map(world).DynamicLootSpawners.Where(spawner => spawner.Classes.Any(entry => classes.Contains(entry.Class)))];
            Assert.All(own, spawner => Assert.True(spawner.Count <= spawner.Points.Count));
            return (own.Length, Array.TrueForAll(own, spawner => spawner.RunsAtStart));
        }
    }

    private static (GameDataSet Data, BuriedLoot Buried) Require()
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipWhen(data.BuriedLoot is null, "the game data is older than the buried loot");
        return (data, data.BuriedLoot!);
    }
}
