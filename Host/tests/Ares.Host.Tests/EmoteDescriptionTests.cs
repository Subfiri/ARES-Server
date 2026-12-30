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

        ItemDescription[] descriptions = [.. EmoteDescriptions.Of(emotes)];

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
    public void Emote_descriptions_cover_synthetic_defaults_and_wheel_entries_with_distinct_asset_ids()
    {
        EmoteCatalog emotes = new SyntheticGameData().Build().Emotes;
        ItemDescription[] descriptions = [.. EmoteDescriptions.Of(emotes)];
        Dictionary<long, ItemDescription> byId = descriptions.ToDictionary(item => item.GameAssetId);

        Assert.NotEmpty(descriptions);
        Assert.Equal(descriptions.Length, byId.Count);
        Assert.All(emotes.DefaultEmotes, emote =>
        {
            Assert.True(byId.ContainsKey(emote.AssetId));
            Assert.Equal(EmoteProtocol.ItemType, byId[emote.AssetId].ItemType);
            Assert.Contains(ItemDataRules.UniqueTag, byId[emote.AssetId].Tags);
        });
        Assert.All(emotes.DefaultWheel.Where(emote => emote is not null), emote =>
            Assert.True(byId.ContainsKey(emote!.AssetId)));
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
