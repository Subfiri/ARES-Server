using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;

namespace Ares.Host.Tests;

/// <summary>Focused tests for <see cref="EmoteDescriptions"/>.</summary>
public sealed class EmoteDescriptionTests
{
    [Fact]
    public void Emote_descriptions_are_unique_non_stackable_items_with_zero_base_and_release_tags()
    {
        EmoteCatalog emotes = new SyntheticGameData().Build().Emotes;

        ItemDescription[] descriptions = [.. EmoteDescriptions.Of(emotes).Where(item => emotes.Find(item.GameAssetId) is not null)];

        Assert.Equal(emotes.All.Select(emote => emote.AssetId), descriptions.Select(item => item.GameAssetId));
        Assert.All(descriptions, item =>
        {
            Assert.Equal("Emote", item.ItemType);
            Assert.Equal(EmoteProtocol.ItemType, item.ItemType);
            Assert.Equal(1, item.MaxAmount);
            Assert.False(item.Stackable);
            Assert.True(item.Unique);
            Assert.Equal(0, item.BaseGameAssetId);
            Assert.Contains(ItemDataRules.UniqueTag, item.Tags);
            Assert.DoesNotContain(item.Tags, HasExpressionItemType);
            Assert.Equal(item.Tags.Distinct().Order(StringComparer.Ordinal), item.Tags);
        });
    }

    [Fact]
    public void The_items_of_the_wheels_say_what_each_slot_takes()
    {
        EmoteCatalog emotes = new SyntheticGameData().Build().Emotes;

        Dictionary<long, ItemDescription> served = EmoteDescriptions.Of(emotes).Where(item => emotes.Find(item.GameAssetId) is null).ToDictionary(item => item.GameAssetId);

        Assert.Equal(emotes.Expressions.Select(item => item.AssetId).Order(), served.Keys.Order());
        Assert.All(served.Values, item => Assert.Equal((EmoteProtocol.StructureItemType, 1L, false, 0L), (item.ItemType, item.MaxAmount, item.Stackable, item.BaseGameAssetId)));
        ExpressionItem root = emotes.ExpressionRoot;
        Assert.Equal(root.Children, Assert.IsType<StructuralItemSlots>(served[root.AssetId].SlotConfig).SlotAssetIds);
        ExpressionItem first = emotes.Expression(root.Children[0]);
        SingleItemSlot wheelSlot = Assert.IsType<SingleItemSlot>(served[first.AssetId].SlotConfig);
        Assert.Equal((true, first.DefaultChild!.Value), (wheelSlot.IsRequired, wheelSlot.DefaultSlotAssetId));
        Assert.Equal(emotes.Wheel.Select(slot => slot.AssetId), Assert.IsType<StructuralItemSlots>(served[first.DefaultChild.Value].SlotConfig).SlotAssetIds);
        SingleItemSlot[] slots = [.. emotes.Wheel.Select(slot => Assert.IsType<SingleItemSlot>(served[slot.AssetId].SlotConfig))];
        Assert.Equal([SyntheticEmotes.Bow, 0, SyntheticEmotes.Wave], slots.Select(slot => slot.DefaultSlotAssetId));
        Assert.All(slots, slot => Assert.False(slot.IsRequired));
        Assert.All(slots, slot => Assert.Equal([SyntheticEmotes.Bow, SyntheticEmotes.Wave], slot.AllowedSlotAssetIds));
    }

    [RealDataFact]
    public void Every_extracted_emote_is_served_as_an_item_description_without_duplicate_asset_ids()
    {
        EmoteCatalog emotes = TestCatalog.Data.Emotes;
        ItemDescription[] served = [.. TestCatalog.Real.GameData(DateTimeOffset.UnixEpoch).ItemDescriptions.ItemDescriptions];
        Dictionary<long, ItemDescription> byId = served.ToDictionary(item => item.GameAssetId);

        Assert.Equal(73, emotes.All.Length);
        Assert.All(emotes.All, emote =>
        {
            ItemDescription description = byId[emote.AssetId];
            Assert.Equal("Emote", description.ItemType);
            Assert.True(description.Unique);
            Assert.Equal(0, description.BaseGameAssetId);
            Assert.Contains(ItemDataRules.UniqueTag, description.Tags);
            Assert.DoesNotContain(description.Tags, HasExpressionItemType);
        });
    }

    private static bool HasExpressionItemType(string tag) =>
        tag.StartsWith("CharacterExpression.ItemType", StringComparison.Ordinal);
}
