using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Cosmetics;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// Weapon/item skin branches of a projected inventory: each <c>ItemSkinSlot</c> holds at most one
/// owned compatible <c>ItemSkin</c>; unequipped owned skins sit at the top level.
/// Supports <see cref="Equip"/> for <c>SetItemParents</c> operations.
/// </summary>
internal sealed class ItemSkinBranches
{
    private readonly LegacyItemSkinCatalog _catalog;
    private readonly Dictionary<string, long> _slotByInstance = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _skinByInstance = new(StringComparer.Ordinal);
    private readonly Dictionary<long, string> _skinInstanceById = [];
    private readonly HashSet<long> _ownedSkinIds = [];

    internal ItemSkinBranches(
        LegacyItemSkinCatalog catalog,
        IReadOnlyList<long> ownedSkins,
        IReadOnlyDictionary<long, long> equippedSkins,
        Func<long, string, IReadOnlyList<string>, InventoryItem> structure)
    {
        _catalog = catalog;
        List<InventoryItem> items = [];
        Items = items.AsReadOnly();
        if (catalog.Skins.IsEmpty && catalog.Slots.IsEmpty)
        {
            return;
        }

        foreach (long id in ownedSkins.Distinct())
        {
            if (catalog.TryGetSkin(id, out _))
            {
                _ownedSkinIds.Add(id);
            }
        }

        HashSet<long> heldSkins = [];
        foreach (ItemSkinSlotItem slot in catalog.Slots)
        {
            List<string> children = [];
            if (equippedSkins.TryGetValue(slot.AssetId, out long skinId)
                && _ownedSkinIds.Contains(skinId)
                && !heldSkins.Contains(skinId)
                && catalog.IsCompatible(slot.AssetId, skinId)
                && catalog.TryGetSkin(skinId, out ItemSkinItem? skin)
                && skin is not null)
            {
                heldSkins.Add(skinId);
                if (!_skinInstanceById.TryGetValue(skinId, out string? skinInstanceId))
                {
                    InventoryItem skinNode = structure(skin.AssetId, "itemskins/skins/" + skin.TechnicalName, []);
                    items.Add(skinNode);
                    skinInstanceId = skinNode.InstanceId;
                    _skinInstanceById[skinId] = skinInstanceId;
                    _skinByInstance[skinInstanceId] = skinId;
                }
                children.Add(skinInstanceId);
            }

            InventoryItem slotNode = structure(slot.AssetId, "itemskins/slots/" + slot.TechnicalName, children.AsReadOnly());
            items.Add(slotNode);
            _slotByInstance[slotNode.InstanceId] = slot.AssetId;
        }

        foreach (long skinId in _ownedSkinIds)
        {
            if (heldSkins.Contains(skinId) || !catalog.TryGetSkin(skinId, out ItemSkinItem? skin) || skin is null)
            {
                continue;
            }

            InventoryItem skinNode = structure(skin.AssetId, "itemskins/skins/" + skin.TechnicalName, []);
            items.Add(skinNode);
            _skinInstanceById[skinId] = skinNode.InstanceId;
            _skinByInstance[skinNode.InstanceId] = skinId;
        }
    }

    internal IReadOnlyList<InventoryItem> Items { get; }

    internal bool Contains(string instanceId) =>
        _slotByInstance.ContainsKey(instanceId) || _skinByInstance.ContainsKey(instanceId);

    /// <summary>
    /// Equips each moved <c>ItemSkin</c> into its target <c>ItemSkinSlot</c>, validating ownership and compatibility.
    /// Returns null if a move is invalid.
    /// </summary>
    internal IReadOnlyDictionary<long, long>? Equip(
        IReadOnlyDictionary<long, long> currentEquipped,
        IEnumerable<SetItemParents> moves,
        ICollection<string> displaced,
        out bool changed)
    {
        changed = false;
        Dictionary<long, long> next = new(currentEquipped);
        List<string> stagedDisplaced = [];
        bool anyChanged = false;
        foreach (SetItemParents move in moves)
        {
            if (move is null
                || move.ParentInstanceIds is not { Count: 1 } parents
                || move.ItemInstanceId is null
                || parents[0] is null
                || !_skinByInstance.TryGetValue(move.ItemInstanceId, out long skinId)
                || !_ownedSkinIds.Contains(skinId)
                || !_slotByInstance.TryGetValue(parents[0], out long slotId)
                || !_catalog.IsCompatible(slotId, skinId))
            {
                return null;
            }

            if (next.TryGetValue(slotId, out long previousSkinId))
            {
                if (previousSkinId == skinId)
                {
                    continue;
                }

                if (_skinInstanceById.TryGetValue(previousSkinId, out string? previousInstanceId))
                {
                    stagedDisplaced.Add(previousInstanceId);
                }
            }

            next[slotId] = skinId;
            anyChanged = true;
        }

        if (!anyChanged)
        {
            return currentEquipped;
        }

        foreach (string id in stagedDisplaced)
        {
            displaced.Add(id);
        }

        changed = true;
        return next.AsReadOnly();
    }
}
