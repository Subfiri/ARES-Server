using System.Globalization;
using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// The expression tree of a projected inventory: its root with the wheel slots, each with its wheel, whose action slots list
/// the emotes the player chose. The emotes themselves are unlock items at the top level, each one instance whatever slot
/// lists it. Only the first wheel holds emotes: the menu fills no other, and a raid shows no other.
/// </summary>
internal sealed class EmoteBranches
{
    private readonly Dictionary<string, int> _slots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _emotes;
    private readonly EmoteRules _rules;
    private readonly Func<long, string> _instanceId;
    private readonly long?[] _saved;

    /// <summary>Builds the tree of <paramref name="inventory"/>.</summary>
    /// <param name="rules">The emotes and the tree.</param>
    /// <param name="inventory">The inventory.</param>
    /// <param name="instanceId">The instance id of an owned emote.</param>
    /// <param name="structure">Makes the node of an asset at a structural path with its ordered children.</param>
    internal EmoteBranches(EmoteRules rules, PlayerInventory inventory, Func<long, string> instanceId, Func<long, string, IReadOnlyList<string>, InventoryItem> structure)
    {
        _rules = rules;
        _instanceId = instanceId;
        _saved = rules.Saved(inventory);
        long?[] held = rules.Wheel(inventory);
        _emotes = inventory.Unlocks.Where(asset => rules.Catalog.Find(asset) is not null).ToDictionary(instanceId, StringComparer.Ordinal);
        List<InventoryItem> items = [];
        Items = items.AsReadOnly();
        ExpressionItem root = rules.Catalog.ExpressionRoot;
        _ = Node(root, "emotes", [.. root.Children.Select(WheelSlot)]);
        return;

        string WheelSlot(long assetId, int index)
        {
            ExpressionItem slot = rules.Catalog.Expression(assetId);
            ExpressionItem wheel = rules.Catalog.Expression(slot.DefaultChild!.Value);
            string path = "emotes/" + Text(index);
            string[] actions = [.. wheel.Children.Select((action, place) => ActionSlot(action, path + "/wheel/" + Text(place), place, isFirst: index == 0))];
            return Node(slot, path, [Node(wheel, path + "/wheel", actions)]);
        }

        string ActionSlot(long assetId, string path, int place, bool isFirst)
        {
            string id = Node(rules.Catalog.Expression(assetId), path, isFirst && held[place] is { } emote ? [instanceId(emote)] : []);
            if (isFirst)
            {
                _slots.Add(id, place);
            }

            return id;
        }

        string Node(ExpressionItem item, string path, IReadOnlyList<string> children)
        {
            InventoryItem node = structure(item.AssetId, path, children);
            items.Add(node);
            return node.InstanceId;
        }

        static string Text(int index) => index.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Every node of the tree, without the emotes.</summary>
    internal IReadOnlyList<InventoryItem> Items { get; }

    /// <summary>Whether <paramref name="instanceId"/> is a slot of the first wheel or an owned emote.</summary>
    internal bool Contains(string instanceId) => _slots.ContainsKey(instanceId) || _emotes.ContainsKey(instanceId);

    /// <summary>
    /// The saved wheel after <paramref name="moves"/>, each of which puts an owned emote in a slot of the first wheel, in batch
    /// order: it leaves the slot it was in, and the emote that slot held stays owned without one. Returns null when a move
    /// names anything else, or an emote the slot does not take. A saved emote that is not shown, because the game data does not
    /// have it at the moment, keeps its slot until another takes it. <paramref name="displaced"/> receives the instances of the
    /// emotes the moves took out of their slots, and <paramref name="changed"/> says whether any slot now holds another emote.
    /// </summary>
    internal IReadOnlyList<long?>? Equip(IEnumerable<SetItemParents> moves, ICollection<string> displaced, out bool changed)
    {
        changed = false;
        long?[] wheel = [.. _saved];
        foreach (SetItemParents move in moves)
        {
            if (!_emotes.TryGetValue(move.ItemInstanceId, out long emote) || !_slots.TryGetValue(move.ParentInstanceIds[0], out int slot)
                || !_rules.Catalog.Wheel[slot].Children.Contains(emote))
            {
                return null;
            }

            if (wheel[slot] == emote)
            {
                continue;
            }

            if (wheel[slot] is { } previous)
            {
                displaced.Add(_instanceId(previous));
            }

            if (Array.IndexOf(wheel, emote) is >= 0 and var former)
            {
                wheel[former] = null;
            }

            wheel[slot] = emote;
            changed = true;
        }

        return wheel;
    }
}
