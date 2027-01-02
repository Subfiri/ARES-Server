using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text.Json;
using Ares.Common.Game.Codex;
using Ares.Common.Game.Quests;
using Ares.Common.Game.Skills;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Inventory;

/// <summary>A player's inventory at one revision, including the roots selected for a raid.</summary>
public sealed record InventorySnapshot(long UserId, long Revision, IReadOnlyList<InventoryItem> Items, IReadOnlyList<string> LoadoutRoots);

/// <summary>What one player enters a raid with: the immutable item tree, the skills and recipes they have unlocked, and their quests.</summary>
public sealed record PlayerLoadout(long UserId, long Revision, IReadOnlyList<InventoryItem> Items)
{
    /// <summary>The unlocked skills.</summary>
    public IReadOnlyList<SkillRank> Skills { get; init; } = [];

    /// <summary>The recipe unlocks the player owns, by item asset id, such as those of learned blueprints: some recipes need one.</summary>
    public IReadOnlyList<long> RecipeUnlocks { get; init; } = [];

    /// <summary>The quests the player has accepted, with their progress.</summary>
    public IReadOnlyList<AcceptedQuest> Quests { get; init; } = [];

    /// <summary>
    /// How many of each item the accepted quests want the player to own (<see cref="QuestAction.CountsOwnedItems"/>) lie in the
    /// stash; items with none there are left out.
    /// </summary>
    public IReadOnlyList<ItemAssetAmount> QuestItemsInStash { get; init; } = [];

    /// <summary>Equipped weapon/item skin asset id per <c>ItemSkinSlot</c> asset id for raid weapon visual replication.</summary>
    public IReadOnlyDictionary<long, long> EquippedItemSkins { get; init; } = new Dictionary<long, long>();

    /// <summary>The ids of the texts of the Codex the player has yet to unlock and can unlock in a raid.</summary>
    public IReadOnlyList<int> LockedCodexTexts { get; init; } = [];

    /// <summary>What the player's buff gives them in the raid.</summary>
    public RaidBonuses Bonuses { get; init; } = RaidBonuses.None;
}

/// <summary>What a player has more of in a raid, from the Expeditions they departed with.</summary>
/// <param name="Experience">Share of the raid's experience earned on top (0.05 is 5%).</param>
/// <param name="Repair">Durability a repair restores on top, as a fraction of the item's greatest.</param>
public sealed record RaidBonuses(double Experience, double Repair)
{
    /// <summary>No buff.</summary>
    public static RaidBonuses None { get; } = new(0, 0);

    internal bool IsValid => Experience is >= 0 and <= Most && Repair is >= 0 and <= Most;

    private const double Most = 100;
}

/// <summary>Acknowledges the exact player revision and item tree accepted by Raid.</summary>
public sealed record LoadoutReceipt(long UserId, long Revision, string Sha256);

/// <summary>Validation and defensive copies shared by inventory storage and raid admission.</summary>
public static class InventorySnapshots
{
    /// <summary>
    /// Largest selected item tree accepted for a Raid handoff. The largest augment frame (Looting Mk. 2, 22 backpack
    /// slots) fills about 320 nodes with a fully modded weapon with a skin in every slot that takes one, so the bound
    /// leaves room for it.
    /// </summary>
    public const int MaximumItems = 512;

    /// <summary>
    /// Menu inventory also includes the empty frames needed for local augment changes, the customization branches, up
    /// to every cosmetic of the game data, and the largest stash, full of modded weapons with skins.
    /// </summary>
    public const int MaximumSnapshotItems = 16384;

    private const int MaximumRecipeUnlocks = 4096;
    private const int MaximumDepth = 32;
    private const int MaximumTextLength = 128;

    /// <summary>Validates a snapshot and copies its lists so the caller cannot change it afterwards.</summary>
    public static InventorySnapshot Copy(InventorySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.UserId <= 0 || snapshot.Revision < 0 || snapshot.Items is null || snapshot.LoadoutRoots is null
            || snapshot.Items.Count > MaximumSnapshotItems || snapshot.LoadoutRoots.Count > MaximumItems)
        {
            throw new InvalidDataException("Invalid inventory identity, revision or size");
        }

