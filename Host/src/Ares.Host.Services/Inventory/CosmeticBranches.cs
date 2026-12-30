using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Cosmetics;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// The customization branches of a projected inventory. Each tree root lists its slots; each slot holds one item (its
/// equipped choice, else its default); each held or owned item lists its own slots, so an unequipped skin keeps its own
/// choices; every owned item no slot holds sits at the top level. Each cosmetic asset has one instance, whose id derives
/// from the player and the asset's name, so equipping only changes which slot lists an item.
/// </summary>
internal sealed class CosmeticBranches
{
    private readonly Dictionary<string, CosmeticItem> _byInstance = new(StringComparer.Ordinal);
    private readonly Dictionary<long, string> _instances = [];
    private readonly CosmeticRules _rules;

    /// <summary>Builds the branches of <paramref name="cosmetics"/>; none when it is null.</summary>
    /// <param name="rules">The customization trees.</param>
    /// <param name="cosmetics">The owned cosmetics and look.</param>
    /// <param name="structure">Makes the node of an asset at a structural path with its ordered children.</param>
    internal CosmeticBranches(CosmeticRules rules, PlayerCosmetics? cosmetics, Func<long, string, IReadOnlyList<string>, InventoryItem> structure)
    {
        _rules = rules;
        List<InventoryItem> items = [];
        Items = items.AsReadOnly();
        if (cosmetics is null)
        {
            return;
        }

        IReadOnlyDictionary<long, long> equipped = cosmetics.Equipped;
        CosmeticItem[] owned = [.. cosmetics.Owned.Distinct().Select(rules.Catalog.Find).OfType<CosmeticItem>()
            .Where(item => item.Kind is CosmeticKind.Part or CosmeticKind.Skin)];
        HashSet<long> held = [];
        foreach (CosmeticItem item in rules.Roots.Concat(owned))
        {
            CollectHeld(item);
        }

        foreach (CosmeticItem item in rules.Roots.Concat(owned.Where(item => !held.Contains(item.AssetId))))
        {
            _ = Place(item);
        }

        return;

        void CollectHeld(CosmeticItem item)
        {
            foreach (CosmeticItem slot in item.Children.Select(rules.Catalog.Get))
            {
                CosmeticItem child = rules.Held(slot, equipped);
                if (held.Add(child.AssetId))
                {
                    CollectHeld(child);
                }
            }
        }

        string Place(CosmeticItem item)
        {
            IReadOnlyList<long> children = item.Kind == CosmeticKind.Slot ? [rules.Held(item, equipped).AssetId] : CosmeticCatalog.ListedChildren(item);
            List<string> childIds = [.. children.Select(child => Place(rules.Catalog.Get(child)))];
            InventoryItem node = structure(item.AssetId, "cosmetics/" + item.TechnicalName, childIds.AsReadOnly());
            items.Add(node);
            _byInstance.Add(node.InstanceId, item);
            _instances.Add(item.AssetId, node.InstanceId);
            return node.InstanceId;
        }
    }

    /// <summary>Every node of the branches.</summary>
    internal IReadOnlyList<InventoryItem> Items { get; }

    /// <summary>Whether <paramref name="instanceId"/> is a node of the branches.</summary>
    internal bool Contains(string instanceId) => _byInstance.ContainsKey(instanceId);

    /// <summary>
    /// Equips each moved item in the slot it moves into, in batch order; the item the slot held goes to the top level with
    /// its own slots. Returns null when a move names something other than a part or skin of the branches, or a parent
    /// that is not a slot of the branches listing that item. <paramref name="displaced"/> receives the instances the moves
    /// took out of their slots, and <paramref name="changed"/> says whether any slot now holds another item.
    /// </summary>
    internal PlayerCosmetics? Equip(PlayerCosmetics cosmetics, IEnumerable<SetItemParents> moves, ICollection<string> displaced, out bool changed)
    {
        changed = false;
        Dictionary<long, long> equipped = new(cosmetics.Equipped);
        List<string> stagedDisplaced = [];
        bool anyChanged = false;
        foreach (SetItemParents move in moves)
        {
            if (move is null
                || move.ParentInstanceIds is not { Count: 1 } parents
                || move.ItemInstanceId is null
                || parents[0] is null
                || !_byInstance.TryGetValue(move.ItemInstanceId, out CosmeticItem? item) || item.Kind is not (CosmeticKind.Part or CosmeticKind.Skin)
                || !_byInstance.TryGetValue(parents[0], out CosmeticItem? slot) || slot.Kind != CosmeticKind.Slot
                || !slot.Children.Contains(item.AssetId))
            {
                return null;
            }

            CosmeticItem previous = _rules.Held(slot, equipped);
            equipped[slot.AssetId] = item.AssetId;
            if (previous.AssetId == item.AssetId)
            {
                continue;
            }

            stagedDisplaced.Add(_instances[previous.AssetId]);
            anyChanged = true;
        }

        if (!anyChanged)
        {
            return cosmetics;
        }

        foreach (string id in stagedDisplaced)
        {
            displaced.Add(id);
        }

        changed = true;
        return cosmetics with { Equipped = equipped.AsReadOnly() };
    }
}
