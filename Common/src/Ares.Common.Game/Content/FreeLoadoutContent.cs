using System.Text.Json.Serialization;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Game.Content;

/// <summary>A stack of items in one slot of a free loadout.</summary>
public sealed record FreeLoadoutItem(string Item, long Quantity);

/// <summary>One free loadout a raider can get.</summary>
/// <param name="Weapon">The technical name of the weapon.</param>
/// <param name="Backpack">The backpack's stacks, one per slot.</param>
/// <param name="QuickUse">The quick use slots' stacks, one per slot.</param>
/// <param name="Weight">How likely the kit is, against the weights of the others.</param>
public sealed record FreeLoadoutKit(string Weapon, IReadOnlyList<FreeLoadoutItem> Backpack, IReadOnlyList<FreeLoadoutItem> QuickUse, int Weight);

/// <summary>What a free loadout holds, from <c>free-loadout.json</c>: the augment and the shield of every kit, and the kits.</summary>
public sealed record FreeLoadoutRules(string Augment, string Shield, IReadOnlyList<FreeLoadoutKit> Kits)
{
    /// <summary>Picks a kit by weight using <paramref name="nextInt"/> (defaults to <see cref="Random.Shared"/>).</summary>
    public FreeLoadoutKit RollKit(Func<int, int>? nextInt = null)
    {
        if (Kits.Count == 0)
        {
            throw new InvalidOperationException("Cannot roll a free loadout kit when Kits is empty.");
        }

        long total = 0;
        foreach (FreeLoadoutKit kit in Kits)
        {
            if (kit.Weight <= 0)
            {
                throw new InvalidOperationException($"Free loadout kit {kit.Weapon} must have a positive weight.");
            }

            total += kit.Weight;
            if (total > int.MaxValue)
            {
                throw new InvalidOperationException("Total free loadout kit weight exceeds Int32.MaxValue.");
            }
        }

        int roll = (nextInt ?? Random.Shared.Next)((int)total);
        foreach (FreeLoadoutKit kit in Kits)
        {
            roll -= kit.Weight;
            if (roll < 0)
            {
                return kit;
            }
        }

        return Kits[^1];
    }
}

/// <summary><c>free-loadout.json</c> (see <see cref="FreeLoadoutRules"/>).</summary>
internal sealed record FreeLoadoutDocument(
    [property: JsonPropertyName("augment")] string Augment,
    [property: JsonPropertyName("shield")] string Shield,
    [property: JsonPropertyName("kits")] IReadOnlyList<FreeLoadoutKitDocument> Kits);

internal sealed record FreeLoadoutKitDocument(
    [property: JsonPropertyName("weapon")] string Weapon,
    [property: JsonPropertyName("backpack")] IReadOnlyList<FreeLoadoutItemDocument> Backpack,
    [property: JsonPropertyName("quickUse")] IReadOnlyList<FreeLoadoutItemDocument> QuickUse,
    [property: JsonPropertyName("weight")] int Weight = 1);

internal sealed record FreeLoadoutItemDocument(
    [property: JsonPropertyName("item")] string Item,
    [property: JsonPropertyName("quantity")] long Quantity = 1);

/// <summary>Turns <c>free-loadout.json</c> into the kits of free loadouts.</summary>
internal static class FreeLoadoutContent
{
    public static FreeLoadoutRules Rules(FreeLoadoutDocument document, Func<string, AresContentException> invalid)
    {
        if (string.IsNullOrWhiteSpace(document.Augment) || string.IsNullOrWhiteSpace(document.Shield))
        {
            throw invalid("augment and shield must be named");
        }

        if (document.Kits is not { Count: > 0 } kits)
        {
            throw invalid("kits needs at least one kit, each with a positive weight");
        }

        long totalWeight = 0;
        List<FreeLoadoutKit> resolved = new(kits.Count);
        foreach (FreeLoadoutKitDocument? kit in kits)
        {
            if (kit is null || kit.Weight <= 0)
            {
                throw invalid("kits needs at least one kit, each with a positive weight");
            }

            if (string.IsNullOrWhiteSpace(kit.Weapon))
            {
                throw invalid("every kit must name a weapon");
            }

            totalWeight += kit.Weight;
            if (totalWeight > int.MaxValue)
            {
                throw invalid("the total weight of kits must fit in a 32-bit integer");
            }

            resolved.Add(new FreeLoadoutKit(kit.Weapon, Items(kit.Backpack, "backpack", invalid), Items(kit.QuickUse, "quickUse", invalid), kit.Weight));
        }

        return new FreeLoadoutRules(document.Augment, document.Shield, resolved);
    }

    public static void Check(FreeLoadoutRules rules, GameDataSet data, LoadoutDefinitions items, Func<string, AresContentException> invalid)
    {
        CheckItem(new FreeLoadoutItem(rules.Augment, 1), "augment");
        CheckItem(new FreeLoadoutItem(rules.Shield, 1), "shield");
        foreach (FreeLoadoutKit kit in rules.Kits)
        {
            CheckItem(new FreeLoadoutItem(kit.Weapon, 1), "weapon");
            foreach (FreeLoadoutItem item in kit.Backpack)
            {
                CheckItem(item, "backpack");
            }

            foreach (FreeLoadoutItem item in kit.QuickUse)
            {
                CheckItem(item, "quickUse");
            }
        }

        return;

        void CheckItem(FreeLoadoutItem item, string field)
        {
            if (!data.Items.ByTechnicalName.TryGetValue(item.Item, out ItemDefinition? gameItem)
                || !items.ByAsset.TryGetValue(gameItem.AssetId, out ItemDescription? description))
            {
                throw invalid($"{field} names {item.Item}, which is not an item players can own");
            }

            long most = description.Stackable ? description.MaxAmount : 1;
            if (item.Quantity <= 0 || item.Quantity > most)
            {
                throw invalid($"{field} has {item.Quantity} {item.Item} in one slot, which holds 1 to {most}");
            }
        }
    }

    private static IReadOnlyList<FreeLoadoutItem> Items(IReadOnlyList<FreeLoadoutItemDocument>? items, string field, Func<string, AresContentException> invalid)
    {
        if (items is null)
        {
            throw invalid($"{field} must be a list of items");
        }

        List<FreeLoadoutItem> resolved = new(items.Count);
        foreach (FreeLoadoutItemDocument? item in items)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Item))
            {
                throw invalid($"{field} must not hold null or unnamed items");
            }

            resolved.Add(new FreeLoadoutItem(item.Item, item.Quantity));
        }

        return resolved;
    }
}
