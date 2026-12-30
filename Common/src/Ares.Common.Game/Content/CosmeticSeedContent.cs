using System.Text.Json.Serialization;
using Ares.Common.GameData;
using Ares.Structs.Game.Cosmetics;

namespace Ares.Common.Game.Content;

/// <summary><c>cosmetics-seed.json</c> (see <see cref="CosmeticSeed"/>).</summary>
/// <param name="Owned">Technical names of the parts and skins a new account owns.</param>
/// <param name="Look">The item each slot starts with, both by technical name; a slot absent here starts with its default.</param>
internal sealed record CosmeticSeedDocument(
    [property: JsonPropertyName("owned")] IReadOnlyList<string> Owned,
    [property: JsonPropertyName("look")] IReadOnlyDictionary<string, string> Look);

/// <summary>
/// The cosmetic items a new account owns and the look it starts with. Its customization trees show the slots of the
/// character's and the companion's roots and of every owned skin, and each of those slots holds one owned item.
/// </summary>
/// <param name="Owned">Asset ids of the owned parts and skins, in file order.</param>
/// <param name="Look">The item every shown slot starts with, by slot asset id.</param>
public sealed record CosmeticSeed(IReadOnlyList<long> Owned, IReadOnlyDictionary<long, long> Look);

/// <summary>Turns <c>cosmetics-seed.json</c> into a <see cref="CosmeticSeed"/>.</summary>
internal static class CosmeticSeedContent
{
    /// <summary>
    /// Checks the seed against the game data: owned items are parts or skins of the two customization trees, each listed
    /// once, sitting in a root's slot or in a slot of an owned skin; look keys are such shown slots and values owned items
    /// of that slot; a shown slot absent from the look starts with its default, which must be owned.
    /// </summary>
    /// <param name="document">The file.</param>
    /// <param name="data">The game data: the cosmetic items and the customization tree roots.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The seed, with the starting item of every shown slot.</returns>
    public static CosmeticSeed Resolve(CosmeticSeedDocument document, GameDataSet data, Func<string, AresContentException> invalid)
    {
        CosmeticCatalog cosmetics = data.Cosmetics;
        CosmeticItem[] roots = [data.Names.CharacterCosmetics, data.Names.CompanionCosmetics];
        Dictionary<long, CosmeticItem> slotOf = [];
        Dictionary<long, CosmeticItem> ownerOf = [];
        HashSet<long> seen = [.. roots.Select(root => root.AssetId)];
        Stack<CosmeticItem> pending = new(roots);
        while (pending.TryPop(out CosmeticItem? item))
        {
            foreach (CosmeticItem child in item.Children.Select(cosmetics.Get))
            {
                (item.Kind == CosmeticKind.Slot ? slotOf : ownerOf)[child.AssetId] = item;
                if (seen.Add(child.AssetId))
                {
                    pending.Push(child);
                }
            }
        }

        List<long> owned = [];
        foreach (string name in document.Owned)
        {
            if (!cosmetics.ByName.TryGetValue(name, out CosmeticItem? item))
            {
                throw invalid($"owned: the game data has no cosmetic item {name}");
            }

            if (item.Kind is not (CosmeticKind.Part or CosmeticKind.Skin) || !slotOf.ContainsKey(item.AssetId))
            {
                throw invalid($"owned: {name} is not a part or skin of the character's or companion's customization tree");
            }

            if (owned.Contains(item.AssetId))
            {
                throw invalid($"owned lists {name} twice");
            }

            owned.Add(item.AssetId);
        }

        List<CosmeticItem> shown = [.. roots.Concat(owned.Select(cosmetics.Get).Where(item => item.Kind == CosmeticKind.Skin))
            .SelectMany(item => item.Children.Select(cosmetics.Get))];
        foreach (CosmeticItem item in owned.Select(cosmetics.Get))
        {
            CosmeticItem slot = slotOf[item.AssetId];
            if (!shown.Contains(slot))
            {
                throw invalid($"owned: {item.TechnicalName} sits in {slot.TechnicalName} of {ownerOf[slot.AssetId].TechnicalName}, which owned does not list");
            }
        }

        Dictionary<long, long> look = [];
        foreach ((string slotName, string itemName) in document.Look)
        {
            if (!cosmetics.ByName.TryGetValue(slotName, out CosmeticItem? slot) || slot.Kind != CosmeticKind.Slot)
            {
                throw invalid($"look: the game data has no cosmetic slot {slotName}");
            }

            if (!shown.Contains(slot))
            {
                throw invalid($"look: {slotName} is a slot of {(ownerOf.TryGetValue(slot.AssetId, out CosmeticItem? owner) ? owner.TechnicalName : "another tree")}, which owned does not list");
            }

            if (!cosmetics.ByName.TryGetValue(itemName, out CosmeticItem? item) || !slot.Children.Contains(item.AssetId))
            {
                throw invalid($"look: {itemName} is not an item of slot {slotName}");
            }

            if (!owned.Contains(item.AssetId))
            {
                throw invalid($"look: {itemName} for slot {slotName} is not owned");
            }

            look[slot.AssetId] = item.AssetId;
        }

        foreach (CosmeticItem slot in shown.Where(slot => !look.ContainsKey(slot.AssetId)))
        {
            if (slot.DefaultChild is not { } held)
            {
                throw invalid($"slot {slot.TechnicalName} has no default item; choose an owned item in look");
            }

            if (!owned.Contains(held))
            {
                throw invalid($"slot {slot.TechnicalName} starts with its default {cosmetics.Get(held).TechnicalName}, which owned does not list; list it or choose an owned item in look");
            }

            look[slot.AssetId] = held;
        }

        return new CosmeticSeed(owned.AsReadOnly(), look.AsReadOnly());
    }
}
