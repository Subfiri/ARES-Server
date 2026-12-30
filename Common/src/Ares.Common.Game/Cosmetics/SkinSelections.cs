using Ares.Common.GameData;
using Ares.Structs.Game.Cosmetics;

namespace Ares.Common.Game.Cosmetics;

/// <summary>
/// A skin selection, as a pawn's customization component replicates it: the net registry's hash and one net index per
/// slot of the walk (<see cref="SkinSelections.Build"/>).
/// </summary>
/// <param name="RegistryHash">The net registry's hash (<see cref="CosmeticCatalog.RegistryHash"/>).</param>
/// <param name="NetIndices">The chosen item of each slot, by net index, in walk order.</param>
public sealed record SkinSelection(ushort RegistryHash, IReadOnlyList<ushort> NetIndices);

/// <summary>
/// Builds skin selections from an appearance: the chosen item of each slot, by slot asset id. A slot's choice counts only
/// when it is one of the slot's children; any other slot holds its default child.
/// </summary>
public static class SkinSelections
{
    /// <summary>
    /// The skin selection of the customization tree under <paramref name="root"/>: depth first from the root's slots, each
    /// slot gives its held item's net index and is followed by that item's own slots, siblings in
    /// <see cref="CosmeticItem.Children"/> order. Every slot is sent explicitly (never <see cref="CosmeticNetRegistry.DefaultIndex"/>).
    /// </summary>
    /// <param name="cosmetics">The cosmetic items.</param>
    /// <param name="root">The tree's root, for example <see cref="ResolvedGameNames.CharacterCosmetics"/>.</param>
    /// <param name="choices">The chosen item of each slot, by slot asset id; slots missing here hold their default child.</param>
    /// <exception cref="ArgumentException"><paramref name="root"/> is a slot.</exception>
    public static SkinSelection Build(CosmeticCatalog cosmetics, CosmeticItem root, IReadOnlyDictionary<long, long> choices)
    {
        ArgumentNullException.ThrowIfNull(cosmetics);
        ArgumentNullException.ThrowIfNull(choices);
        CheckRoot(root);
        List<ushort> indices = [];
        HashSet<long> visiting = [root.AssetId];
        AddSlots(root);
        return new SkinSelection(cosmetics.RegistryHash, indices);

        void AddSlots(CosmeticItem item)
        {
            foreach (long slotId in item.Children)
            {
                CosmeticItem slot = cosmetics.Get(slotId);
                CosmeticItem held = cosmetics.Get(Held(slot, choices));
                ushort netIndex = cosmetics.NetIndex(held.AssetId)
                    ?? throw new InvalidOperationException($"Cosmetic item {held.TechnicalName} ({held.AssetId}) is missing from the net registry.");
                indices.Add(netIndex);
                if (!visiting.Add(held.AssetId))
                {
                    throw new InvalidOperationException($"Customization tree contains a cycle through {held.TechnicalName} ({held.AssetId}).");
                }

                try
                {
                    AddSlots(held);
                }
                finally
                {
                    visiting.Remove(held.AssetId);
                }
            }
        }
    }

    /// <summary>
    /// The default child of every slot below <paramref name="root"/>, by slot asset id: the slots of every item a slot of
    /// the tree can hold, not only of the items held by default.
    /// </summary>
    /// <param name="cosmetics">The cosmetic items.</param>
    /// <param name="root">The tree's root, for example <see cref="ResolvedGameNames.CharacterCosmetics"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="root"/> is a slot.</exception>
    public static IReadOnlyDictionary<long, long> DefaultChoices(CosmeticCatalog cosmetics, CosmeticItem root)
    {
        ArgumentNullException.ThrowIfNull(cosmetics);
        CheckRoot(root);
        Dictionary<long, long> defaults = [];
        HashSet<long> seen = [root.AssetId];
        Stack<CosmeticItem> pending = new([root]);
        while (pending.TryPop(out CosmeticItem? item))
        {
            if (item.Kind == CosmeticKind.Slot)
            {
                defaults[item.AssetId] = item.DefaultChild
                    ?? throw new InvalidOperationException($"Cosmetic slot {item.TechnicalName} ({item.AssetId}) has no default child.");
            }

            foreach (long child in item.Children)
            {
                if (seen.Add(child))
                {
                    pending.Push(cosmetics.Get(child));
                }
            }
        }

        return defaults;
    }

    private static void CheckRoot(CosmeticItem root)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (root.Kind == CosmeticKind.Slot)
        {
            throw new ArgumentException($"A customization tree starts at an archetype or item, not at slot {root.TechnicalName}.", nameof(root));
        }
    }

    // The item a slot holds: its choice when that is one of its children, else its default child.
    private static long Held(CosmeticItem slot, IReadOnlyDictionary<long, long> choices) =>
        choices.TryGetValue(slot.AssetId, out long chosen) && slot.Children.Contains(chosen)
            ? chosen
            : slot.DefaultChild ?? throw new InvalidOperationException($"Cosmetic slot {slot.TechnicalName} ({slot.AssetId}) has no default child.");
}
