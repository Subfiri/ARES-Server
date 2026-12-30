using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Testing;
using Ares.Host.Services.Content;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;

namespace Ares.Host.Tests;

/// <summary>Real-data tier: Host serves the definitions of the game data and the default content with its offers and unlock items.</summary>
public sealed class ServedGameDataTests
{
    [RealDataFact]
    public void Host_serves_the_definitions_of_the_default_content_and_holds_the_extracted_zipline()
    {
        InventoryCatalog catalog = TestCatalog.Real;
        StashUpgradePrices prices = StashUpgradePrices.Of(ShippedContent.Value.Stash);
        IReadOnlyList<ItemDescription> tiers = ShippedContent.Value.Stash.Tiers;
        Dictionary<long, ItemUpgradeDescription> upgrades = tiers.Zip(prices.Coins).ToDictionary(pair => pair.First.GameAssetId, pair => pair.First.Upgrade! with
        {
            CostPackage = new OfferCostPackage([new OfferCostItem(TestCatalog.Data.Names.Coins.AssetId, pair.Second, 1.0)]),
            Cost = new ItemAmountsOfferCost([new ItemAssetAmount(TestCatalog.Data.Names.Coins.AssetId, pair.Second)]),
        });
        GameDataResponse expected = BackendContent.GameData([.. ShippedContent.Value.Quests.Select(quest => quest.Description)], [.. ShippedContent.Value.TraderOffers, .. ShippedContent.Value.WorkshopOffers, .. ShippedContent.Value.Scrappy.Offers,
                .. ShippedContent.Value.FieldCrafting.Recipes, .. ShippedContent.Value.FieldCrafting.Salvages, .. catalog.EnvoyOffers(DateTimeOffset.UnixEpoch)],
            ShippedContent.Value.ItemDefinitions(TestCatalog.Data).All.Select(definition =>
                upgrades.TryGetValue(definition.GameAssetId, out ItemUpgradeDescription? upgrade) ? definition with { Upgrade = upgrade } : definition)
            .Concat(CosmeticDescriptions.Of(TestCatalog.Data.Cosmetics)).Concat(EmoteDescriptions.Of(TestCatalog.Data.Emotes)).Concat(ShippedContent.Value.UnlockItems).Concat(ShippedContent.Value.RecipeUnlocks)
            .Concat(ShippedContent.Value.Workshop.Definitions).Concat(ShippedContent.Value.Scrappy.Definitions).Concat(catalog.Skills.Descriptions),
            new LevelTracks(ShippedContent.Value.Experience.Levels, TestCatalog.Data.Experience.ItemAssetId, catalog.Skills.LevelReward), catalog.Skills.Tree.Table);
        ItemDefinition zipline = TestCatalog.Data.Names.Zipline;
        GameDataResponse served = catalog.GameData(DateTimeOffset.UnixEpoch);

        // Every_upgrade_and_repair_is_served_with_its_price covers the workshop's part of each item.
        Assert.Equal(Json(expected), Json(served with
        {
            ItemDescriptions = new ItemDescriptionTable([
                .. served.ItemDescriptions.ItemDescriptions.Select(item => item with
                {
                    Upgrade = ShippedContent.Value.ItemUpgrades.ContainsKey(item.GameAssetId) ? null : item.Upgrade,
                    Upgrades = null,
                    Repair = null,
                }),
            ]),
        }));
        Assert.Contains(catalog.GameData(DateTimeOffset.UnixEpoch).ItemDescriptions.ItemDescriptions, item => item.GameAssetId == zipline.AssetId);
        Assert.Contains(zipline.TechnicalName, catalog.ItemNames);
        Assert.True(catalog.Items.SupportsCarriedItem(zipline.AssetId));
    }

