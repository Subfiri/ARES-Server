using System.Collections.Frozen;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// What raiders craft, salvage and repair during a raid: the recipes and yields of the ARES content, checked against the
/// items players can carry.
/// </summary>
public sealed class FieldWorkRules
{
    private readonly FrozenDictionary<long, FieldRecipe> _recipes;
    private readonly IReadOnlyDictionary<long, IReadOnlyList<ItemAssetAmount>> _salvages;
    private readonly FrozenDictionary<long, IReadOnlyList<ItemAssetAmount>> _recycles;
    private readonly IReadOnlyDictionary<long, ItemRepairRow> _repairs;
    private readonly double _repairMultiplier;

    /// <summary>Reads the rules.</summary>
    /// <param name="items">The raid's item rules.</param>
    /// <param name="data">The game data.</param>
    /// <param name="content">The ARES content.</param>
    /// <exception cref="AresContentException">A recipe or a yield names an item players cannot carry.</exception>
    public FieldWorkRules(RaidItems items, GameDataSet data, AresContent content)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(content);
        FieldCraftingContent field = content.FieldCrafting;
        field.Check(items.Definitions);
        _recipes = field.Recipes.ToFrozenDictionary(offer => offer.OfferId, offer => new FieldRecipe(((ItemAmountsOfferCost)offer.Cost).ItemAmounts,
            [.. offer.RewardPackage.RewardedItems.Select(reward => new ItemAssetAmount(reward.GameAssetId, reward.Amount))], offer.RequiredItems));
        _salvages = field.SalvageOutputs;
        // The menus recycle into the stash, which can hold what a raider cannot carry: such an item is only salvaged.
        _recycles = content.RecycleOutputs.Where(recycle => FieldCraftingContent.Salvageable(items.Definitions, recycle.Key, recycle.Value)).ToFrozenDictionary();
        _repairs = content.ItemRepairs;
        _repairMultiplier = field.RepairMultiplier;
        CraftTimeoutSeconds = field.CraftTimeoutSeconds;
        CraftingTag = data.GameplayTags.Find(GameNames.FieldWorkTags.Crafting);
    }

    /// <summary>See <see cref="FieldCraftingContent.CraftTimeoutSeconds"/>.</summary>
    public double CraftTimeoutSeconds { get; }

    /// <summary>The tag a character has while it crafts; null when the game data does not have it.</summary>
    public NetGameplayTag? CraftingTag { get; }

    /// <summary>The recipe an offer id stands for, or null.</summary>
    /// <param name="offerId">The offer id.</param>
    public FieldRecipe? Recipe(long offerId) => _recipes.GetValueOrDefault(offerId);

    /// <summary>What salvaging one item gives, or null for an item that cannot be salvaged.</summary>
    /// <param name="assetId">Asset id of the item.</param>
    /// <param name="expert">Whether the raider has the skill that makes salvaging give all that recycling does.</param>
    public IReadOnlyList<ItemAssetAmount>? Yield(long assetId, bool expert) =>
        expert && _recycles.TryGetValue(assetId, out IReadOnlyList<ItemAssetAmount>? recycled) ? recycled : _salvages.GetValueOrDefault(assetId);

    /// <summary>What repairing an item costs and restores, or null for an item that cannot be repaired.</summary>
    /// <param name="assetId">Asset id of the item.</param>
    /// <param name="bonus">The raider's <see cref="RaidBonuses.Repair"/>.</param>
    public FieldRepair? Repair(long assetId, double bonus = 0) =>
        _repairs.TryGetValue(assetId, out ItemRepairRow? row) ? new FieldRepair(row.Cost, (row.Durability + bonus) * _repairMultiplier) : null;
}

/// <summary>Something a raider can craft during a raid.</summary>
/// <param name="Cost">What it takes, by item asset id.</param>
/// <param name="Rewards">What it gives, by item asset id.</param>
/// <param name="Requirements">The skills and recipe unlocks it needs, by asset id.</param>
public sealed record FieldRecipe(IReadOnlyList<ItemAssetAmount> Cost, IReadOnlyList<ItemAssetAmount> Rewards, IReadOnlyList<OfferRequirement> Requirements);

/// <summary>What one repair during a raid takes and gives.</summary>
/// <param name="Cost">What it takes, by item asset id.</param>
/// <param name="Durability">The durability it restores, as a fraction of the item's greatest.</param>
public sealed record FieldRepair(IReadOnlyList<ItemAssetAmount> Cost, double Durability);