        Dictionary<string, InventoryItem> items = new(StringComparer.Ordinal);
        HashSet<string> children = new(StringComparer.Ordinal);
        foreach (InventoryItem? item in snapshot.Items)
        {
            if (item is null)
            {
                throw new InvalidDataException("Inventory contains a null item");
            }

            ReadOnlyCollection<string> slots = Freeze(item.Slots);
            if (!ValidId(item.InstanceId) || item.GameAssetId == 0 || item.Amount <= 0
                || slots.Count > MaximumSnapshotItems
                || !double.IsFinite(item.Durability) || !double.IsFinite(item.MaxDurability)
                || item.Durability < 0 || item.MaxDurability < item.Durability
                || !ValidText(item.LockedInRound) || !ValidText(item.ETag) || item.UpdatedAt < 0
                || !items.TryAdd(item.InstanceId, item with { Slots = slots }))
            {
                throw new InvalidDataException("Invalid or duplicate inventory item");
            }

            if (slots.Any(child => !ValidId(child) || !children.Add(child)))
            {
                throw new InvalidDataException("Invalid or multiply owned inventory slot reference");
            }
        }

        if (children.Any(child => !items.ContainsKey(child)))
        {
            throw new InvalidDataException("Inventory references a missing item");
        }

        HashSet<string> visited = new(StringComparer.Ordinal);
        foreach (string root in items.Keys.Where(id => !children.Contains(id)))
        {
            Visit(root, 0);
        }

        if (visited.Count != items.Count)
        {
            throw new InvalidDataException("Inventory contains a cycle");
        }

        HashSet<string> loadout = new(StringComparer.Ordinal);
        if (snapshot.LoadoutRoots.Any(root => !ValidId(root) || !items.ContainsKey(root) || children.Contains(root) || !loadout.Add(root)))
        {
            throw new InvalidDataException("Loadout selections must be distinct inventory roots");
        }

        return snapshot with { Items = Array.AsReadOnly<InventoryItem>([.. items.Values]), LoadoutRoots = Freeze(snapshot.LoadoutRoots) };

