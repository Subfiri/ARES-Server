using System.Text.Json;
using System.Text.Json.Serialization;
using Ares.Common.Game.Codex;
using Ares.Common.Game.Players;
using Ares.Common.Game.Plugins;
using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Inventory;

/// <summary>One item a player carries out of a raid, with where it sits.</summary>
/// <param name="Place">See <see cref="CarriedPlaces"/>.</param>
/// <param name="Slot">Zero-based position in the backpack, quick-use, safe pocket or auxiliary places; 0 for single equipment places.</param>
/// <param name="Item">The item, without nested slot references.</param>
public sealed record CarriedItem(string Place, int Slot, InventoryItem Item)
{
    /// <summary>The mods installed in the item's mod slots; empty for an item without installed mods.</summary>
    public IReadOnlyList<CarriedMod> Mods { get; init; } = [];

    /// <summary>The skin the item wears, without nested slot references; null for an item with its own look.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InventoryItem? Skin { get; init; }
}

/// <summary>One mod installed in a carried item's mod slot.</summary>
/// <param name="Slot">Zero-based mod-slot index in the carrying item.</param>
/// <param name="Item">The mod, without nested slot references.</param>
public sealed record CarriedMod(int Slot, InventoryItem Item);

/// <summary>Places a carried item can sit in.</summary>
public static class CarriedPlaces
{
    /// <summary>The equipped augment.</summary>
    public const string Augment = "augment";

    /// <summary>The equipped shield.</summary>
    public const string Shield = "shield";

    /// <summary>The main weapon.</summary>
    public const string MainWeapon = "mainWeapon";

    /// <summary>The secondary weapon.</summary>
    public const string SecondaryWeapon = "secondaryWeapon";

    /// <summary>Backpack slots.</summary>
    public const string Backpack = "backpack";

    /// <summary>Quick-use slots.</summary>
    public const string QuickUse = "quickUse";

    /// <summary>Safe pocket slots; these items survive a lost raid.</summary>
    public const string SafePockets = "safePockets";

    /// <summary>Auxiliary slots added by higher augment tiers.</summary>
    public const string Auxiliary = "auxiliary";
}

/// <summary>How a player's raid ended.</summary>
public static class RaidOutcomes
{
    /// <summary>Left through the extraction elevator: the whole loadout comes home.</summary>
    public const string Extracted = "EXTRACTED";

    /// <summary>Surrender, death or disconnect: only the safe pocket items come home.</summary>
    public const string Lost = "LOST";

    /// <summary>
    /// A server error dropped the player: what they still carried of the items they brought in comes home, stackable items
    /// counted by their type, and their Safe Pocket items, found ones too. Nothing else beyond what they brought does, nor what
    /// they used up, dropped or gave away.
    /// </summary>
    public const string Returned = "RETURNED";
}

/// <summary>What one player carries home from a finished raid.</summary>
/// <param name="TicketId">The matchmaking ticket the player was admitted with (canonical UUID).</param>
/// <param name="UserId">Tenancy user id.</param>
/// <param name="Revision">Inventory revision of the loadout Raid was given, so Host can reject a stale result.</param>
/// <param name="Outcome">See <see cref="RaidOutcomes"/>.</param>
/// <param name="Items">The carried items as a flat list.</param>
public sealed record RaidResult(string TicketId, long UserId, long Revision, string Outcome, IReadOnlyList<CarriedItem> Items)
{
    /// <summary>The experience the player earned in the raid.</summary>
    public long Experience { get; init; }

    /// <summary>Seconds between the player's spawn and the end of their raid; zero when they never spawned.</summary>
    public double Seconds { get; init; }

    /// <summary>
    /// The goals of accepted quests that got further in the raid, as far as the player keeps it. Raid decides what they keep,
    /// and leaves out goals Host counts itself (<see cref="QuestAction.CountsOwnedItems"/>).
    /// </summary>
    public IReadOnlyList<QuestProgress> Quests { get; init; } = [];

    /// <summary>The ids of the texts of the Codex the player unlocked in the raid. They stay unlocked whatever the outcome.</summary>
    public IReadOnlyList<int> CodexTexts { get; init; } = [];

    /// <summary>What the raid counted about the player, for their statistics.</summary>
    public IReadOnlyList<PlayerStat> Stats { get; init; } = [];

