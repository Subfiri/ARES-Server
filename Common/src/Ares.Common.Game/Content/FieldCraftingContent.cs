using System.Text.Json.Serialization;
using Ares.Common.Game.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Content;

/// <summary>
/// What a raider can make, take apart and repair during a raid (<see cref="AresContent.FieldCraftingFile"/> and
/// <see cref="AresContent.FieldSalvageFile"/>). The game's screens read the recipes and yields as offers of two sellers
/// nobody meets; a raid carries them out, and the menus never sell them.
/// </summary>
public sealed class FieldCraftingContent
{
    /// <summary>The offer type of the recipes and the salvage yields.</summary>
    private const string OfferType = "FieldCrafting";

    private readonly Func<string, string, AresContentException> _invalid;

    internal FieldCraftingContent(FieldCraftingDocument crafting, FieldSalvageDocument salvage, Func<string, string, AresContentException> invalid)
    {
        ArgumentNullException.ThrowIfNull(crafting);
        ArgumentNullException.ThrowIfNull(salvage);
        ArgumentNullException.ThrowIfNull(invalid);
        if (!double.IsFinite(crafting.CraftTimeoutSeconds) || crafting.CraftTimeoutSeconds <= 0)
        {
            throw invalid(AresContent.FieldCraftingFile, "craftTimeoutSeconds must be a finite, positive number");
        }

        if (!double.IsFinite(crafting.RepairMultiplier) || crafting.RepairMultiplier <= 0)
        {
            throw invalid(AresContent.FieldCraftingFile, "repairMultiplier must be a finite, positive number");
        }

        if (crafting.Owner == salvage.Owner)
        {
            throw invalid(AresContent.FieldSalvageFile, $"owner {salvage.Owner} is the owner of {AresContent.FieldCraftingFile} too");
        }

        if (crafting.Recipes is null || crafting.Recipes.Any(recipe => recipe is null))
        {
            throw invalid(AresContent.FieldCraftingFile, "recipes must be an array without null entries");
        }

        if (salvage.Items is null || salvage.Items.Any(item => item is null))
        {
            throw invalid(AresContent.FieldSalvageFile, "items must be an array without null entries");
        }

        if (crafting.Recipes.FirstOrDefault(offer => offer.Cost.Count == 0 || offer.Rewards.Count == 0 || offer.Cost.Concat(offer.Rewards).Any(OutOfRange)) is { } worthlessRecipe)
        {
            throw invalid(AresContent.FieldCraftingFile, $"recipe {worthlessRecipe.OfferId} must cost something and give at least one item, in amounts of 1 to {MostItems}");
        }

        if (salvage.Items.FirstOrDefault(item => item.Outputs.Count == 0 || item.Outputs.Any(OutOfRange)) is { } worthless)
        {
            throw invalid(AresContent.FieldSalvageFile, $"item {worthless.GameAssetId} must give at least one item, in amounts of 1 to {MostItems}");
        }

        if (salvage.Items.GroupBy(item => item.GameAssetId).FirstOrDefault(group => group.Count() > 1) is { } repeated)
        {
            throw invalid(AresContent.FieldSalvageFile, $"salvages item {repeated.Key} twice");
        }

        _invalid = invalid;
        CraftTimeoutSeconds = crafting.CraftTimeoutSeconds;
        RepairMultiplier = crafting.RepairMultiplier;
        Recipes = [.. crafting.Recipes.Select(recipe => recipe.Description(crafting.Owner, OfferType))];
        Salvages =
        [
            .. salvage.Items.Select((item, index) => new WorkshopOfferRow(item.OfferId, item.Title, index, [new ItemAssetAmount(item.GameAssetId, 1)], item.Outputs)
                .Description(salvage.Owner, OfferType)),
        ];
        SalvageOutputs = salvage.Items.ToDictionary(item => item.GameAssetId, item => item.Outputs).AsReadOnly();
        return;

        static bool OutOfRange(ItemAssetAmount item) => item.Amount is < 1 or > MostItems;
    }

    /// <summary>The most stacks a recipe or salvaging one whole stack gives.</summary>
    public const int MostStacks = 100;

    /// <summary>The largest amount of one item a recipe takes or gives, and salvaging gives.</summary>
    public const long MostItems = 10_000;

    /// <summary>
    /// Seconds after which the server stops a craft its client started and neither finished nor stopped: other players then
    /// no longer see and hear it.
    /// </summary>
    public double CraftTimeoutSeconds { get; }

    /// <summary>Share of the durability a repair in the workshop restores that one in a raid does.</summary>
    public double RepairMultiplier { get; }

    /// <summary>The recipes, in the order of the screen. A recipe's required items are the character skills and recipe unlocks it needs.</summary>
    public IReadOnlyList<OfferDescription> Recipes { get; }

