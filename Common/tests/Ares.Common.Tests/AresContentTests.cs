using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game;

namespace Ares.Common.Tests;

/// <summary>The ARES content: the shipped content folder and edited copies of it.</summary>
public sealed partial class AresContentTests : IDisposable
{
    // The start of a costPackage that lists an item, up to the amount of its first one.
    [GeneratedRegex("""("costPackage":\s*\{\s*"costItems":\s*\[\s*\{\s*"gameAssetId":\s*-?\d+,\s*"amount":\s*)""")]
    private static partial Regex FirstShownAmount();

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-content-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_content_loads_with_the_stash_chain_and_equipment_places()
    {
        AresContent content = ShippedContent.Value;

        Assert.Equal(Path.GetFullPath(ShippedContent.Directory), content.Directory);
        Assert.Equal(content.Stash.FirstContainerAssetId, content.Stash.Tiers[0].GameAssetId);
        Assert.Equal(Enumerable.Range(0, 12).Select(tier => 64L + (24 * tier)), content.Stash.Tiers.Select(tier => ((ItemSlotArray)tier.SlotConfig!).NumberOfSlots));
        Assert.Equal(12, content.Stash.Tiers.Count);
        Assert.Equal(content.Loadout.FrameBranches.Order(), content.Loadout.Branches.All.Order());
        Assert.NotEmpty(content.TraderOffers);
        Assert.NotEmpty(content.RecycleOutputs);
        Assert.All(content.QualityLevels.Values, level => Assert.InRange(level, 1, 7));
    }

    [Fact]
    public void An_edited_file_is_what_the_content_folder_loads()
    {
        OfferDescription offer = ShippedContent.Value.TraderOffers[0] with
        {
            Cost = new ItemAmountsOfferCost([new ItemAssetAmount(1, 99)]),
            CostPackage = new OfferCostPackage([new OfferCostItem(1, 99, 1)]),
        };
        Write(AresContent.TraderOffersFile, JsonSerializer.Serialize(new[] { offer }, BackendJson.Options));

        AresContent content = AresContent.Load(_directory);

        Assert.Equal(_directory, content.Directory);
        Assert.Equal(99, Assert.IsType<ItemAmountsOfferCost>(Assert.Single(content.TraderOffers).Cost).ItemAmounts[0].Amount);
        Assert.Equal(Json(ShippedContent.Value.Stash.Definitions), Json(content.Stash.Definitions));
        Assert.Equal(Json(ShippedContent.Value.Loadout.Definitions), Json(content.Loadout.Definitions));
        Assert.Equal(ShippedContent.Value.RecycleOutputs.Count, content.RecycleOutputs.Count);
    }

