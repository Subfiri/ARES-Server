using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>
/// Synthetic unit tests for <see cref="ChallengeTracker.Advance"/> overflow-safe capping and
/// <see cref="InventoryRules"/> currency, coin payment, and scrap-amount guards.
/// </summary>
public sealed class CurrencyAndChallengeGuardTests : IDisposable
{
    private const long CoinRewardOfferId = 5_000_201;
    private const string ETag = "etag-1";
    private const long NowMs = 1_700_000_000_000;
    private const long NowSec = 1_700_000_000;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-currency-challenge-" + Guid.NewGuid().ToString("N"));
    private readonly InventoryCatalog _catalog;
    private readonly InventoryRules _rules;

    public CurrencyAndChallengeGuardTests()
    {
        _ = SyntheticHost.Content(_directory);
        long coins = SyntheticHost.Asset(ItemTechnicalNames.Coins);
        long duck = SyntheticHost.Asset(ItemTechnicalNames.RubberDuck);
        File.WriteAllText(Path.Combine(_directory, AresContent.TraderOffersFile), JsonSerializer.Serialize(new[]
        {
            new OfferDescription(CoinRewardOfferId, "NPC", "Coin Barter", "", 6_000_001, 0, true, [],
                new OfferCostPackage([new OfferCostItem(duck, 1, 1.0)]),
                new ItemAmountsOfferCost([new ItemAssetAmount(duck, 1)]),
                new OfferRewardPackage([new OfferRewardedItem(coins, 10, 1.0, [], "", 0, false)]),
                1, OfferDescription.NoDate, OfferDescription.NoDate, new OfferLimit(0, 0)),
        }, BackendJson.Options));
        AresContent content = AresContent.Load(_directory);
        _catalog = SyntheticHost.CatalogOf(content);
        _rules = new InventoryRules(_catalog);
    }

    [Fact]
    public void ChallengeTracker_Advance_caps_huge_delta_without_overflow()
    {
        ChallengeDefinition definition = new("c-overflow", ChallengeCadence.Daily, 100, []);
        ChallengeProgress initial = new("c-overflow", 0, 50, false);

        ChallengeProgress updated = ChallengeTracker.Advance(definition, initial, long.MaxValue, NowSec);

        Assert.Equal(100, updated.CurrentAmount);
        Assert.False(updated.IsClaimed);
    }

    [Fact]
    public void ChallengeTracker_Advance_when_already_complete_stays_at_target()
    {
        ChallengeDefinition definition = new("c-complete", ChallengeCadence.Weekly, 25, []);
        ChallengeProgress initial = ChallengeTracker.Advance(definition, null, 25, NowSec);

        ChallengeProgress updated = ChallengeTracker.Advance(definition, initial, long.MaxValue, NowSec);

        Assert.Equal(25, updated.CurrentAmount);
    }

    [Fact]
    public void ChallengeTracker_Advance_rejects_negative_delta()
    {
        ChallengeDefinition definition = new("c-neg", ChallengeCadence.Daily, 10, []);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ChallengeTracker.Advance(definition, null, -1, NowSec));
    }

    [Fact]
    public void PayCoins_rejects_negative_amount_and_preserves_inventory_for_zero()
    {
        PlayerInventory inventory = EmptyInventory([WalletCoins(100)]);

        Assert.Null(_rules.PayCoins(inventory, -5, ETag, NowMs));
        Assert.Same(inventory, _rules.PayCoins(inventory, 0, ETag, NowMs));

        PlayerInventory? paid = _rules.PayCoins(inventory, 40, ETag, NowMs);
        Assert.NotNull(paid);
        Assert.Equal(60, paid.Wallet.Single(item => item.Type == ItemTechnicalNames.Coins).Quantity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Sell_rejects_non_positive_scrap_amount(long invalidAmount)
    {
        OwnedItem duck = new("duck-1", ItemTechnicalNames.RubberDuck, 3, OwnedItem.FullDurability, OwnedItem.FullDurability, ETag, NowMs);
        PlayerInventory inventory = EmptyInventory([WalletCoins(0)], [duck]);

        AppliedOperations? result = _rules.Apply(inventory, [new ScrapItem("duck-1", invalidAmount)],
            new Dictionary<string, InventoryItem>(), ETag, NowMs, NowSec, out string rejection);

        Assert.Null(result);
        Assert.Equal("invalid_scrap_amount", rejection);
    }

    [Fact]
    public void GiveCurrency_via_offer_rejects_when_wallet_already_at_or_above_max()
    {
        long maxCoins = _catalog.ByAsset[_catalog.CoinsAssetId].MaxAmount;
        OwnedItem duck = new("duck-1", ItemTechnicalNames.RubberDuck, 1, OwnedItem.FullDurability, OwnedItem.FullDurability, ETag, NowMs);
        PlayerInventory atMax = EmptyInventory([WalletCoins(maxCoins)], [duck]);
        PlayerInventory overMax = EmptyInventory([WalletCoins(maxCoins + 5)], [duck]);

        Assert.Null(_rules.Apply(atMax, [new AcceptOffer(CoinRewardOfferId, 1, [], null)],
            new Dictionary<string, InventoryItem>(), ETag, NowMs, NowSec, out _));
        Assert.Null(_rules.Apply(overMax, [new AcceptOffer(CoinRewardOfferId, 1, [], null)],
            new Dictionary<string, InventoryItem>(), ETag, NowMs, NowSec, out _));
    }

    [Fact]
    public void GiveCurrency_via_offer_credits_coins_when_room_exists()
    {
        OwnedItem duck = new("duck-1", ItemTechnicalNames.RubberDuck, 1, OwnedItem.FullDurability, OwnedItem.FullDurability, ETag, NowMs);
        PlayerInventory inventory = EmptyInventory([WalletCoins(25)], [duck]);

        AppliedOperations? result = _rules.Apply(inventory, [new AcceptOffer(CoinRewardOfferId, 1, [], null)],
            new Dictionary<string, InventoryItem>(), ETag, NowMs, NowSec, out string rejection);

        Assert.NotNull(result);
        Assert.Empty(rejection);
        Assert.Equal(35, result.Inventory.Wallet.Single(item => item.Type == ItemTechnicalNames.Coins).Quantity);
    }

    private static OwnedItem WalletCoins(long quantity) =>
        new("coins-1", ItemTechnicalNames.Coins, quantity, OwnedItem.FullDurability, OwnedItem.FullDurability, ETag, NowMs);

    private static PlayerInventory EmptyInventory(IReadOnlyList<OwnedItem> wallet, IReadOnlyList<OwnedItem>? stash = null) =>
        new(1, new PlayerStash(SyntheticHost.FirstTier, stash ?? []),
            new PlayerLoadoutState(null, null, null, null, new PlayerItemContainer([]), new PlayerItemContainer([]), new PlayerItemContainer([])))
        {
            Wallet = wallet,
        };

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