        void Visit(string id, int depth)
        {
            if (depth > MaximumDepth || !visited.Add(id))
            {
                throw new InvalidDataException("Inventory tree is cyclic or too deep");
            }

            foreach (string child in items[id].Slots)
            {
                Visit(child, depth + 1);
            }
        }
    }

    /// <summary>Copies the selected trees, excluding items kept in the stash, with the player's unlocked <paramref name="skills"/> and <paramref name="recipeUnlocks"/>, if any.</summary>
    public static PlayerLoadout Loadout(InventorySnapshot snapshot, IReadOnlyList<SkillRank>? skills = null, IReadOnlyList<long>? recipeUnlocks = null)
    {
        InventorySnapshot copy = Copy(snapshot);
        Dictionary<string, InventoryItem> items = copy.Items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
        List<InventoryItem> selected = [];
        foreach (string root in copy.LoadoutRoots)
        {
            Add(root);
        }

        return Copy(new PlayerLoadout(copy.UserId, copy.Revision, selected.AsReadOnly()) { Skills = skills ?? [], RecipeUnlocks = recipeUnlocks ?? [] });

        void Add(string id)
        {
            InventoryItem item = items[id];
            selected.Add(item);
            foreach (string child in item.Slots)
            {
                Add(child);
            }
        }
    }

    /// <summary>Validates and freezes the item tree, skills, recipe unlocks and quests received by a raid.</summary>
    public static PlayerLoadout Copy(PlayerLoadout loadout)
    {
        ArgumentNullException.ThrowIfNull(loadout);
        if (loadout.Items is null || loadout.Items.Count > MaximumItems)
        {
            throw new InvalidDataException("Invalid player loadout size");
        }

        ReadOnlyCollection<long> unlocks = Freeze(loadout.RecipeUnlocks);
        if (unlocks.Count > MaximumRecipeUnlocks || unlocks.Contains(0) || unlocks.Distinct().Count() != unlocks.Count)
        {
            throw new InvalidDataException("Invalid recipe unlocks");
        }

        ReadOnlyCollection<ItemAssetAmount> stashed = Freeze(loadout.QuestItemsInStash);
        if (stashed.Count > QuestProgressLists.Maximum || stashed.Any(item => item is not { GameAssetId: not 0, Amount: > 0 }) || stashed.DistinctBy(item => item.GameAssetId).Count() != stashed.Count)
        {
            throw new InvalidDataException("Invalid quest items in the stash");
        }

        if (loadout.EquippedItemSkins is null || loadout.EquippedItemSkins.Count > MaximumRecipeUnlocks)
        {
            throw new InvalidDataException("Invalid equipped item skins");
        }

        Dictionary<long, long> equippedItemSkins = new(loadout.EquippedItemSkins.Count);
        foreach ((long slot, long skin) in loadout.EquippedItemSkins.OrderBy(entry => entry.Key))
        {
            if (slot == 0 || skin == 0)
            {
                throw new InvalidDataException("Invalid equipped item skins");
            }

            equippedItemSkins.Add(slot, skin);
        }

        InventorySnapshot copy = Copy(new InventorySnapshot(loadout.UserId, loadout.Revision, loadout.Items, []));
        return new PlayerLoadout(copy.UserId, copy.Revision, copy.Items)
        {
            Skills = SkillRanks.Copy(loadout.Skills),
            RecipeUnlocks = unlocks,
            Quests = QuestProgressLists.Copy(loadout.Quests),
            QuestItemsInStash = stashed,
            EquippedItemSkins = equippedItemSkins.AsReadOnly(),
            LockedCodexTexts = CodexTextLists.Valid(loadout.LockedCodexTexts) ? Freeze(loadout.LockedCodexTexts) : throw new InvalidDataException("Invalid Codex texts"),
            Bonuses = loadout.Bonuses is { IsValid: true } bonuses ? bonuses : throw new InvalidDataException("Invalid bonuses"),
        };
    }

    /// <summary>Compares a retry with the original snapshot, including ordered slot references, skills, recipe unlocks, quests, equipped item skins, Codex texts and bonuses.</summary>
    public static bool Same(PlayerLoadout left, PlayerLoadout right)
    {
        if (left.UserId != right.UserId || left.Revision != right.Revision || left.Items.Count != right.Items.Count || !left.Skills.SequenceEqual(right.Skills)
            || !left.RecipeUnlocks.SequenceEqual(right.RecipeUnlocks) || !QuestProgressLists.Same(left.Quests, right.Quests)
            || !left.QuestItemsInStash.SequenceEqual(right.QuestItemsInStash)
            || !left.LockedCodexTexts.SequenceEqual(right.LockedCodexTexts)
            || left.Bonuses != right.Bonuses
            || left.EquippedItemSkins.Count != right.EquippedItemSkins.Count
            || !left.EquippedItemSkins.All(entry => right.EquippedItemSkins.TryGetValue(entry.Key, out long skin) && skin == entry.Value))
        {
            return false;
        }

        Dictionary<string, InventoryItem> items = right.Items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
        return left.Items.All(item => items.TryGetValue(item.InstanceId, out InventoryItem? other)
            && item with { Slots = other.Slots } == other && item.Slots.SequenceEqual(other.Slots));
    }

    /// <summary>Requires exactly one validated loadout per reserved player, or supplies empty loadouts for older callers.</summary>
    public static IReadOnlyList<PlayerLoadout> ForPlayers(IReadOnlyList<long> players, IReadOnlyList<PlayerLoadout>? loadouts)
    {
        ArgumentNullException.ThrowIfNull(players);
        if (players.Count == 0 || players.Any(player => player <= 0) || players.Distinct().Count() != players.Count)
        {
            throw new InvalidDataException("Invalid loadout membership");
        }

        if (loadouts is null)
        {
            return Array.AsReadOnly<PlayerLoadout>([.. players.Select(player => new PlayerLoadout(player, 0, []))]);
        }

        if (loadouts.Count != players.Count || loadouts.Any(loadout => loadout is not { UserId: > 0 })
            || !loadouts.Select(loadout => loadout.UserId).Order().SequenceEqual(players.Order()))
        {
            throw new InvalidDataException("Loadouts do not match the reserved players");
        }

        return Array.AsReadOnly<PlayerLoadout>([.. loadouts.Select(Copy).OrderBy(loadout => loadout.UserId)]);
    }

    /// <summary>Hashes a validated snapshot in canonical item order; slot order remains significant.</summary>
    public static LoadoutReceipt Receipt(PlayerLoadout loadout)
    {
        PlayerLoadout copy = Copy(loadout);
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(copy with { Items = [.. copy.Items.OrderBy(item => item.InstanceId, StringComparer.Ordinal)] });
        return new LoadoutReceipt(copy.UserId, copy.Revision, Convert.ToHexStringLower(SHA256.HashData(data)));
    }

    internal static bool ValidId(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= MaximumTextLength
        && value.All(character => !char.IsControl(character));

    private static bool ValidText(string? value) => value is { Length: <= MaximumTextLength };

    private static ReadOnlyCollection<T> Freeze<T>(IReadOnlyList<T>? values) => values is null
        ? throw new InvalidDataException("Inventory contains a null list")
        : Array.AsReadOnly<T>([.. values]);
}
