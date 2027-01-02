using System.Globalization;
using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Loot;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>
/// <c>loot-spawn.json</c> and <c>loot-contents.json</c>: the shipped files resolve against the extracted game data, and
/// an edited copy that names something the game data does not have, or contradicts itself, is refused. The real-data
/// tests are skipped without <see cref="RealGameData.DirectoryVariable"/>.
/// </summary>
public sealed class LootSettingsContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-loot-settings-" + Guid.NewGuid().ToString("N"));

    private static GameDataSet Data => RealGameData.Data;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    /// <summary>The shipped file names them, so a server whose data has no wrecks or depots yet, or that leaves out the first raid's map, would not start otherwise.</summary>
    [Fact]
    public void The_loot_types_of_wrecks_supply_depots_and_the_first_raid_are_known_without_a_map_that_places_any()
    {
        GameDataSet data = SyntheticGameData.Create();
        Assert.All(data.Maps, map => Assert.Equal((null, null), (map.Husks, map.SupplyDepots)));
        Assert.Subset(LootTags.OfContainers(data).ToHashSet(StringComparer.Ordinal),
            HuskClasses.LootTypes.Concat(CrashedArcClasses.LootTypes).Concat(FrigateContainerClasses.LootTypes).Append(SupplyDepotClasses.LootType)
                .Concat(OnboardingClasses.LootTypes).ToHashSet(StringComparer.Ordinal));
    }

    [Fact]
    public void The_shipped_settings_enable_raider_medical_bags_grenade_crates_backpacks_ammo_boxes_and_weapon_cases_with_loot_pools()
    {
        string[] expectedClasses =
        [
            "/Game/Pioneer/Environment/Props/Raider/MedicalBag_01/BP_SocketContainer_Raider_MedicalBag_01_Lid_A__Dynamic.BP_SocketContainer_Raider_MedicalBag_01_Lid_A__Dynamic_C",
            "/Game/Pioneer/Environment/Props/Raider/GrenadeContainer_01/BP_SocketContainer_Raider_GrenadeContainer_01_Lid_A_Dynamic.BP_SocketContainer_Raider_GrenadeContainer_01_Lid_A_Dynamic_C",
            "/Game/Pioneer/Environment/Props/_Generic/HikingBag/BP_SocketContainer_Raider_Backpack_Dynamic.BP_SocketContainer_Raider_Backpack_Dynamic_C",
            "/Game/Pioneer/Environment/Props/Raider/AmmoBox_01/BP_SocketContainer_Raider_AmmoBox_01_Lid_A_Dynamic.BP_SocketContainer_Raider_AmmoBox_01_Lid_A_Dynamic_C",
            "/Game/Pioneer/Environment/Props/Raider/WeaponCase_01/BP_SocketContainer_Raider_WeaponCase_01_Lid_A_01_Dynamic.BP_SocketContainer_Raider_WeaponCase_01_Lid_A_01_Dynamic_C",
        ];

        JsonArray spawnerClasses = JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedContent.Directory, AresContent.LootSpawnFile)))!["spawnerClasses"]!.AsArray();
        HashSet<string> enabled = spawnerClasses.Select(node => node!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);

        JsonArray typePools = JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedContent.Directory, AresContent.LootContentsFile)))!["typePools"]!.AsArray();
        HashSet<string> pooled = typePools
            .SelectMany(pool => pool?["classes"]?.AsArray() ?? [])
            .Select(node => node!.GetValue<string>())
            .ToHashSet(StringComparer.Ordinal);

        foreach (string classPath in expectedClasses)
        {
            Assert.True(LootContainerSupport.IsSupported(classPath), $"Expected {classPath} to be supported.");
            Assert.Contains(classPath, enabled);
            Assert.Contains(classPath, pooled);
        }
    }

    [RealDataFact]
    public void The_shipped_loot_settings_resolve_against_the_game_data()
    {
        LootSpawnSettings spawn = ShippedContent.Value.LootSpawn(Data);
        LootContentSettings contents = ShippedContent.Value.LootContents(Data);

        Assert.True(spawn.GroupCaps);
        Assert.True(spawn.Limiters);
        // Every container type rolls the chance of its nearest tag the file lists (itself or a parent; the root tag is
        // listed, so none is left without one), ignoring case.
        JsonObject chances = JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedContent.Directory, AresContent.LootSpawnFile)))!["chances"]!.AsObject();
        Assert.True(chances.ContainsKey("Socket.LootContainer"));
        Assert.All(Data.Loot.ContainerTypes, type =>
        {
            Assert.Equal(NearestListed(chances, type.Tag), spawn.Chance(type.Tag));
            Assert.InRange(spawn.Chance(type.Tag), double.Epsilon, 1);
            Assert.Equal(spawn.Chance(type.Tag), spawn.Chance(type.Tag.ToUpperInvariant()));
        });
        Assert.Equal(1, spawn.Multiplier(PointOfInterestLootValue.Unknown));
        Assert.Equal(1, spawn.Multiplier(PointOfInterestLootValue.Low));
        Assert.Equal(["Common", "Uncommon", "Rare", "Epic", "Recyclables", "Trinkets", "Other"], contents.Tiers.Select(tier => tier.Name));
        Assert.Equal("Common", contents.FirstStackTier);
        Assert.NotEmpty(contents.TablePools);
        Assert.NotEmpty(contents.TypePools);
        Assert.Equal(0.082, spawn.LooseChance("Socket.Loot.Console"));
        Assert.Equal(0.004, spawn.LooseChance("Socket.Loot.Nature.Pine"));
        Assert.Equal(0, spawn.LooseChance("Socket.LootContainer.Tech"));
        Assert.Equal(new LootRange(1, 2), contents.LooseItems.Amount);
        Assert.Equal(["Supplies", "Medical", "Tables"], contents.LooseItems.Pools.Select(pool => pool.Name));
    }

    [RealDataFact]
    public void The_shipped_defaults_for_what_the_game_data_leaves_unset_are_the_official_ones()
    {
        LootSpawnSettings spawn = ShippedContent.Value.LootSpawn(Data);

        Assert.Equal(2, spawn.MaxPerGroup);
        Assert.Equal(new LootLimiterDefaults(LootLimiterShape.Sphere, 1000, true, 0), spawn.LimiterDefaults);
        Assert.Equal(1, spawn.SpawnerCount);
        Assert.Equal([new LootTargetStacks(2, 2), new LootTargetStacks(3, 3)], ShippedContent.Value.LootContents(Data).TargetStacks);
    }

    [RealDataFact]
    public void The_shipped_spawner_classes_are_classes_the_dam_spawners_draw_or_buried_ones_of_any_map()
    {
        HashSet<string> drawn = [.. RealGameData.Dam.DynamicLootSpawners.SelectMany(spawner => spawner.Classes).Select(entry => entry.Class)];
        HashSet<string> buried = [.. Data.BuriedLoot?.Containers.Select(container => container.Class) ?? []];
        ILookup<bool, string> enabled = ShippedContent.Value.LootSpawn(Data).SpawnerClasses.ToLookup(BuriedLootClasses.IsContainer);

        Assert.NotEmpty(enabled[false]);
        Assert.All(enabled[false], path => Assert.Contains(path, drawn));
        Assert.SkipWhen(buried.Count == 0, "the game data is older than the buried loot");
        Assert.Equal(buried.Order(StringComparer.Ordinal), enabled[true].Order(StringComparer.Ordinal));
    }

    [RealDataFact]
    public void Beachcombing_buries_loot_everywhere_and_no_other_raid_does()
    {
        LootSpawnSettings regular = ShippedContent.Value.LootSpawn(Data);

        Assert.False(regular.BuriesAll);
        Assert.All(Data.MapConditions, condition => Assert.Equal(condition.Key == "BuriedTreasure", regular.Under(condition.Value).BuriesAll));
    }

    [RealDataTheory]
    [InlineData(AresContent.LootSpawnFile, "chances/Socket.Nope", "0.1", "chances: no container has the tag Socket.Nope or a tag below it")]
    [InlineData(AresContent.LootSpawnFile, "chances/Socket.LootContainer", "1.5", "the chance of Socket.LootContainer must be from 0 to 1")]
    [InlineData(AresContent.LootSpawnFile, "chances/Socket.LootContainer", "-0.1", "the chance of Socket.LootContainer must be from 0 to 1")]
    [InlineData(AresContent.LootSpawnFile, "chances/socket.lootcontainer", "0.5", "chances lists socket.lootcontainer twice")]
    [InlineData(AresContent.LootSpawnFile, "conditionChances/Nope", "{}", "conditionChances: Nope needs chances and must be a map condition of the game data")]
    [InlineData(AresContent.LootSpawnFile, "conditionChances/BirdCity/Socket.Nope", "0.1", "conditionChances of BirdCity: no container has the tag Socket.Nope or a tag below it")]
    [InlineData(AresContent.LootSpawnFile, "conditionChances/BirdCity/Socket.LootContainer", "1.5", "the chance of Socket.LootContainer must be from 0 to 1")]
    [InlineData(AresContent.LootSpawnFile, "areaMultipliers/Huge", "2", "areaMultipliers: Huge is not a loot value")]
    [InlineData(AresContent.LootSpawnFile, "areaMultipliers/high", "2", "areaMultipliers: high is not a loot value")]
    [InlineData(AresContent.LootSpawnFile, "areaMultipliers/High", "-1", "areaMultipliers: the factor of High must be 0 or more")]
    [InlineData(AresContent.LootSpawnFile, "spawnerClasses[0]", "\"/Game/Nope.Nope_C\"", "spawnerClasses: the game data has no container class /Game/Nope.Nope_C")]
    [InlineData(AresContent.LootSpawnFile, "allBuriedLoot[0]", "\"Nope\"", "allBuriedLoot must list map conditions of the game data")]
    [InlineData(AresContent.LootContentsFile, "excludedDropTags[0]", "\"Item.Drop.Nope\"", "excludedDropTags: no item has the drop tag Item.Drop.Nope or a tag below it")]
    [InlineData(AresContent.LootContentsFile, "tiers[1]/name", "\"Common\"", "tiers lists Common twice")]
    [InlineData(AresContent.LootContentsFile, "tiers[0]/dropTag", "\"Item.Drop.Nope\"", "tier Common: no item has the drop tag Item.Drop.Nope or a tag below it")]
    [InlineData(AresContent.LootContentsFile, "tiers[0]/weight", "-1", "the weight of tier Common must be 0 or more")]
    [InlineData(AresContent.LootContentsFile, "tiers[2]/areaMultipliers/Huge", "2", "tier Rare: Huge is not a loot value")]
    [InlineData(AresContent.LootContentsFile, "tiers[2]/areaMultipliers/High", "-1", "tier Rare: the factor of High must be 0 or more")]
    [InlineData(AresContent.LootContentsFile, "tiers[6]/dropTag", "\"Item.Drop.Type.Ammo\"", "tiers must hold exactly one tier without a dropTag")]
    [InlineData(AresContent.LootContentsFile, "tiers[0]/dropTag", "null", "tiers must hold exactly one tier without a dropTag")]
    [InlineData(AresContent.LootContentsFile, "firstStackTier", "\"Legendary\"", "firstStackTier Legendary is not a tier")]
    [InlineData(AresContent.LootContentsFile, "tablePools[0]/tag", "\"Socket.Nope\"", "table pool Tech: no container has the tag Socket.Nope or a tag below it")]
    [InlineData(AresContent.LootContentsFile, "tablePools[1]/tag", "\"socket.lootcontainer.tech\"", "two table pools have the tag socket.lootcontainer.tech")]
    [InlineData(AresContent.LootContentsFile, "tablePools[0]/tables[0]", "\"StaticValueLootTable_Nope\"", "table pool Tech: the game data has no loot table StaticValueLootTable_Nope")]
    [InlineData(AresContent.LootContentsFile, "tablePools[0]/stacks", """{ "min": 0, "max": 1 }""", "table pool Tech stacks must have 1 <= min <= max")]
    [InlineData(AresContent.LootContentsFile, "tablePools[0]/stacks", """{ "min": 3, "max": 2 }""", "table pool Tech stacks must have 1 <= min <= max")]
    [InlineData(AresContent.LootContentsFile, "extraStack/chance", "1.5", "the extra stack's chance must be from 0 to 1")]
    [InlineData(AresContent.LootContentsFile, "extraStack/chance", "-0.5", "the extra stack's chance must be from 0 to 1")]
    [InlineData(AresContent.LootContentsFile, "extraStack/entries[0]/dropTag", "\"Item.Drop.Nope\"", "the extra stack: no item has the drop tag Item.Drop.Nope or a tag below it")]
    [InlineData(AresContent.LootContentsFile, "extraStack/entries[0]/amount", """{ "min": 5, "max": 4 }""", "the extra stack: the amount of Item.Drop.Type.Ammo must have 1 <= min <= max")]
    [InlineData(AresContent.LootContentsFile, "extraStack/entries[0]/amount", """{ "min": 0, "max": 4 }""", "the extra stack: the amount of Item.Drop.Type.Ammo must have 1 <= min <= max")]
    [InlineData(AresContent.LootContentsFile, "typePools[0]/classes[0]", "\"/Game/Nope.Nope_C\"", "type pool RaiderAmmo: the game data has no container class /Game/Nope.Nope_C")]
    [InlineData(AresContent.LootContentsFile, "typePools[4]/tags[0]", "\"Socket.Nope\"", "type pool RaiderWeapons: no container has the tag Socket.Nope or a tag below it")]
    [InlineData(AresContent.LootContentsFile, "typePools[0]/stacks", """{ "min": 0, "max": 3 }""", "type pool RaiderAmmo stacks must have 1 <= min <= max")]
    [InlineData(AresContent.LootContentsFile, "typePools[0]/entries[0]/weight", "-1", "type pool RaiderAmmo: the weight of Item.Drop.Type.Ammo must be 0 or more")]
    [InlineData(AresContent.LootContentsFile, "typePools[3]/entries[0]/excludedDropTags[0]", "\"Item.Drop.Nope\"", "type pool RaiderWeaponsHigh: no item has the drop tag Item.Drop.Nope or a tag below it")]
    [InlineData(AresContent.LootContentsFile, "typePools[3]/entries[3]/durability", """{ "min": 60, "max": 101 }""", "type pool RaiderWeaponsHigh: the durability of Item.Drop.Type.Equipment.Weapon.Firearm must be at most 100 percent")]
    [InlineData(AresContent.LootContentsFile, "typePools[3]/entries[3]/durability", """{ "min": 0, "max": 60 }""", "type pool RaiderWeaponsHigh: the durability of Item.Drop.Type.Equipment.Weapon.Firearm must have 1 <= min <= max")]
    [InlineData(AresContent.LootContentsFile, "typePools[3]/entries[3]/ammo", """{ "min": 0, "max": 5 }""", "type pool RaiderWeaponsHigh: the ammo of Item.Drop.Type.Equipment.Weapon.Firearm must have 1 <= min <= max")]
    [InlineData(AresContent.LootSpawnFile, "maxPerGroup", "-1", "maxPerGroup must be 0 or more")]
    [InlineData(AresContent.LootSpawnFile, "spawnerCount", "0", "spawnerCount must be 1 or more")]
    [InlineData(AresContent.LootSpawnFile, "limiterDefaults/shape", "\"Cone\"", "limiterDefaults: Cone is not a limiter shape")]
    [InlineData(AresContent.LootSpawnFile, "limiterDefaults/shape", "\"1\"", "limiterDefaults: 1 is not a limiter shape")]
    [InlineData(AresContent.LootSpawnFile, "limiterDefaults/radius", "-1", "limiterDefaults: radius and limit must be 0 or more")]
    [InlineData(AresContent.LootSpawnFile, "limiterDefaults/limit", "-1", "limiterDefaults: radius and limit must be 0 or more")]
    [InlineData(AresContent.LootContentsFile, "targetStacks", "[]", "targetStacks must list at least one target")]
    [InlineData(AresContent.LootContentsFile, "targetStacks[0]/target", "0", "targetStacks must list at least one target, each of 1 or more stacks")]
    [InlineData(AresContent.LootContentsFile, "targetStacks[0]/weight", "-1", "the weight of 2 target stacks must be 0 or more")]
    [InlineData(AresContent.LootSpawnFile, "looseChances/Socket.LootContainer", "0.1", "looseChances: no loose item socket has the tag Socket.LootContainer or a tag below it")]
    [InlineData(AresContent.LootSpawnFile, "looseChances/Socket.Loot", "2", "the chance of Socket.Loot must be from 0 to 1")]
    [InlineData(AresContent.LootSpawnFile, "looseChances/socket.loot", "0.5", "looseChances lists socket.loot twice")]
    [InlineData(AresContent.LootContentsFile, "singleItemShares/StaticValueLootTable_Nope", "{}", "singleItemShares: the game data has no loot table StaticValueLootTable_Nope")]
    [InlineData(AresContent.LootContentsFile, "singleItemShares/StaticValueLootTable_BuriedTresureSingleItems_Blizzard/DA_Item_HeavyAmmo", "0.1",
        "the loot table StaticValueLootTable_BuriedTresureSingleItems_Blizzard has no item DA_Item_HeavyAmmo")]
    [InlineData(AresContent.LootContentsFile, "singleItemShares/StaticValueLootTable_BuriedTresureSingleItems_Blizzard/DA_Item_Salvage_BlizzardKeyItem", "1.5",
        "the share of DA_Item_Salvage_BlizzardKeyItem must be from 0 to 1")]
    [InlineData(AresContent.LootContentsFile, "singleItemShares/StaticValueLootTable_BuriedTresureSingleItems_Blizzard/DA_Item_Salvage_CatBed_01", "0.98",
        "the shares of StaticValueLootTable_BuriedTresureSingleItems_Blizzard must add up to 1 at most")]
    [InlineData(AresContent.LootContentsFile, "looseItems/tables[0]", "\"StaticValueLootTable_Nope\"", "looseItems: the game data has no loot table StaticValueLootTable_Nope")]
    [InlineData(AresContent.LootContentsFile, "looseItems/amount", """{ "min": 0, "max": 2 }""", "looseItems amount must have 1 <= min <= max")]
    [InlineData(AresContent.LootContentsFile, "looseItems/pools[0]/tags[0]", "\"Socket.LootContainer.Tech\"", "loose item pool Supplies: no loose item socket has the tag Socket.LootContainer.Tech or a tag below it")]
    [InlineData(AresContent.LootContentsFile, "looseItems/pools[1]/tags[0]", "\"socket.loot.console\"", "loose item pools list the tag socket.loot.console twice")]
    [InlineData(AresContent.LootContentsFile, "looseItems/pools[0]/tableWeight", "-1", "loose item pool Supplies: tableWeight must be 0 or more")]
    [InlineData(AresContent.LootContentsFile, "looseItems/pools[0]/entries[0]/dropTag", "\"Item.Drop.Nope\"", "loose item pool Supplies: no item has the drop tag Item.Drop.Nope or a tag below it")]
    public void An_edit_the_game_data_or_the_file_itself_contradicts_is_refused_naming_the_problem(string file, string path, string value, string expected)
    {
        AresContent content = Load(file, path, value);

        AresContentException error = Assert.Throws<AresContentException>(() =>
        {
            _ = content.LootSpawn(Data);
            _ = content.LootContents(Data);
        });
        Assert.StartsWith(Path.Combine(_directory, file) + ": ", error.Message, StringComparison.Ordinal);
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AresContent.LootSpawnFile, "extra", "1")]
    [InlineData(AresContent.LootSpawnFile, "groupCaps", "null")]
    [InlineData(AresContent.LootSpawnFile, "limiterDefaults", "null")]
    [InlineData(AresContent.LootSpawnFile, "limiterDefaults/shape", "1")]
    [InlineData(AresContent.LootContentsFile, "targetStacks", "null")]
    [InlineData(AresContent.LootSpawnFile, "chances/Socket.LootContainer", "\"0.5\"")]
    [InlineData(AresContent.LootContentsFile, "extra", "1")]
    [InlineData(AresContent.LootContentsFile, "tiers", "null")]
    [InlineData(AresContent.LootContentsFile, "tiers[0]/chance", "1")]
    [InlineData(AresContent.LootContentsFile, "tablePools[0]/stacks", """{ "min": 1, "max": 2, "mean": 1 }""")]
    [InlineData(AresContent.LootContentsFile, "extraStack/entries[0]/count", "1")]
    [InlineData(AresContent.LootContentsFile, "typePools[0]/stacks", """{ "min": 1 }""")]
    [InlineData(AresContent.LootSpawnFile, "looseChances", "null")]
    [InlineData(AresContent.LootContentsFile, "looseItems/pools[0]/weight", "1")]
    public void A_file_with_an_unknown_missing_or_mistyped_member_is_refused_when_loaded(string file, string path, string value)
    {
        Write(file, path, value);

        Assert.Contains($"{file} is not valid content", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AresContent.LootSpawnFile, "conditionChances/BirdCity")]
    [InlineData(AresContent.LootSpawnFile, "spawnerClasses[0]")]
    [InlineData(AresContent.LootSpawnFile, "allBuriedLoot[0]")]
    [InlineData(AresContent.LootContentsFile, "excludedDropTags[0]")]
    [InlineData(AresContent.LootContentsFile, "tiers[0]")]
    [InlineData(AresContent.LootContentsFile, "tablePools[0]/tables[0]")]
    [InlineData(AresContent.LootContentsFile, "extraStack/entries[0]")]
    [InlineData(AresContent.LootContentsFile, "typePools[0]")]
    [InlineData(AresContent.LootContentsFile, "typePools[0]/classes[0]")]
    [InlineData(AresContent.LootContentsFile, "typePools[3]/entries[0]/excludedDropTags[0]")]
    [InlineData(AresContent.LootContentsFile, "targetStacks[0]")]
    [InlineData(AresContent.LootContentsFile, "singleItemShares/StaticValueLootTable_BuriedTresureSingleItems_Blizzard")]
    public void A_file_with_a_null_entry_is_refused_when_loaded_naming_its_place(string file, string path)
    {
        Write(file, path, "null");

        string message = Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message;
        Assert.Contains($"{file}: {path.Replace('/', '.')} must not be null", message, StringComparison.Ordinal);
    }

    private AresContent Load(string file, string path, string value)
    {
        Write(file, path, value);
        return AresContent.Load(_directory);
    }

    // Sets one member of a file in a copy of the shipped content. The path's steps are separated by '/' (tags hold
    // dots); a step ending in [n] picks the n-th entry of a list.
    private void Write(string file, string path, string value)
    {
        ShippedContent.CopyTo(_directory);
        string target = Path.Combine(_directory, file);
        JsonNode root = JsonNode.Parse(File.ReadAllText(target))!;
        string[] steps = path.Split('/');
        JsonNode parent = steps[..^1].Aggregate(root, Step);

        JsonNode? node = JsonNode.Parse(value);
        string last = steps[^1];
        if (Index(last) is ({ } name, { } index))
        {
            parent[name]![index] = node;
        }
        else
        {
            parent[last] = node;
        }

        File.WriteAllText(target, root.ToJsonString());
    }

    // The chance of the tag or its nearest parent among the listed ones, compared without case.
    private static double NearestListed(JsonObject chances, string tag)
    {
        for (string current = tag; ; current = current[..current.LastIndexOf('.')])
        {
            if (chances.FirstOrDefault(entry => string.Equals(entry.Key, current, StringComparison.OrdinalIgnoreCase)).Value is { } chance)
            {
                return chance.GetValue<double>();
            }
        }
    }

    private static JsonNode Step(JsonNode node, string step) => Index(step) is ({ } name, { } index) ? node[name]![index]! : node[step]!;

    // The member name and list index of a step "name[n]", or nulls for a plain member.
    private static (string? Name, int? Index) Index(string step)
    {
        int open = step.IndexOf('[', StringComparison.Ordinal);
        return open < 0 ? (null, null) : (step[..open], int.Parse(step[(open + 1)..^1], CultureInfo.InvariantCulture));
    }
}