    [Theory]
    [InlineData("trader-offer.json", "[]", "not a content file")]
    [InlineData(AresContent.TraderOffersFile, "[{]", "trader-offers.json is not valid content")]
    [InlineData(AresContent.QualityLevelsFile, "{\"DA_Item_Unknown\": -1}", "must be zero or more")]
    [InlineData(AresContent.RecyclingFile, "[{\"gameAssetId\": 1, \"outputs\": [], \"extra\": 0}]", "is not valid content")]
    [InlineData(AresContent.RecyclingFile, "[{\"gameAssetId\": 1, \"outputs\": []}]", "must give at least one item")]
    [InlineData(AresContent.StashFile, "{\"stashSlot\": 1, \"firstContainer\": 2, \"bonusStashSlot\": 3, \"firstBonusContainer\": 4, \"definitions\": []}", "stashSlot 1 must be defined")]
    [InlineData(AresContent.UnlockItemsFile, "[{\"gameAssetId\": 1, \"itemType\": \"OnlineItem\", \"maxAmount\": 5, \"stackable\": true, \"unique\": true, \"tags\": [], \"groupIDs\": []}]",
        "item 1 must be unique, not stackable, at most 1")]
    public void A_content_folder_with_an_unknown_or_invalid_file_is_refused(string file, string text, string expected)
    {
        Write(file, text);

        Assert.Contains(expected, Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-86400, 5, "must have a stock")]
    [InlineData(-1, 0, "must have a stock")]
    [InlineData(86400, -1, "must have a stock")]
    public void A_limited_offer_needs_a_stock_and_a_refresh_interval(long refreshInterval, long maxAmount, string expected)
    {
        OfferDescription offer = ShippedContent.Value.TraderOffers[0] with { Limited = new OfferLimit(refreshInterval, maxAmount) };
        Write(AresContent.TraderOffersFile, JsonSerializer.Serialize(new[] { offer }, BackendJson.Options));

        Assert.Contains(expected, Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stock_without_a_refresh_interval_lasts_for_good()
    {
        OfferDescription offer = ShippedContent.Value.TraderOffers[0] with { Limited = new OfferLimit(0, 5) };
        Write(AresContent.TraderOffersFile, JsonSerializer.Serialize(new[] { offer }, BackendJson.Options));

        Assert.Equal(new OfferLimit(0, 5), Assert.Single(AresContent.Load(_directory).TraderOffers).Limited);
    }

    [Fact]
    public void The_shipped_stash_has_a_Bonus_stash_chain_paid_in_scrap_value()
    {
        StashContent stash = ShippedContent.Value.Stash;

        Assert.True(stash.BonusTiers.Count >= 2);
        Assert.Equal(stash.FirstBonusContainerAssetId, stash.BonusTiers[0].GameAssetId);
        Assert.All(stash.BonusTiers.SkipLast(1), tier => Assert.IsType<ItemScrapValueOfferCost>(tier.Upgrade!.Cost));
        Assert.Contains(stash.Definitions, definition => definition.GameAssetId == stash.BonusSlotAssetId);
    }

    [Fact]
    public void The_shipped_limited_offers_restock_daily_and_require_only_shipped_unlock_items()
    {
        AresContent content = ShippedContent.Value;
        HashSet<long> unlocks = [.. content.UnlockItems.Select(item => item.GameAssetId)];

        OfferDescription[] limited = [.. content.TraderOffers.Where(offer => offer.Limited.MaxAmount > 0)];

        Assert.NotEmpty(limited);
        Assert.All(limited, offer =>
        {
            Assert.Equal(86400, offer.Limited.RefreshInterval);
            Assert.All(offer.RequiredItems, required => Assert.Contains(required.ItemGameAssetId, unlocks));
        });
        Assert.Contains(limited, offer => offer.RequiredItems.Count == 1);
    }

    [Theory]
    [InlineData(AresContent.TraderOffersFile)]
    [InlineData(AresContent.EnvoyOffersFile)]
    [InlineData(AresContent.WorkshopFile)]
    public void A_price_shown_that_is_not_the_price_paid_is_refused(string file)
    {
        // Shows far more than the cost beside it asks for.
        string text = File.ReadAllText(Path.Combine(ShippedContent.Directory, file));
        Write(file, FirstShownAmount().Replace(text, "${1}100000", 1));

        string message = Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message;
        Assert.Contains(file, message, StringComparison.Ordinal);
        Assert.Contains("costPackage", message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_order_and_parts_of_the_items_in_a_price_do_not_matter_but_a_scrap_value_is_shown_without_items()
    {
        AresContent content = ShippedContent.Value;
        OfferDescription several = content.EnvoyWeeks.SelectMany(week => week.Offers).First(offer => offer.CostPackage.CostItems.Count > 1);
        OfferCostItem[] parts = [.. several.CostPackage.CostItems.Select(item => item with { Amount = item.Amount - 1 }), .. several.CostPackage.CostItems.Reverse().Select(item => item with { Amount = 1 })];
        OfferDescription turned = several with { OfferId = 1, CostPackage = new OfferCostPackage(parts) };
        Write(AresContent.TraderOffersFile, Json(new[] { turned }));
        Assert.Equal(1, Assert.Single(AresContent.Load(_directory).TraderOffers).OfferId);

        OfferDescription scrap = content.EnvoyWeeks.SelectMany(week => week.Offers).First(offer => offer.Cost is ItemScrapValueOfferCost);
        Write(AresContent.TraderOffersFile, Json(new[] { scrap with { OfferId = 2, CostPackage = several.CostPackage } }));
        Assert.Contains("offer 2 ", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [RealDataFact]
    public void The_shipped_files_pass_the_check_and_a_misspelt_firearm_is_refused()
    {
        GameDataSet data = RealGameData.Data;
        LoadoutDefinitions items = ShippedContent.Value.ItemDefinitions(data);
        ShippedContent.Value.CheckItems(data, items);

        Write(AresContent.BulletImpactsFile, File.ReadAllText(Path.Combine(ShippedContent.Directory, AresContent.BulletImpactsFile))
            .Replace(GameNames.Items.FerroI, GameNames.Items.FerroI + "_Typo", StringComparison.Ordinal));
        string message = Assert.Throws<AresContentException>(() => AresContent.Load(_directory).CheckItems(data, items)).Message;
        Assert.Contains($"{AresContent.BulletImpactsFile}: the game data has no firearm {GameNames.Items.FerroI}_Typo", message, StringComparison.Ordinal);

        // The start of a name stands for the firearms made from it.
        Write(AresContent.BulletImpactsFile, """{"default": "small", "firearms": {"DA_Item_Pistol": "medium"}}""");
        AresContent.Load(_directory).CheckItems(data, items);
    }

    [Fact]
    public void A_missing_content_folder_is_refused()
    {
        Assert.Contains("does not exist", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
        Assert.Contains("No ARES content folder", Assert.Throws<AresContentException>(() => AresContent.Load(null)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_content_folder_missing_a_file_is_refused()
    {
        ShippedContent.CopyTo(_directory);
        File.Delete(Path.Combine(_directory, AresContent.TraderOffersFile));

        Assert.Contains($"has no {AresContent.TraderOffersFile}", Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AresContent.FreeLoadoutFile, "kits[0].backpack[0]")]
    [InlineData(AresContent.LootRulesFile, "rules[0]")]
    [InlineData(AresContent.TraderOffersFile, "[0]")]
    [InlineData(AresContent.ScrappyFile, "levels[0]")]
    public void A_null_entry_in_a_content_list_is_refused_with_the_file_and_path(string file, string expectedPath)
    {
        JsonNode root = JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedContent.Directory, file)))!;
        switch (file)
        {
            case AresContent.FreeLoadoutFile:
                root["kits"]![0]!["backpack"]![0] = null;
                break;
            case AresContent.LootRulesFile:
                root["rules"] = new JsonArray { null };
                break;
            case AresContent.TraderOffersFile:
                root[0] = null;
                break;
            case AresContent.ScrappyFile:
                root["levels"]![0] = null;
                break;
        }

        Write(file, root.ToJsonString());

        string message = Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message;
        Assert.Contains($"{file}: {expectedPath} must not be null", message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_null_entry_in_a_named_group_is_refused_with_the_file_and_path()
    {
        JsonObject root = JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedContent.Directory, AresContent.CosmeticSeedFile)))!.AsObject();
        JsonObject look = root["look"]!.AsObject();
        string firstKey = look.First().Key;
        look[firstKey] = null;
        Write(AresContent.CosmeticSeedFile, root.ToJsonString());

        string message = Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message;
        Assert.Contains($"{AresContent.CosmeticSeedFile}: look.{firstKey} must not be null", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("unlockObjective")]
    [InlineData("unlockQuest")]
    public void A_null_in_place_of_a_default_is_refused_with_the_file_and_path(string member)
    {
        JsonNode root = JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedContent.Directory, AresContent.CodexFile)))!;
        root["categories"]![0]!["subCategories"]![0]!["entries"]![0]!["blocks"]![0]!["textEntries"]![0]![member] = null;
        Write(AresContent.CodexFile, root.ToJsonString());

        string message = Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message;
        Assert.Contains($"{AresContent.CodexFile}: categories[0].subCategories[0].entries[0].blocks[0].textEntries[0].{member} must not be null", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Null_entries_in_lists_declared_nullable_still_load()
    {
        JsonObject root = JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedContent.Directory, AresContent.MapConditionsFile)))!.AsObject();
        JsonObject maps = root["maps"]!.AsObject();
        JsonObject rotations = maps.First().Value!.AsObject();
        rotations["regular"]!.AsArray().Insert(0, null);
        Write(AresContent.MapConditionsFile, root.ToJsonString());

        AresContent content = AresContent.Load(_directory);
        Assert.Contains(null, content.MapConditions.Maps.First().Value.Regular);
    }

    // Writes a file into a copy of the shipped content.
    private void Write(string file, string text)
    {
        if (!Directory.Exists(_directory))
        {
            ShippedContent.CopyTo(_directory);
        }

        File.WriteAllText(Path.Combine(_directory, file), text);
    }

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, BackendJson.Options);
}