    /// <summary>
    /// What the plugins of the raid tell their halves in Host about the player, by plugin id (<see cref="PluginResults"/>); null when none has
    /// anything to tell. Nothing else in the result depends on it.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, JsonElement>? Plugins { get; init; }
}

/// <summary>Validation of raid results.</summary>
public static class RaidResults
{
    private static readonly HashSet<string> s_singlePlaces = new(StringComparer.Ordinal)
    {
        CarriedPlaces.Augment,
        CarriedPlaces.Shield,
        CarriedPlaces.MainWeapon,
        CarriedPlaces.SecondaryWeapon,
    };

    private static readonly HashSet<string> s_listPlaces = new(StringComparer.Ordinal)
    {
        CarriedPlaces.Backpack,
        CarriedPlaces.QuickUse,
        CarriedPlaces.SafePockets,
        CarriedPlaces.Auxiliary,
    };

    /// <summary>Checks a result for internal consistency.</summary>
    /// <exception cref="InvalidDataException">The result is malformed.</exception>
    public static void Validate(RaidResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!Guid.TryParseExact(result.TicketId, "D", out Guid ticket) || ticket.ToString("D") != result.TicketId)
        {
            throw new InvalidDataException("Invalid raid result ticket");
        }

        if (result.UserId <= 0 || result.Revision < 0 || result.Experience < 0 || !double.IsFinite(result.Seconds) || result.Seconds < 0
            || result.Outcome is not (RaidOutcomes.Extracted or RaidOutcomes.Lost or RaidOutcomes.Returned)
            || result.Items is not { Count: <= InventorySnapshots.MaximumItems } || !QuestProgressLists.Valid(result.Quests)
            || !CodexTextLists.Valid(result.CodexTexts) || !PlayerStatLists.Valid(result.Stats))
        {
            throw new InvalidDataException("Invalid raid result identity, experience, time, outcome, size, quest progress, Codex texts or statistics");
        }

        HashSet<(string, int)> positions = [];
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (CarriedItem? carried in result.Items)
        {
            if (carried is null)
            {
                throw new InvalidDataException("Raid result contains a null carried item");
            }

            if (carried.Item is null || carried.Place is null
                || !(s_singlePlaces.Contains(carried.Place) || s_listPlaces.Contains(carried.Place)))
            {
                throw new InvalidDataException("Invalid carried item place");
            }

            InventoryItem item = carried.Item;
            if (carried.Slot < 0 || (carried.Slot != 0 && s_singlePlaces.Contains(carried.Place))
                || !positions.Add((carried.Place, carried.Slot)))
            {
                throw new InvalidDataException("Invalid or duplicate carried item slot");
            }

            if (result.Outcome == RaidOutcomes.Lost && carried.Place != CarriedPlaces.SafePockets)
            {
                throw new InvalidDataException("A lost raid carries only safe pocket items");
            }

            if (!ValidItem(item) || !ids.Add(item.InstanceId))
            {
                throw new InvalidDataException("Invalid or duplicate carried item");
            }

            if (carried.Mods is null)
            {
                throw new InvalidDataException("Invalid carried item mods");
            }

            HashSet<int> modSlots = [];
            foreach (CarriedMod mod in carried.Mods)
            {
                if (mod is not { Slot: >= 0, Item: { Amount: 1 } modItem } || !modSlots.Add(mod.Slot)
                    || !ValidItem(modItem) || !ids.Add(modItem.InstanceId))
                {
                    throw new InvalidDataException("Invalid or duplicate carried mod");
                }
            }

            if (carried.Skin is { } skin && (skin.Amount != 1 || !ValidItem(skin) || !ids.Add(skin.InstanceId)))
            {
                throw new InvalidDataException("Invalid or duplicate carried skin");
            }
        }
    }

    private static bool ValidItem(InventoryItem item) => InventorySnapshots.ValidId(item.InstanceId) && item.GameAssetId != 0
        && !HasSlots(item.Slots) && item.Amount > 0 && double.IsFinite(item.Durability) && double.IsFinite(item.MaxDurability)
        && item.Durability >= 0 && item.Durability <= item.MaxDurability;

    // Carried items are flat records: slots come from JSON, so a missing list is as invalid as a non-empty one.
    private static bool HasSlots(IReadOnlyList<string>? slots) => slots is null || slots.Count != 0;
}
