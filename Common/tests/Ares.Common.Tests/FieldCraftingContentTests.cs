using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

/// <summary><c>field-crafting.json</c> and <c>field-salvage.json</c> in a content folder: what raiders make and take apart during a raid.</summary>
public sealed class FieldCraftingContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-field-" + Guid.NewGuid().ToString("N"));

    private static FieldCraftingContent Shipped => ShippedContent.Value.FieldCrafting;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Every_recipe_needs_a_skill_and_takes_and_gives_something()
    {
        Assert.Contains(AresContent.FieldCraftingFile, AresContent.FileNames);
        Assert.Contains(AresContent.FieldSalvageFile, AresContent.FileNames);
        Assert.NotEmpty(Shipped.Recipes);
        Assert.All(Shipped.Recipes, recipe =>
        {
            Assert.NotEmpty(recipe.RequiredItems);
            Assert.NotEmpty(Assert.IsType<ItemAmountsOfferCost>(recipe.Cost).ItemAmounts);
            Assert.NotEmpty(recipe.RewardPackage.RewardedItems);
        });
    }

    [Fact]
    public void Each_item_is_salvaged_by_one_offer_that_takes_one_of_it()
    {
        Assert.Equal(Shipped.SalvageOutputs.Count, Shipped.Salvages.Count);
        Assert.All(Shipped.Salvages, offer =>
        {
            ItemAssetAmount taken = Assert.Single(Assert.IsType<ItemAmountsOfferCost>(offer.Cost).ItemAmounts);
            Assert.Equal(1, taken.Amount);
            Assert.Equal(Shipped.SalvageOutputs[taken.GameAssetId], offer.RewardPackage.RewardedItems.Select(item => new ItemAssetAmount(item.GameAssetId, item.Amount)));
        });
    }

    [Theory]
    [InlineData("craftTimeoutSeconds", 0, "craftTimeoutSeconds must be")]
    [InlineData("repairMultiplier", 0, "repairMultiplier must be")]
    [InlineData("repairMultiplier", -1, "repairMultiplier must be")]
    [InlineData("owner", 511, "is the owner of")]
    public void A_setting_that_makes_no_sense_is_refused(string field, int value, string problem) => Refused(AresContent.FieldCraftingFile, file => file[field] = value, problem);

    [Fact]
    public void A_free_recipe_an_offer_of_another_file_and_an_item_salvaged_twice_or_for_nothing_are_refused()
    {
        Refused(AresContent.FieldCraftingFile, file => file["recipes"]![0]!["cost"] = new JsonArray(), "must cost something");
        Refused(AresContent.FieldCraftingFile, file => file["recipes"]![0]!["rewards"]![0]!["amount"] = 0, "in amounts of 1 to");
        Refused(AresContent.FieldCraftingFile, file => file["recipes"]![0]!["rewards"]![0]!["amount"] = FieldCraftingContent.MostItems + 1, "in amounts of 1 to");
        Refused(AresContent.FieldCraftingFile, file => file["recipes"]![0]!["offerId"] = ShippedContent.Value.WorkshopOffers[0].OfferId, "which another offer file lists too");
        Refused(AresContent.FieldSalvageFile, file => file["items"]![0]!["outputs"] = new JsonArray(), "must give at least one item");
        Refused(AresContent.FieldSalvageFile, file => file["items"]![0]!["outputs"]![0]!["amount"] = FieldCraftingContent.MostItems + 1, "in amounts of 1 to");
        Refused(AresContent.FieldSalvageFile, file => file["items"]![0]!["gameAssetId"] = file["items"]![1]!["gameAssetId"]!.GetValue<long>(), "twice");
    }

    [Fact]
    public void Null_documents_or_non_positive_and_empty_salvage_outputs_are_rejected()
    {
        FieldCraftingDocument crafting = new(1, 5, 1, []);
        FieldSalvageDocument salvage = new(2, []);
        Func<string, string, AresContentException> invalid = (_, message) => new AresContentException(message);

        Assert.Throws<ArgumentNullException>(() => new FieldCraftingContent(null!, salvage, invalid));
        Assert.Throws<ArgumentNullException>(() => new FieldCraftingContent(crafting, null!, invalid));
        Assert.Throws<ArgumentNullException>(() => new FieldCraftingContent(crafting, salvage, null!));
        Assert.Contains("recipes must be an array", Assert.Throws<AresContentException>(() => new FieldCraftingContent(crafting with { Recipes = null! }, salvage, invalid)).Message);
        Assert.Contains("items must be an array", Assert.Throws<AresContentException>(() => new FieldCraftingContent(crafting, salvage with { Items = null! }, invalid)).Message);

        SyntheticGameData synthetic = new();
        foreach (string name in ItemTechnicalNames.All)
        {
            _ = synthetic.AddItem(name);
        }

        GameDataSet data = synthetic.AddItem("DA_Item_Synthetic_Part").Build();
        BackendItemContent content = new([], [], 0, 0, new Dictionary<long, IReadOnlyList<ItemAssetAmount>>(), new Dictionary<long, long>());
        LoadoutDefinitions items = new(data, content);
        long partId = data.Items.ByTechnicalName["DA_Item_Synthetic_Part"].AssetId;

        Assert.False(FieldCraftingContent.Salvageable(items, partId, []));
        Assert.False(FieldCraftingContent.Salvageable(items, partId, [null!]));
        Assert.False(FieldCraftingContent.Salvageable(items, partId, [new ItemAssetAmount(partId, 0)]));
        Assert.False(FieldCraftingContent.Salvageable(items, partId, [new ItemAssetAmount(partId, -1)]));
        Assert.True(FieldCraftingContent.Salvageable(items, partId, [new ItemAssetAmount(partId, 1)]));
    }

    private void Refused(string name, Action<JsonObject> change, string problem)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, name);
        JsonObject file = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        change(file);
        File.WriteAllText(path, file.ToJsonString());

        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));

        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
        Assert.Contains(".json", error.Message, StringComparison.Ordinal);
    }
}