    /// <summary>What salvaging gives, one offer an item, each paid with one of the item.</summary>
    public IReadOnlyList<OfferDescription> Salvages { get; }

    /// <summary>What salvaging one item gives, by item asset id; an item absent here cannot be salvaged.</summary>
    public IReadOnlyDictionary<long, IReadOnlyList<ItemAssetAmount>> SalvageOutputs { get; }

    /// <summary>Checks that raiders can carry all that recipes and salvaging take and give.</summary>
    /// <param name="items">The item definitions.</param>
    /// <exception cref="AresContentException">An item cannot be carried in a raid, or there is too much of it.</exception>
    public void Check(LoadoutDefinitions items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (Recipes.FirstOrDefault(offer => !((ItemAmountsOfferCost)offer.Cost).ItemAmounts.All(price => items.SupportsCarriedItem(price.GameAssetId))
                || !Carried(items, 1, [.. offer.RewardPackage.RewardedItems.Select(reward => new ItemAssetAmount(reward.GameAssetId, reward.Amount))])) is { } recipe)
        {
            throw _invalid(AresContent.FieldCraftingFile, $"recipe {recipe.OfferId} costs or gives an item raiders cannot carry, or gives more than {MostStacks} stacks");
        }

        foreach ((long item, IReadOnlyList<ItemAssetAmount> outputs) in SalvageOutputs)
        {
            if (!Salvageable(items, item, outputs))
            {
                throw _invalid(AresContent.FieldSalvageFile, $"item {item} gives an item raiders cannot carry, or a whole stack of it gives more than {MostStacks} stacks");
            }
        }
    }

    /// <summary>Whether raiders can carry what taking a whole stack of an item apart gives, and it is not too much.</summary>
    /// <param name="items">The item definitions.</param>
    /// <param name="item">The item.</param>
    /// <param name="outputs">What one of it gives.</param>
    public static bool Salvageable(LoadoutDefinitions items, long item, IReadOnlyList<ItemAssetAmount> outputs)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(outputs);
        return Carried(items, WholeStack(items, item), outputs);
    }

    private static long WholeStack(LoadoutDefinitions items, long item) => items.ByAsset.TryGetValue(item, out ItemDescription? description) ? Math.Max(1, description.MaxAmount) : 1;

    // Whether raiders can carry each item, and all of them, a number of times over, make a sensible number of stacks.
    private static bool Carried(LoadoutDefinitions items, long times, IReadOnlyList<ItemAssetAmount> outputs) =>
        outputs.Count > 0
        && outputs.All(output => output is not null && items.SupportsCarriedItem(output.GameAssetId) && output.Amount is >= 1 and <= MostItems)
        && outputs.Sum(output => Math.Ceiling((double)output.Amount * times / WholeStack(items, output.GameAssetId))) <= MostStacks;
}

/// <summary><c>field-crafting.json</c>: the recipes a raider can craft during a raid, and how crafting and repairs work there.</summary>
/// <param name="Owner">The seller the game's crafting screen reads the recipes of.</param>
/// <param name="CraftTimeoutSeconds">See <see cref="FieldCraftingContent.CraftTimeoutSeconds"/>.</param>
/// <param name="RepairMultiplier">See <see cref="FieldCraftingContent.RepairMultiplier"/>.</param>
/// <param name="Recipes">The recipes.</param>
internal sealed record FieldCraftingDocument(
    [property: JsonPropertyName("owner")] long Owner,
    [property: JsonPropertyName("craftTimeoutSeconds")] double CraftTimeoutSeconds,
    [property: JsonPropertyName("repairMultiplier")] double RepairMultiplier,
    [property: JsonPropertyName("recipes")] IReadOnlyList<WorkshopOfferRow> Recipes);

/// <summary><c>field-salvage.json</c>: what taking an item apart during a raid gives.</summary>
/// <param name="Owner">The seller the game's inventory screen reads the yields of.</param>
/// <param name="Items">The items.</param>
internal sealed record FieldSalvageDocument(
    [property: JsonPropertyName("owner")] long Owner,
    [property: JsonPropertyName("items")] IReadOnlyList<FieldSalvageRow> Items);

/// <summary>One item of <c>field-salvage.json</c>.</summary>
/// <param name="OfferId">Key of the offer the game's screens show the yield by.</param>
/// <param name="Title">Internal title, for the operator.</param>
/// <param name="GameAssetId">The salvaged item.</param>
/// <param name="Outputs">What one of it gives.</param>
internal sealed record FieldSalvageRow(
    [property: JsonPropertyName("offerId")] long OfferId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("gameAssetId")] long GameAssetId,
    [property: JsonPropertyName("outputs")] IReadOnlyList<ItemAssetAmount> Outputs);
