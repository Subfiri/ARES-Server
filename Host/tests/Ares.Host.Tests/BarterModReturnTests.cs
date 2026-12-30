using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Quests;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>
/// Verifies that returning installed mods from a consumed item rejects with <c>stash_full</c> when the stash has no room,
/// rather than generic cost-not-met or quest-goals-not-met errors.
/// </summary>
public sealed class BarterModReturnTests : IDisposable
{
    private const long BarterOfferId = 5_000_101;
    private const long ScrapBarterOfferId = 5_000_102;
    private const string ETag = "etag-1";
    private const long NowMs = 1_700_000_000_000;
    private const long NowSec = 1_700_000_000;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-barter-mod-return-" + Guid.NewGuid().ToString("N"));
    private readonly InventoryCatalog _catalog;
    private readonly InventoryRules _rules;

    public BarterModReturnTests()
    {
        _ = SyntheticHost.Content(_directory);
        long duck = SyntheticHost.Asset(ItemTechnicalNames.RubberDuck);
        long metal = SyntheticHost.Asset(ItemTechnicalNames.MetalParts);
        File.WriteAllText(Path.Combine(_directory, AresContent.TraderOffersFile), JsonSerializer.Serialize(new[]
        {
            new OfferDescription(BarterOfferId, "NPC", "Duck Barter", "", 6_000_001, 0, true, [],
                new OfferCostPackage([new OfferCostItem(duck, 1, 1.0)]),
                new ItemAmountsOfferCost([new ItemAssetAmount(duck, 1)]),
                new OfferRewardPackage([new OfferRewardedItem(metal, 1, 1.0, [], "", 0, false)]),
                1, OfferDescription.NoDate, OfferDescription.NoDate, new OfferLimit(0, 0)),
            new OfferDescription(ScrapBarterOfferId, "NPC", "Duck Scrap Barter", "", 6_000_001, 1, true, [],
                new OfferCostPackage([]),
                new ItemScrapValueOfferCost([duck], [], 1),
                new OfferRewardPackage([new OfferRewardedItem(metal, 1, 1.0, [], "", 0, false)]),
                1, OfferDescription.NoDate, OfferDescription.NoDate, new OfferLimit(0, 0)),
        }, BackendJson.Options));
        AresContent content = AresContent.Load(_directory);
        _catalog = SyntheticHost.CatalogOf(content);
        _rules = new InventoryRules(_catalog);
    }

    [Fact]
    public void Barter_with_modded_item_and_full_stash_rejects_with_stash_full()
    {
        OwnedItem moddedDuck = ModdedItem("duck-1", ItemTechnicalNames.RubberDuck, "mod-1");
        PlayerInventory inventory = Inventory(FullStash(), [moddedDuck]);

        AppliedOperations? result = _rules.Apply(inventory, [new AcceptOffer(BarterOfferId, 1, [], null)],
            new Dictionary<string, InventoryItem>(), ETag, NowMs, NowSec, out string rejection);

        Assert.Null(result);
        Assert.Equal("stash_full", rejection);
    }

    [Fact]
    public void Barter_with_insufficient_cost_still_rejects_with_offer_cost_not_met()
    {
        PlayerInventory inventory = Inventory(FullStash(), []);

        AppliedOperations? result = _rules.Apply(inventory, [new AcceptOffer(BarterOfferId, 1, [], null)],
            new Dictionary<string, InventoryItem>(), ETag, NowMs, NowSec, out string rejection);

        Assert.Null(result);
        Assert.Equal("offer_cost_not_met", rejection);
    }

    [Fact]
    public void Barter_with_modded_item_and_stash_room_succeeds_and_returns_mod()
    {
        OwnedItem moddedDuck = ModdedItem("duck-1", ItemTechnicalNames.RubberDuck, "mod-1");
        PlayerInventory inventory = Inventory([], [moddedDuck]);

        AppliedOperations? result = _rules.Apply(inventory, [new AcceptOffer(BarterOfferId, 1, [], null)],
            new Dictionary<string, InventoryItem>(), ETag, NowMs, NowSec, out string rejection);

        Assert.NotNull(result);
        Assert.Equal("", rejection);
        Assert.Contains("duck-1", result.Consumed);
        Assert.Contains(result.Inventory.Stash.Items, item => item.InstanceId == "mod-1");
        Assert.Contains(result.Inventory.Stash.Items, item => item.Type == ItemTechnicalNames.MetalParts);
    }

