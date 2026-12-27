using Ares.Common.Game.Content;
using Ares.Common.Testing;
using Ares.Host.Services.Inventory;

namespace Ares.Host.Tests;

/// <summary>Validation and defaults for <see cref="StashUpgradePrices"/>.</summary>
public sealed class StashUpgradePricesTests
{
    private static StashContent Stash => ShippedContent.Value.Stash;

    [Fact]
    public void Of_reads_upgrade_prices_and_bonus_values_from_stash_content()
    {
        StashUpgradePrices prices = StashUpgradePrices.Of(Stash);

        Assert.Equal(Stash.Tiers.Count - 1, prices.Coins.Count);
        Assert.Equal(Stash.BonusTiers.Count - 1, prices.BonusValues.Count);
        Assert.Equal(Stash.Tiers.Select(tier => tier.GameAssetId), prices.Tiers);
        Assert.Equal(Stash.BonusTiers.Select(tier => tier.GameAssetId), prices.BonusTiers);
        Assert.All(prices.Coins, coin => Assert.True(coin >= 0));
        Assert.All(prices.BonusValues, value => Assert.True(value > 0));
    }

    [Fact]
    public void Zero_coin_prices_are_allowed_and_negative_coin_prices_are_rejected()
    {
        long[] free = new long[Stash.Tiers.Count - 1];
        StashUpgradePrices prices = new(Stash, free);
        Assert.All(prices.Coins, coin => Assert.Equal(0, coin));

        long[] negative = [.. free];
        negative[^1] = -1;
        Assert.Throws<ArgumentException>(() => new StashUpgradePrices(Stash, negative));
    }

    [Fact]
    public void Constructor_validates_null_arguments_and_bonus_value_bounds()
    {
        long[] validCoins = [.. StashUpgradePrices.Of(Stash).Coins];

        Assert.Throws<ArgumentNullException>(() => StashUpgradePrices.Of(null!));
        Assert.Throws<ArgumentNullException>(() => new StashUpgradePrices(null!, validCoins));
        Assert.Throws<ArgumentNullException>(() => new StashUpgradePrices(Stash, null!));

        long[] negativeBonus = [.. Enumerable.Repeat(100L, Stash.BonusTiers.Count - 1)];
        negativeBonus[0] = -5;
        Assert.Throws<ArgumentException>(() => new StashUpgradePrices(Stash, validCoins, negativeBonus));
    }

    [Fact]
    public void Caller_mutations_do_not_change_stored_prices_or_bonus_values()
    {
        long[] coins = [.. StashUpgradePrices.Of(Stash).Coins];
        long[] bonus = [.. StashUpgradePrices.Of(Stash).BonusValues];
        long originalCoin = coins[0];
        long originalBonus = bonus[0];

        StashUpgradePrices prices = new(Stash, coins, bonus);
        coins[0] = originalCoin + 999;
        bonus[0] = originalBonus + 999;

        Assert.Equal(originalCoin, prices.Coins[0]);
        Assert.Equal(originalBonus, prices.BonusValues[0]);
    }
}
