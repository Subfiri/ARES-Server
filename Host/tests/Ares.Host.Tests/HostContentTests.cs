using System.Net;
using Ares.Common.Archives;
using Ares.Common.Game.Content;
using Ares.Common.Logging;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>What the catalogue makes of the ARES content.</summary>
public sealed class HostContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-host-content-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_catalogue_serves_the_content_on_the_game_data()
    {
        InventoryCatalog catalog = SyntheticHost.Catalog(_directory);
        IReadOnlyDictionary<long, ItemDescription> served = catalog.Items.ByAsset;
        long duck = SyntheticHost.Asset(ItemTechnicalNames.RubberDuck);

        Assert.Equal([SyntheticHost.OfferId, SyntheticHost.StationOfferId, SyntheticHost.ScrappyFindId, SyntheticHost.ScrappyFoodId, SyntheticHost.FieldRecipeId, SyntheticHost.FieldSalvageId, TestOutpost.MoveIn],
            catalog.GameData(DateTimeOffset.UnixEpoch).OfferDescriptions.OfferDescriptions.Select(offer => offer.OfferId));
        Assert.Equal(1, served[duck].QualityLevel);
        Assert.Equal(0, served[SyntheticHost.Asset(ItemTechnicalNames.Wires)].QualityLevel);
        OfferRewardedItem recycled = Assert.Single(served[duck].Recycle!.RewardedItems);
        Assert.Equal((SyntheticHost.Asset(ItemTechnicalNames.MetalParts), 2L), (recycled.GameAssetId, recycled.Amount));
        Assert.Equal(SyntheticHost.UpgradeCoins, Assert.Single(Assert.Single(catalog.GameData(DateTimeOffset.UnixEpoch).ItemDescriptions.ItemDescriptions,
            item => item.GameAssetId == SyntheticHost.FirstTier).Upgrade!.CostPackage.CostItems).Amount);
        Assert.Equal(4, catalog.StashCapacity(new PlayerStash(SyntheticHost.FirstTier, [])));
        Assert.Equal(new InventoryCapacities(4, 2, 2, 1), catalog.Capacities(PlayerInventory.Empty with { Stash = new PlayerStash(SyntheticHost.FirstTier, []) }));
    }

    [Fact]
    public void Scrappy_can_only_bring_what_fits_in_the_stash()
    {
        _ = SyntheticHost.Content(_directory);
        Write(AresContent.ScrappyFile, $$"""
            {"storedRounds": 1, "foodQueue": 0, "foods": [], "levels": [{"gameAssetId": 4000030, "upgradeCost": [],
              "finds": [{"offerId": 1, "minutes": 1, "extracted": true, "items": [{"gameAssetId": {{SyntheticHost.OfferedStation}}, "amount": 1}]}]}]}
            """);

        Assert.Contains("cannot go to the stash", Assert.Throws<AresContentException>(() => SyntheticHost.CatalogOf(AresContent.Load(_directory))).Message, StringComparison.Ordinal);

        long parts = SyntheticHost.Asset(ItemTechnicalNames.MetalParts);
        Write(AresContent.ScrappyFile, $$"""
            {"storedRounds": 1, "foodQueue": 0, "levels": [{"gameAssetId": 4000030, "upgradeCost": [],
              "finds": [{"offerId": 1, "minutes": 1, "extracted": true, "items": [{"gameAssetId": {{parts}}, "amount": 1}]}]}],
              "foods": [{"offerId": 2, "title": "Parts", "minutes": 1, "food": {{parts}}, "items": [{"gameAssetId": {{parts}}, "amount": 1}],
                "extras": [{"gameAssetId": {{SyntheticHost.OfferedStation}}, "amount": 1, "weight": 1}]}]}
            """);

        Assert.Contains("cannot go to the stash", Assert.Throws<AresContentException>(() => SyntheticHost.CatalogOf(AresContent.Load(_directory))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Raids_can_only_craft_and_salvage_what_raiders_carry_and_not_too_much_of_it()
    {
        AresContent content = SyntheticHost.Content(_directory);
        content.FieldCrafting.Check(SyntheticHost.CatalogOf(content).Items);
        long duck = SyntheticHost.Asset(ItemTechnicalNames.RubberDuck);
        long parts = SyntheticHost.Asset(ItemTechnicalNames.MetalParts);

        Assert.Contains($"item {duck} gives an item raiders cannot carry", Refused(SyntheticHost.OfferedStation, 1), StringComparison.Ordinal);
        Assert.Contains($"more than {FieldCraftingContent.MostStacks} stacks", Refused(parts, FieldCraftingContent.MostItems), StringComparison.Ordinal);
        return;

        string Refused(long output, long amount)
        {
            Write(AresContent.FieldSalvageFile, $$"""
                {"owner": 511, "items": [{"offerId": {{SyntheticHost.FieldSalvageId}}, "title": "Duck", "gameAssetId": {{duck}}, "outputs": [{"gameAssetId": {{output}}, "amount": {{amount}}}]}]}
                """);
            AresContent changed = AresContent.Load(_directory);
            return Assert.Throws<AresContentException>(() => changed.FieldCrafting.Check(SyntheticHost.CatalogOf(changed).Items)).Message;
        }
    }

    [Fact]
    public void Quality_levels_must_name_items_of_the_game_data()
    {
        _ = SyntheticHost.Content(_directory);
        Write(AresContent.QualityLevelsFile, "{\"DA_Item_Unknown\": 2}");

        Assert.Contains("the game data has no item DA_Item_Unknown", Assert.Throws<AresContentException>(() => SyntheticHost.CatalogOf(AresContent.Load(_directory)))
            .Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AresContent.VisibilityBlockersFile, """{"defaultRadius": 0, "radii": {}}""", "defaultRadius")]
    [InlineData(AresContent.BulletImpactsFile, """{"default": "verySmall", "firearms": {"DA_Item_NoSuchGun": "small"}}""", "DA_Item_NoSuchGun")]
    [InlineData(AresContent.RecyclingFile, """[{"gameAssetId": 456, "outputs": [{"gameAssetId": 123, "amount": 1}]}]""", "item 456 gives item 123")]
    [InlineData(AresContent.CarryingFile, """{"lettingGoSeconds": 0.2, "cullDistance": 15000, "leftOut": ["NoSuchObject"], "depotsRefill": true}""", "NoSuchObject")]
    public void Host_does_not_start_with_a_file_that_is_wrong_for_the_game_data(string file, string text, string named)
    {
        _ = SyntheticHost.Content(_directory);
        Write(file, text);

        string message = HostRefuses(AresContent.Load(_directory));
        Assert.Contains(file, message, StringComparison.Ordinal);
        Assert.Contains(named, message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AresContent.BulletImpactsFile, """{"firearms": {"DA_Item_NoSuchGun": "small"}}""", "DA_Item_NoSuchGun")]
    [InlineData(AresContent.LootRulesFile, """{"rules": [{"name": "Mine", "tags": ["No.Such.Tag"], "spawnChance": 1}]}""", "No.Such.Tag")]
    [InlineData(AresContent.MapConditionsFile, """{"maps": {"NoSuchMap": {"regular": ["NightRaid"], "optional": [null]}}}""", "NoSuchMap")]
    public void Host_names_the_changes_file_that_is_wrong_for_the_game_data(string file, string text, string named)
    {
        string content = Path.Combine(_directory, "content");
        string changes = Path.Combine(_directory, "changes");
        _ = SyntheticHost.Content(content);
        Write(Path.Combine("changes", file), text);
        Write(Path.Combine("changes", AresContent.PlayerDamageFile), """{"healthFloor": 5}""");
        ContentLayers layers = new(content, [new ContentLayer("mine", changes)], Path.Combine(_directory, "merged"));

        string message = HostRefuses(layers.Load(), layers);
        Assert.StartsWith($"mine: {Path.Combine(changes, file)}: ", message, StringComparison.Ordinal);
        Assert.Contains(named, message, StringComparison.Ordinal);
    }

    private static string HostRefuses(AresContent content, ContentLayers? layers = null)
    {
        HostConfiguration configuration = new()
        {
            Settings = new HostSettings
            {
                PublicOrigin = "http://127.0.0.1:18080",
                ArchiveKeys = ArchiveKeys.Parse(ArchiveKeysTests.DummyFile),
                MongoDbUri = TestDatabase.ConnectionUri,
                MongoDbDatabase = "unused",
                StashUpgrades = StashUpgradePrices.Of(content.Stash),
            },
            Content = content,
            ContentLayers = layers,
            Bind = IPAddress.Loopback,
            Port = 18080,
        };
        return Assert.Throws<AresContentException>(() => HostApplication.Build(configuration, new JsonEventLog(TextWriter.Null), SyntheticHost.Data)).Message;
    }

    private void Write(string file, string text)
    {
        string path = Path.Combine(_directory, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
