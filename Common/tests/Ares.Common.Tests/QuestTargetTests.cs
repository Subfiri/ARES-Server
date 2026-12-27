using System.Text.Json;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>What the numbers in the goals of quests stand for, and the places and objects they name, in made-up game data.</summary>
public sealed class QuestTargetTests
{
    private const string Wasp = "/Game/Synthetic/C_Wasp.C_Wasp_C";
    private const string Grenade = "DA_Item_Synthetic_Grenade";
    private const string Sticky = "Quest.Groups.Items.StickyGrenade";
    private const string Flying = "Quest.Groups.Enemies.Flying";
    private const string Leg = "Part.Decorator.ID.Leg";
    private const long WaspId = 4711;

    [Fact]
    public void An_ARC_is_its_enemy_type_and_its_groups_and_those_they_are_in()
    {
        QuestTargets targets = new SyntheticGameData()
            .With(content => content with { QuestEnemies = [new QuestEnemy(Wasp, WaspId, [Flying + ".Small"])] }).Build().QuestTargets;

        Assert.True(targets.IsArc(WaspId, Wasp));
        Assert.True(targets.IsArc(QuestGroups.Ids[Flying], Wasp));
        Assert.True(targets.IsArc(QuestTargets.Anything, "/Game/Synthetic/C_Unknown.C_Unknown_C"));
        Assert.False(targets.IsArc(QuestGroups.Ids["Quest.Groups.Enemies.Ground"], Wasp));
        Assert.False(targets.IsArc(WaspId, "/Game/Synthetic/C_Unknown.C_Unknown_C"));
    }

    [Fact]
    public void An_item_is_its_asset_and_its_groups()
    {
        GameDataSet data = new SyntheticGameData().AddItem(Grenade).With(content => content with { QuestItemGroups = [new QuestItemGroups(Grenade, [Sticky])] }).Build();
        ItemDefinition item = data.Items.ByTechnicalName[Grenade];

        Assert.True(data.QuestTargets.IsItem(item.AssetId, item));
        Assert.True(data.QuestTargets.IsItem(QuestGroups.Ids[Sticky], item));
        Assert.True(data.QuestTargets.IsItem(QuestTargets.Anything, data.Names.HeavyAmmo));
        Assert.False(data.QuestTargets.IsItem(QuestGroups.Ids[Sticky], data.Names.HeavyAmmo));
        Assert.False(data.QuestTargets.IsItem(item.AssetId, data.Names.HeavyAmmo));
    }

    [Fact]
    public void A_part_is_its_own_tags_and_not_the_ones_above_them()
    {
        Assert.True(QuestTargets.IsPart(QuestGroups.Ids[Leg], ["Part.Other", Leg]));
        Assert.True(QuestTargets.IsPart(QuestTargets.Anything, []));
        Assert.False(QuestTargets.IsPart(QuestGroups.Ids[Leg], [Leg + ".Front"]));
    }

    [Fact]
    public void Objects_for_players_on_a_quest_are_told_from_those_everyone_may_use()
    {
        QuestInteraction limited = new("Radio", ["DA_Radio"]);
        QuestInteraction free = new("Search", ["DA_Search"], Limited: false);
        MapData map = Map(content => content with { QuestObjects = [new QuestObject("Cell", "Both", [limited, free]), new QuestObject("Cell", "Free", [free])] });

        QuestObject only = Assert.Single(map.QuestObjects);
        Assert.Equal(("Both", limited), (only.Actor, Assert.Single(only.Interactions)));
        Assert.Equal(["Both", "Free"], map.QuestUses.Select(item => item.Actor));
        Assert.Equal(2, map.QuestUses[0].Interactions.Length);
    }

    [Fact]
    public void Objects_of_older_game_data_are_for_players_on_a_quest()
    {
        QuestInteraction? read = JsonSerializer.Deserialize("""{"component":"Radio","quests":["DA_Radio"]}""", GameDataJsonContext.Default.QuestInteraction);

        Assert.True(read!.Limited);
        Assert.Null(read.Location);
        Assert.Null(read.Interaction);
    }

    [Fact]
    public void An_area_has_its_own_shape_or_that_of_the_named_area_it_is()
    {
        PointOfInterest village = new("Cell", "Village", null, null, default, [], [Cube(0)]);
        MapQuestAreas areas = Map(content => content with
        {
            PointsOfInterest = [village],
            QuestAreas = [new QuestArea("Cell", "Village", ["DA_Village", "DA_Any"]), new QuestArea("Cell", "Trigger", ["DA_Any"], [Cube(1000)])],
        }).QuestAreas;

        Assert.Equal([("Village", true), ("Trigger", false)], areas.Of("DA_Any").Select(area => (area.Actor, area.CountsVisits)));
        MapQuestArea named = Assert.Single(areas.Of("DA_Village"));
        Assert.True(named.Contains(new Vector3D(99, 0, -99)));
        Assert.False(named.Contains(new Vector3D(101, 0, 0)));
        Assert.False(named.Contains(new Vector3D(double.NaN, 0, 0)));
        Assert.Empty(areas.Of("DA_Nowhere"));
    }

    [Fact]
    public void An_area_without_any_shape_is_refused() => Assert.Throws<GameDataException>(() =>
        Map(content => content with { QuestAreas = [new QuestArea("Cell", "Village", ["DA_Village"])] }));

    private static MapData Map(Func<MapContent, MapContent> configure) => new SyntheticGameData().WithMap(configure).Build().Map(GameNames.Maps.Dam);

    // A cube of 100 to each side of a point on the X axis.
    private static LootVolumeHull Cube(double x) => new(
    [
        new LootVolumePlane(new Vector3D(1, 0, 0), x + 100), new LootVolumePlane(new Vector3D(-1, 0, 0), 100 - x),
        new LootVolumePlane(new Vector3D(0, 1, 0), 100), new LootVolumePlane(new Vector3D(0, -1, 0), 100),
        new LootVolumePlane(new Vector3D(0, 0, 1), 100), new LootVolumePlane(new Vector3D(0, 0, -1), 100),
    ]);
}
