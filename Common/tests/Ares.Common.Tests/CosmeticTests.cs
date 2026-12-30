using System.Collections.Immutable;
using Ares.Common.Game.Cosmetics;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game;
using Ares.Structs.Game.Cosmetics;

namespace Ares.Common.Tests;

/// <summary>
/// The cosmetic catalogue and skin selections, on a made-up customization tree, and on the extracted game data in the
/// real-data tests (<see cref="RealGameData.DirectoryVariable"/>).
/// </summary>
public sealed class CosmeticTests
{
    // Root → Outfit, Hair (walk order); Outfit holds Plain (default) or Fancy; Fancy has Colour (Basic default, Red) and
    // Mask (On default, Off); Hair holds Short (default) or Long.
    private const long Root = 10;
    private const long Outfit = 20;
    private const long Hair = 30;
    private const long Plain = 40;
    private const long Fancy = 50;
    private const long Colour = 60;
    private const long Mask = 70;
    private const long Basic = 80;
    private const long Red = 90;
    private const long On = 100;
    private const long Off = 110;
    private const long Short = 120;
    private const long Long = 130;

    private static readonly ImmutableArray<CosmeticItem> s_tree =
    [
        Item(Root, GameNames.CosmeticRoots.Character, CosmeticKind.Archetype, [Outfit, Hair]),
        Item(Outfit, "Outfit", CosmeticKind.Slot, [Plain, Fancy], Plain),
        Item(Hair, "Hair", CosmeticKind.Slot, [Short, Long], Short),
        Item(Plain, "Outfit_Plain", CosmeticKind.Skin, []),
        Item(Fancy, "Outfit_Fancy", CosmeticKind.Skin, [Mask, Colour]),
        Item(Colour, "Outfit_Fancy_Colour", CosmeticKind.Slot, [Red, Basic], Basic),
        Item(Mask, "Outfit_Fancy_Mask", CosmeticKind.Slot, [On, Off], On),
        Item(Basic, "Outfit_Fancy_Colour_Basic", CosmeticKind.Part, []),
        Item(Red, "Outfit_Fancy_Colour_Red", CosmeticKind.Part, []),
        Item(On, "Outfit_Fancy_Mask_On", CosmeticKind.Part, []),
        Item(Off, "Outfit_Fancy_Mask_Off", CosmeticKind.Part, []),
        Item(Short, "Hair_Short", CosmeticKind.Part, []),
        Item(Long, "Hair_Long", CosmeticKind.Part, []),
        Item(140, GameNames.CosmeticRoots.Companion, CosmeticKind.Archetype, []),
    ];

    [Fact]
    public void The_registry_hash_combines_each_asset_ids_halves_in_net_index_order()
    {
        Assert.Equal(0, CosmeticNetRegistry.Hash([]));
        Assert.Equal(44080, CosmeticNetRegistry.Hash([1]));
        Assert.Equal(54479, CosmeticNetRegistry.Hash([-2144948459, 1580756609]));
        Assert.Equal(21024, CosmeticNetRegistry.Hash([-684951495, 4000001, 4000002]));
    }

    [Fact]
    public void An_empty_appearance_selects_every_slots_default_by_net_index()
    {
        CosmeticCatalog cosmetics = Catalog();

        SkinSelection selection = SkinSelections.Build(cosmetics, cosmetics.ByName[GameNames.CosmeticRoots.Character], new Dictionary<long, long>());

        Assert.Equal(CosmeticNetRegistry.Hash(s_tree.Select(item => item.AssetId)), selection.RegistryHash);
        Assert.Equal(cosmetics.RegistryHash, selection.RegistryHash);
        Assert.Equal(Indices(cosmetics, Plain, Short), selection.NetIndices);
    }