    [Fact]
    public void Scrap_value_barter_with_modded_item_and_full_stash_rejects_with_stash_full()
    {
        OwnedItem moddedDuck = ModdedItem("duck-1", ItemTechnicalNames.RubberDuck, "mod-1");
        PlayerInventory inventory = Inventory(FullStash(), [moddedDuck]);

        AppliedOperations? result = _rules.Apply(inventory,
            [new AcceptOffer(ScrapBarterOfferId, 1, [new ItemAmountToConsume("duck-1", 1)], null)],
            new Dictionary<string, InventoryItem>(), ETag, NowMs, NowSec, out string rejection);

        Assert.Null(result);
        Assert.Equal("stash_full", rejection);
    }

    [Fact]
    public void Quest_hand_in_with_modded_item_and_full_stash_sets_stash_full()
    {
        OwnedItem moddedDuck = ModdedItem("duck-1", ItemTechnicalNames.RubberDuck, "mod-1");
        PlayerInventory inventory = Inventory(FullStash(), [moddedDuck]);
        QuestGoal goal = DeliverGoal(SyntheticHost.Asset(ItemTechnicalNames.RubberDuck), 1);

        PlayerInventory? result = _rules.HandIn(inventory, [goal], ETag, NowMs, out bool stashFull);

        Assert.Null(result);
        Assert.True(stashFull);
    }

    [Fact]
    public void Quest_hand_in_with_missing_item_leaves_stash_full_false()
    {
        PlayerInventory inventory = Inventory(FullStash(), []);
        QuestGoal goal = DeliverGoal(SyntheticHost.Asset(ItemTechnicalNames.RubberDuck), 1);

        PlayerInventory? result = _rules.HandIn(inventory, [goal], ETag, NowMs, out bool stashFull);

        Assert.Null(result);
        Assert.False(stashFull);
    }

    [Fact]
    public void Quest_hand_in_with_modded_item_and_stash_room_succeeds_and_returns_mod()
    {
        OwnedItem moddedDuck = ModdedItem("duck-1", ItemTechnicalNames.RubberDuck, "mod-1");
        PlayerInventory inventory = Inventory([], [moddedDuck]);
        QuestGoal goal = DeliverGoal(SyntheticHost.Asset(ItemTechnicalNames.RubberDuck), 1);

        PlayerInventory? result = _rules.HandIn(inventory, [goal], ETag, NowMs, out bool stashFull);

        Assert.NotNull(result);
        Assert.False(stashFull);
        Assert.Contains(result.Stash.Items, item => item.InstanceId == "mod-1");
        Assert.Empty(result.Loadout.Backpack.Items);
    }

    private static IReadOnlyList<OwnedItem> FullStash() =>
    [
        Item("stash-1", ItemTechnicalNames.Wires),
        Item("stash-2", ItemTechnicalNames.Wires),
        Item("stash-3", ItemTechnicalNames.Wires),
        Item("stash-4", ItemTechnicalNames.Wires),
    ];

    private static OwnedItem Item(string id, string type) =>
        new(id, type, 1, OwnedItem.FullDurability, OwnedItem.FullDurability, ETag, NowMs);

    private static OwnedItem ModdedItem(string id, string type, string modId) =>
        Item(id, type) with { Mods = [Item(modId, ItemTechnicalNames.MetalParts) with { Slot = 0 }] };

    private static PlayerInventory Inventory(IReadOnlyList<OwnedItem> stash, IReadOnlyList<OwnedItem> backpack) =>
        new(1, new PlayerStash(SyntheticHost.FirstTier, stash),
            new PlayerLoadoutState(null, null, null, null, new PlayerItemContainer(backpack), new PlayerItemContainer([]), new PlayerItemContainer([])));

    private static QuestGoal DeliverGoal(long assetId, int amount) =>
        new(1, QuestGoalKind.Atomic, new QuestAction(QuestActionTypes.Deliver, amount, [],
            new Dictionary<string, string>(StringComparer.Ordinal) { [QuestParameters.Item] = assetId.ToString(System.Globalization.CultureInfo.InvariantCulture) }),
            [], amount, false, false, false);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