    [RealDataFact]
    public void Every_upgrade_and_repair_is_served_with_its_price()
    {
        AresContent content = ShippedContent.Value;
        ItemDescription[] served = [.. TestCatalog.Real.GameData(DateTimeOffset.UnixEpoch).ItemDescriptions.ItemDescriptions];

        Assert.Equal(content.ItemUpgrades.Keys.Concat(content.Workshop.Definitions.Concat(content.Scrappy.Definitions).Where(station => station.Upgrade is not null).Select(station => station.GameAssetId)).Order(),
            served.Where(item => item.Upgrades is not null).Select(item => item.GameAssetId).Order());
        Assert.All(served.Where(item => item.Upgrades is not null), item => Assert.Equal(Json(item.Upgrades![0]), Json(item.Upgrade)));
        Assert.All(content.ItemUpgrades.Values, row => Assert.Equal(Json(row.Upgrades), Json(served.Single(item => item.GameAssetId == row.GameAssetId).Upgrades!.Select(upgrade =>
            new ItemUpgradeOption(upgrade.NextItemGameAssetId, Assert.IsType<ItemAmountsOfferCost>(upgrade.Cost).ItemAmounts,
                upgrade.Requirements.ItemRequirements.Count == 0 ? null : upgrade.Requirements.ItemRequirements)))));
        Assert.All(served.SelectMany(item => item.Upgrades ?? []), upgrade => Assert.Equal(Assert.IsType<ItemAmountsOfferCost>(upgrade.Cost).ItemAmounts, Prices(upgrade.CostPackage)));
        Assert.Equal(content.ItemRepairs.Keys.Order(), served.Where(item => item.Repair is not null).Select(item => item.GameAssetId).Order());
        Assert.All(content.ItemRepairs.Values, row =>
        {
            ItemRepairDescription repair = served.Single(item => item.GameAssetId == row.GameAssetId).Repair!;
            Assert.Equal(row.Durability, repair.DurabilityReward);
            Assert.Equal(row.Cost, Prices(repair.CostPackage));
        });
    }

    [RealDataFact]
    public void Every_level_group_has_exactly_one_definition_of_its_item()
    {
        GameDataResponse served = TestCatalog.Real.GameData(DateTimeOffset.UnixEpoch);

        Assert.Contains(served.LevelGroups.Groups, group => group.TrackingItemId == TestCatalog.Data.Experience.ItemAssetId);
        Assert.All(served.LevelGroups.Groups, group =>
            Assert.Equal([group.GroupId], Assert.Single(served.ItemDescriptions.ItemDescriptions, item => item.GameAssetId == group.TrackingItemId).GroupIds));
    }

    [Fact]
    public void Shipped_stash_tiers_match_strictly_increasing_coin_prices()
    {
        StashContent stash = ShippedContent.Value.Stash;
        StashUpgradePrices prices = StashUpgradePrices.Of(stash);

        Assert.NotEmpty(stash.Tiers);
        Assert.Equal(stash.Tiers.Count - 1, prices.Coins.Count);
        Assert.All(stash.Tiers.Take(prices.Coins.Count), tier => Assert.NotNull(tier.Upgrade));
        for (int i = 0; i < prices.Coins.Count; i++)
        {
            Assert.True(prices.Coins[i] > 0);
            if (i > 0)
            {
                Assert.True(prices.Coins[i] > prices.Coins[i - 1]);
            }
        }
    }

    [Fact]
    public void Shipped_item_upgrades_and_repairs_have_positive_amounts()
    {
        AresContent content = ShippedContent.Value;

        Assert.NotEmpty(content.ItemUpgrades);
        Assert.All(content.ItemUpgrades.Values, row =>
        {
            Assert.NotEqual(0, row.GameAssetId);
            Assert.NotEmpty(row.Upgrades);
            Assert.All(row.Upgrades, upgrade =>
            {
                Assert.NotEqual(0, upgrade.NextItemGameAssetId);
                Assert.All(upgrade.Cost, item => Assert.True(item.Amount > 0));
            });
        });

        Assert.NotEmpty(content.ItemRepairs);
        Assert.All(content.ItemRepairs.Values, row =>
        {
            Assert.NotEqual(0, row.GameAssetId);
            Assert.True(row.Durability > 0);
            Assert.NotEmpty(row.Cost);
            Assert.All(row.Cost, item => Assert.True(item.Amount > 0));
        });
    }

    [Fact]
    public void Shipped_experience_levels_are_strictly_increasing()
    {
        IReadOnlyList<long> totals = ShippedContent.Value.Experience.Levels.Totals;

        Assert.NotEmpty(totals);
        for (int i = 1; i < totals.Count; i++)
        {
            Assert.True(totals[i] > totals[i - 1]);
        }
    }

    private static IEnumerable<ItemAssetAmount> Prices(OfferCostPackage cost) => cost.CostItems.Select(price => new ItemAssetAmount(price.GameAssetId, price.Amount));

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, BackendJson.Options);
}