    [Fact]
    public void A_chosen_item_is_followed_by_its_own_slots_and_invalid_choices_fall_back_to_the_default()
    {
        CosmeticCatalog cosmetics = Catalog();
        CosmeticItem root = cosmetics.Get(Root);

        SkinSelection fancy = SkinSelections.Build(cosmetics, root, new Dictionary<long, long> { [Outfit] = Fancy, [Colour] = Red, [Hair] = Long });
        SkinSelection invalid = SkinSelections.Build(cosmetics, root, new Dictionary<long, long> { [Outfit] = Fancy, [Mask] = Red, [Hair] = 999 });

        Assert.Equal(Indices(cosmetics, Fancy, On, Red, Long), fancy.NetIndices);
        Assert.Equal(Indices(cosmetics, Fancy, On, Basic, Short), invalid.NetIndices);
        Assert.DoesNotContain(CosmeticNetRegistry.DefaultIndex, fancy.NetIndices);
        Assert.Throws<ArgumentException>(() => SkinSelections.Build(cosmetics, cosmetics.Get(Outfit), new Dictionary<long, long>()));
    }

    [Fact]
    public void Default_choices_cover_the_slots_of_every_item_a_slot_can_hold()
    {
        CosmeticCatalog cosmetics = Catalog();

        IReadOnlyDictionary<long, long> defaults = SkinSelections.DefaultChoices(cosmetics, cosmetics.Get(Root));

        Assert.Equal(new Dictionary<long, long> { [Outfit] = Plain, [Hair] = Short, [Colour] = Basic, [Mask] = On }, defaults);
        Assert.Equal(SkinSelections.Build(cosmetics, cosmetics.Get(Root), new Dictionary<long, long>()).NetIndices,
            SkinSelections.Build(cosmetics, cosmetics.Get(Root), defaults).NetIndices);
    }

    [Fact]
    public void Game_data_with_a_tree_the_walk_cannot_follow_or_without_a_root_is_refused()
    {
        Assert.Throws<GameDataException>(() => Catalog([.. s_tree.Reverse()]));
        Assert.Throws<GameDataException>(() => Catalog(Replace(Item(Hair, "Hair", CosmeticKind.Slot, [Short, Long]))));
        Assert.Throws<GameDataException>(() => Catalog(Replace(Item(Hair, "Hair", CosmeticKind.Slot, [Short, Long], Basic))));
        Assert.Throws<GameDataException>(() => Catalog(Replace(Item(Hair, "Hair", CosmeticKind.Slot, [Short, Colour], Short))));
        Assert.Throws<GameDataException>(() => Catalog(Replace(Item(Fancy, "Outfit_Fancy", CosmeticKind.Skin, [Mask, Basic]))));
        Assert.Throws<GameDataException>(() => Catalog(Replace(Item(Fancy, "Outfit_Fancy", CosmeticKind.Skin, [Mask, 999]))));
        Assert.Throws<GameDataException>(() => Catalog(Replace(Item(Long, "Hair_Long", CosmeticKind.Skin, [Hair]))));
        Assert.Throws<GameDataException>(() => Catalog(Replace(Item(140, "DA_OI_Other", CosmeticKind.Archetype, []))));
    }

    [Fact]
    public void Skin_selections_guard_null_arguments_and_cycles_in_caller_root()
    {
        CosmeticCatalog cosmetics = Catalog();
        CosmeticItem root = cosmetics.Get(Root);
        Dictionary<long, long> choices = [];

        Assert.Throws<ArgumentNullException>(() => SkinSelections.Build(null!, root, choices));
        Assert.Throws<ArgumentNullException>(() => SkinSelections.Build(cosmetics, null!, choices));
        Assert.Throws<ArgumentNullException>(() => SkinSelections.Build(cosmetics, root, null!));
        Assert.Throws<ArgumentNullException>(() => SkinSelections.DefaultChoices(null!, root));
        Assert.Throws<ArgumentNullException>(() => SkinSelections.DefaultChoices(cosmetics, null!));

        CosmeticItem cyclicRoot = Item(Plain, "Outfit_Plain", CosmeticKind.Skin, [Outfit]);
        InvalidOperationException cycle = Assert.Throws<InvalidOperationException>(() => SkinSelections.Build(cosmetics, cyclicRoot, choices));
        Assert.Contains("cycle", cycle.Message);
        Assert.Contains("Outfit_Plain", cycle.Message);
    }

