using Ares.Common.Game.Content;
using Ares.Common.Game.Cosmetics;
using Ares.Common.Game.Identity;
using Ares.Common.GameData;
using Ares.Structs.Game.Cosmetics;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// The customization trees Host serves in the inventory: the cosmetic items of the game data, the character's and the
/// companion's roots, and the seed a new inventory starts with. Built once at startup.
/// </summary>
internal sealed class CosmeticRules
{
    /// <summary>Builds the rules.</summary>
    /// <exception cref="AresContentException">The cosmetic seed does not fit the game data.</exception>
    internal CosmeticRules(GameDataSet data, AresContent content)
    {
        Catalog = data.Cosmetics;
        Character = data.Names.CharacterCosmetics;
        Roots = [Character, data.Names.CompanionCosmetics];
        Seed = content.CosmeticSeed(data);
        Grantable = [.. Catalog.All.Where(item => item.Kind is CosmeticKind.Part or CosmeticKind.Skin).OrderBy(item => item.TechnicalName, StringComparer.Ordinal)];
        GrantableNames = [.. Grantable.Select(item => item.TechnicalName)];
    }

    /// <summary>The parts and skins an inventory can own, by technical name.</summary>
    internal IReadOnlyList<CosmeticItem> Grantable { get; }

    /// <summary>Technical names of the parts and skins an inventory can own.</summary>
    internal IReadOnlyList<string> GrantableNames { get; }

    /// <summary>The cosmetic items.</summary>
    internal CosmeticCatalog Catalog { get; }

    /// <summary>The root of the raider's customization tree.</summary>
    private CosmeticItem Character { get; }

    /// <summary>The roots of the trees the inventory shows, in serving order.</summary>
    internal IReadOnlyList<CosmeticItem> Roots { get; }

    /// <summary>The owned items and starting look of a new inventory.</summary>
    internal CosmeticSeed Seed { get; }

    /// <summary>The cosmetics of a new inventory: the seed's owned items and look.</summary>
    internal PlayerCosmetics Initial => new(Seed.Owned, Seed.Look);

    /// <summary>The parts and skins of <paramref name="set"/>.</summary>
    internal IReadOnlyList<CosmeticItem> Items(CosmeticSet set) => set switch
    {
        CosmeticSet.Starter => [.. Seed.Owned.Select(Catalog.Get)],
        _ => Grantable,
    };

    /// <summary>
    /// <paramref name="cosmetics"/> owning the parts and skins <paramref name="items"/> too, in order, each slot of a newly
    /// owned item without a choice holding its default; unchanged when all are already owned. <paramref name="granted"/>
    /// receives how many items became owned.
    /// </summary>
    internal PlayerCosmetics Grant(PlayerCosmetics cosmetics, IEnumerable<CosmeticItem> items, out int granted)
    {
        ArgumentNullException.ThrowIfNull(cosmetics);
        ArgumentNullException.ThrowIfNull(items);
        HashSet<long> owned = [.. cosmetics.Owned];
        List<long> added = [];
        Dictionary<long, long> equipped = new(cosmetics.Equipped);
        foreach (CosmeticItem item in items)
        {
            if (!owned.Add(item.AssetId))
            {
                continue;
            }

            added.Add(item.AssetId);
            foreach (long slot in item.Children)
            {
                CosmeticItem slotItem = Catalog.Get(slot);
                equipped.TryAdd(slot, slotItem.DefaultChild
                    ?? throw new InvalidOperationException($"Cosmetic slot {slotItem.TechnicalName} has no default child."));
            }
        }

        granted = added.Count;
        return granted == 0 ? cosmetics : new PlayerCosmetics([.. cosmetics.Owned, .. added], equipped.AsReadOnly());
    }

    /// <summary>The item <paramref name="slot"/> holds: its choice in <paramref name="equipped"/> when that is one of its children, else its default.</summary>
    internal CosmeticItem Held(CosmeticItem slot, IReadOnlyDictionary<long, long> equipped)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(equipped);
        long id = equipped.TryGetValue(slot.AssetId, out long chosen) && slot.Children.Contains(chosen)
            ? chosen
            : slot.DefaultChild ?? throw new InvalidOperationException($"Cosmetic slot {slot.TechnicalName} has no default child.");
        return Catalog.Get(id);
    }

    /// <summary>The raider's appearance for a raid: the skin selection of the character tree as <paramref name="cosmetics"/> equips it.</summary>
    internal PlayerAppearance Appearance(long userId, PlayerCosmetics? cosmetics)
    {
        SkinSelection selection = SkinSelections.Build(Catalog, Character, cosmetics?.Equipped ?? new Dictionary<long, long>());
        return new PlayerAppearance(userId, selection.RegistryHash, selection.NetIndices);
    }
}