    [Fact]
    public void The_made_up_game_data_resolves_both_customization_roots()
    {
        GameDataSet data = SyntheticGameData.Create();

        Assert.Equal(GameNames.CosmeticRoots.Character, data.Names.CharacterCosmetics.TechnicalName);
        Assert.Equal(GameNames.CosmeticRoots.Companion, data.Names.CompanionCosmetics.TechnicalName);
        Assert.Single(SkinSelections.Build(data.Cosmetics, data.Names.CharacterCosmetics, new Dictionary<long, long>()).NetIndices);
    }

    [RealDataFact]
    public void The_extracted_registry_matches_the_game_and_the_default_walk_has_sixteen_slots()
    {
        GameDataSet data = RealGameData.Data;
        CosmeticCatalog cosmetics = data.Cosmetics;

        Assert.Equal(2772, cosmetics.All.Length);
        Assert.Equal(5164, cosmetics.RegistryHash);
        Assert.Equal(2, cosmetics.All.Count(item => item.Kind == CosmeticKind.Archetype));
        SkinSelection selection = SkinSelections.Build(cosmetics, data.Names.CharacterCosmetics, new Dictionary<long, long>());
        Assert.Equal(16, selection.NetIndices.Count);
        Assert.Equal(11, data.Names.CharacterCosmetics.Children.Count);
        Assert.Equal(2, data.Names.CompanionCosmetics.Children.Count);
        Assert.Equal(cosmetics.ByName["DA_OI_Outfit_Recruit"].AssetId,
            SkinSelections.DefaultChoices(cosmetics, data.Names.CharacterCosmetics)[cosmetics.ByName["DA_OI_Outfit"].AssetId]);
    }

    [RealDataFact]
    public void Every_extracted_part_skin_and_inner_slot_has_its_in_game_name()
    {
        GameDataSet data = RealGameData.Data;
        CosmeticCatalog cosmetics = data.Cosmetics;
        HashSet<long> rootSlots = [.. data.Names.CharacterCosmetics.Children, .. data.Names.CompanionCosmetics.Children];

        // The Outpost mannequin's own slots and their empty choices are nameless; it offers the character's named items.
        CosmeticItem[] mannequin = [.. cosmetics.All.Where(item => item.Tags.Contains("Character.Archetype.Mannequin"))];
        Assert.Equal(8, mannequin.Length);
        Assert.All(mannequin, item => Assert.Null(item.DisplayName));
        Assert.All(cosmetics.All.Except(mannequin), item => Assert.Equal(item.Kind == CosmeticKind.Archetype || rootSlots.Contains(item.AssetId), item.DisplayName is null));
        Assert.Equal("Nessuno", cosmetics.ByName["DA_OI_Outfit_Bandit"].DisplayName);
        Assert.Equal("Bandit", cosmetics.ByName["DA_OI_BackpackContainer_FringeBag"].DisplayName);
        Assert.Equal("Dead Eye", cosmetics.ByName["DA_OI_Outfit_Buttero"].DisplayName);
        Assert.Equal("White", cosmetics.ByName["DA_OI_Outfit_Recruit_Color_White"].DisplayName);
    }

    private static CosmeticCatalog Catalog(ImmutableArray<CosmeticItem>? tree = null) =>
        new SyntheticGameData().With(content => content with { Cosmetics = tree ?? Sorted(s_tree) }).Build().Cosmetics;

    private static ImmutableArray<CosmeticItem> Replace(CosmeticItem item) => Sorted(s_tree.Select(row => row.AssetId == item.AssetId ? item : row));

    private static ImmutableArray<CosmeticItem> Sorted(IEnumerable<CosmeticItem> items) => [.. items.OrderBy(item => item.AssetId)];

    private static ushort[] Indices(CosmeticCatalog cosmetics, params long[] items) => [.. items.Select(item => cosmetics.NetIndex(item)!.Value)];

    private static CosmeticItem Item(long assetId, string name, CosmeticKind kind, long[] children, long? defaultChild = null) =>
        new(assetId, name, kind, [], children, defaultChild, null);
}
