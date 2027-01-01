using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ares.Common.Game.Content;
using Ares.Common.Game.Quests;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

/// <summary>Layers of changes on top of the shipped content: what each kind of change does, and which layer an error names.</summary>
public sealed partial class ContentLayersTests : IDisposable
{
    private const string Shared = "shared";
    private const string Mine = "mine";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-layers-" + Guid.NewGuid().ToString("N"));

    private static OfferDescription Offer => ShippedContent.Value.TraderOffers[3];

    private string Merged => Path.Combine(_directory, "merged");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Without_a_change_the_content_folder_itself_is_used_and_an_old_merge_is_gone()
    {
        Directory.CreateDirectory(Merged);
        File.WriteAllText(Path.Combine(Merged, "old.json"), "{}");
        Directory.CreateDirectory(Path.Combine(_directory, Mine));
        ContentLayers layers = Layers();

        Assert.Equal(ShippedContent.Directory, layers.Load().Directory);
        Assert.Empty(layers.Files);
        Assert.False(Directory.Exists(Merged));
    }

    [Fact]
    public void A_file_changes_only_the_members_it_holds()
    {
        Write(Mine, AresContent.PlayerDamageFile, """{"hitZones": {"headTop": 0.2}, "downed": {"immunitySeconds": 3}}""");
        ContentLayers layers = Layers();

        AresContent content = layers.Load();

        Assert.Equal(Merged, content.Directory);
        Assert.Equal(new ContentLayerFile(Mine, AresContent.PlayerDamageFile, 2), Assert.Single(layers.Files));
        JsonNode expected = Shipped(AresContent.PlayerDamageFile);
        expected["hitZones"]!["headTop"] = 0.2;
        expected["downed"]!["immunitySeconds"] = 3;
        Assert.True(JsonNode.DeepEquals(expected, Result(AresContent.PlayerDamageFile)));
        Assert.All(AresContent.FileNames.Where(file => file != AresContent.PlayerDamageFile),
            file => Assert.Equal(File.ReadAllBytes(Path.Combine(ShippedContent.Directory, file)), File.ReadAllBytes(Path.Combine(Merged, file))));
    }

    [Fact]
    public void A_price_is_changed_in_one_place_and_the_offer_stays_where_it_is()
    {
        long item = Assert.IsType<ItemAmountsOfferCost>(Offer.Cost).ItemAmounts[0].GameAssetId;
        Write(Mine, AresContent.TraderOffersFile, $$"""[{"offerId": {{Offer.OfferId}}, "cost": {"itemAmounts": [{"gameAssetId": {{item}}, "amount": 777}]} }]""");

        AresContent content = Layers().Load();

        Assert.Equal(ShippedContent.Value.TraderOffers.Select(offer => offer.OfferId), content.TraderOffers.Select(offer => offer.OfferId));
        OfferDescription changed = content.TraderOffers[3];
        Assert.Equal([new ItemAssetAmount(item, 777)], Assert.IsType<ItemAmountsOfferCost>(changed.Cost).ItemAmounts);
        Assert.Equal([new OfferCostItem(item, 777, 1)], changed.CostPackage.CostItems);
        Assert.Equal(Offer.RewardPackage.RewardedItems[0].GameAssetId, changed.RewardPackage.RewardedItems[0].GameAssetId);
    }

    [Fact]
    public void A_price_of_another_kind_replaces_the_old_one()
    {
        Write(Mine, AresContent.TraderOffersFile, $$"""
            [{"offerId": {{Offer.OfferId}}, "cost": {"discriminant": "itemScrapValue", "itemIds": [], "itemTags": ["Item.Type.Trinket"], "value": 900} }]
            """);

        OfferDescription changed = Layers().Load().TraderOffers[3];

        Assert.Equal(900, Assert.IsType<ItemScrapValueOfferCost>(changed.Cost).Value);
        Assert.Empty(changed.CostPackage.CostItems);
    }

    [Fact]
    public void Lists_inside_the_entries_of_a_list_merge_too()
    {
        JsonNode seller = Shipped(AresContent.WorkshopOffersFile)[1]!;
        long offer = seller["offers"]![0]!["offerId"]!.GetValue<long>();
        long item = Assert.IsType<ItemAmountsOfferCost>(Offer.Cost).ItemAmounts[0].GameAssetId;
        Write(Mine, AresContent.WorkshopOffersFile, $$"""
            [{"name": "{{seller["name"]}}", "offers": [{"offerId": {{offer}}, "cost": [{"gameAssetId": {{item}}, "amount": 9}]}]}]
            """);

        AresContent content = Layers().Load();

        Assert.Equal(ShippedContent.Value.WorkshopOffers.Count, content.WorkshopOffers.Count);
        Assert.Equal([new ItemAssetAmount(item, 9)], Assert.IsType<ItemAmountsOfferCost>(content.WorkshopOffers.Single(changed => changed.OfferId == offer).Cost).ItemAmounts);
    }

    [Fact]
    public void Remove_takes_out_an_entry_or_a_member()
    {
        Write(Mine, AresContent.TraderOffersFile, $$"""[{"offerId": {{Offer.OfferId}}, "$remove": true}]""");
        Write(Mine, AresContent.LootContentsFile, """{"profiles": [{"name": "Fridges", "firstStackTier": {"$remove": true}}]}""");
        ContentLayers layers = Layers();

        AresContent content = layers.Load();

        Assert.Equal(ShippedContent.Value.TraderOffers.Select(offer => offer.OfferId).Where(id => id != Offer.OfferId), content.TraderOffers.Select(offer => offer.OfferId));
        JsonObject fridges = Result(AresContent.LootContentsFile)["profiles"]!.AsArray().Single(profile => (string?)profile!["name"] == "Fridges")!.AsObject();
        Assert.False(fridges.ContainsKey("firstStackTier"));
        Assert.True(fridges.ContainsKey("tiers"));
        Assert.Equal([1, 1], layers.Files.Select(file => file.Changes));
    }

    [Fact]
    public void An_added_loot_rule_goes_last_where_it_wins()
    {
        Write(Mine, AresContent.LootRulesFile, """{"rules": [{"name": "Mine", "spawnChance": 1}, {"name": "Server racks", "groupFill": {"2": 1}}]}""");

        _ = Layers().Load();

        JsonArray rules = Result(AresContent.LootRulesFile)["rules"]!.AsArray();
        Assert.Equal([.. Shipped(AresContent.LootRulesFile)["rules"]!.AsArray().Select(rule => (string?)rule!["name"]), "Mine"], rules.Select(rule => (string?)rule!["name"]));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"0": 6, "1": 4, "2": 1}"""), rules[0]!["groupFill"]));
    }

    [Fact]
    public void A_list_without_a_key_is_replaced_whole()
    {
        JsonNode kit = Shipped(AresContent.FreeLoadoutFile)["kits"]![2]!;
        Write(Mine, AresContent.FreeLoadoutFile, $$"""{"kits": [{{kit.ToJsonString()}}]}""");

        _ = Layers().Load();

        Assert.True(JsonNode.DeepEquals(kit, Assert.Single(Result(AresContent.FreeLoadoutFile)["kits"]!.AsArray())));
    }

    [Fact]
    public void The_later_layer_wins_and_can_change_what_an_earlier_one_added()
    {
        Write(Shared, AresContent.PlayerDamageFile, """{"damageMultiplier": 2, "healthFloor": 5}""");
        Write(Shared, AresContent.LootRulesFile, """{"rules": [{"name": "Shared", "spawnChance": 1}]}""");
        Write(Mine, AresContent.PlayerDamageFile, """{"damageMultiplier": 3}""");
        Write(Mine, AresContent.LootRulesFile, """{"rules": [{"name": "Shared", "spawnChance": 0.5}]}""");

        _ = Layers().Load();

        JsonNode damage = Result(AresContent.PlayerDamageFile);
        Assert.Equal((3, 5), ((int)damage["damageMultiplier"]!, (int)damage["healthFloor"]!));
        Assert.Equal(0.5, (double)Result(AresContent.LootRulesFile)["rules"]!.AsArray()[^1]!["spawnChance"]!);
    }

    [Theory]
    [InlineData("player-damage.json", """{"healthFlor": 5}""", "healthFlor: ARES knows no such field")]
    [InlineData("player-damage.json", """{"healthFloor": "five"}""", "healthFloor: is not the kind of value")]
    [InlineData("player-damage.json", """{"damageMultiplier": -1}""", "damageMultiplier")]
    [InlineData("player-damage.json", "{\n\"healthFloor\": 5\n\"lethal\": true}", "is not valid JSON in line 3")]
    [InlineData("player-damage.json", """{"lethal": true, "lethal": false}""", "is not valid JSON")]
    [InlineData("player-damages.json", "{}", "no content file player-damages.json")]
    [InlineData("arcs/player-damage.json", "{}", "no content file arcs/player-damage.json")]
    [InlineData("trader-offers.json", """[{"offerId": 1, "$remove": true}]""", "[offerId 1]: $remove has nothing to take out")]
    [InlineData("trader-offers.json", """[{"offerId": 1, "title": "Gone"}]""", "[offerId 1]: lacks")]
    [InlineData("trader-offers.json", """[{"title": "Which?"}]""", "[0]: needs offerId")]
    [InlineData("loot-rules.json", """{"rules": [{"name": "A", "spawnChance": 1}, {"name": "A", "spawnChance": 0}]}""", "rules[name A]: is there twice")]
    [InlineData("loot-rules.json", """{"rules": [{"name": "Server racks", "$remove": false}]}""", "rules[name Server racks]: $remove can only be true")]
    [InlineData("loot-rules.json", """{"rules": [{"name": "Server racks", "spawnChanse": 1}]}""", "rules[name Server racks].spawnChanse: ARES knows no such field")]
    [InlineData("arcs/wasp.json", """{"damage": {"$remove": 1}}""", "damage: $remove can only be true")]
    public void An_error_names_the_layer_its_file_and_the_place(string file, string changes, string expected)
    {
        Write(Shared, AresContent.PlayerDamageFile, """{"damageMultiplier": 2}""");
        Write(Mine, file, changes);

        string message = Assert.Throws<AresContentException>(() => Layers().Load()).Message;

        Assert.StartsWith($"{Mine}: {Path.Combine(_directory, Mine, file)}: ", message, StringComparison.Ordinal);
        Assert.Contains(expected, message, StringComparison.Ordinal);
        Assert.DoesNotContain(Merged, message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_slots_of_a_container_stay_what_the_game_has()
    {
        foreach ((string file, ItemDescription container) in new[]
        {
            (AresContent.StashFile, ShippedContent.Value.Stash.Tiers[1]),
            (AresContent.LoadoutFile, ShippedContent.Value.Loadout.Definitions.First(definition => definition.SlotConfig is ItemSlotArray)),
        })
        {
            long slots = Assert.IsType<ItemSlotArray>(container.SlotConfig).NumberOfSlots;
            foreach (long other in new[] { slots - 1, slots + 1 })
            {
                Write(Mine, file, $$"""{"definitions": [{"gameAssetId": {{container.GameAssetId}}, "slotConfig": {"numberOfSlots": {{other}}} }]}""");

                string message = Assert.Throws<AresContentException>(() => Layers().Load()).Message;

                Assert.StartsWith($"{Mine}: {Path.Combine(_directory, Mine, file)}: definitions[gameAssetId {container.GameAssetId}].slotConfig.numberOfSlots: must stay {slots}",
                    message, StringComparison.Ordinal);
            }

            File.Delete(Path.Combine(_directory, Mine, file));
        }
    }

    [Fact]
    public void A_container_of_unknown_size_cannot_be_added()
    {
        JsonNode added = Shipped(AresContent.StashFile)["definitions"]!.AsArray().First(definition => (long)definition!["gameAssetId"]! == ShippedContent.Value.Stash.Tiers[^1].GameAssetId)!;
        added["gameAssetId"] = 5;
        Write(Mine, AresContent.StashFile, $$"""{"definitions": [{{added.ToJsonString()}}]}""");

        string message = Assert.Throws<AresContentException>(() => Layers().Load()).Message;

        Assert.Contains("definitions[gameAssetId 5]: ", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_problem_with_containers_is_named_at_once()
    {
        IReadOnlyList<ItemDescription> sizes = ShippedContent.Value.Stash.Tiers;
        Write(Mine, AresContent.StashFile, $$"""
            {"definitions": [
                {"gameAssetId": {{sizes[1].GameAssetId}}, "slotConfig": {"numberOfSlots": 1} },
                {"gameAssetId": {{sizes[2].GameAssetId}}, "slotConfig": {"numberOfSlots": 2} },
                {"gameAssetId": {{sizes[3].GameAssetId}}, "$remove": true}
            ]}
            """);

        string message = Assert.Throws<AresContentException>(() => Layers().Load()).Message;

        foreach (ItemDescription size in sizes.Skip(1).Take(3))
        {
            Assert.Contains($"definitions[gameAssetId {size.GameAssetId}]", message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_price_of_a_stash_size_can_change()
    {
        long first = ShippedContent.Value.Stash.FirstContainerAssetId;
        ItemAssetAmount price = Assert.Single(Assert.IsType<ItemAmountsOfferCost>(ShippedContent.Value.Stash.Tiers[0].Upgrade!.Cost).ItemAmounts);
        Write(Mine, AresContent.StashFile, $$"""
            {"definitions": [{"gameAssetId": {{first}}, "upgrade": {"cost": {"itemAmounts": [{"gameAssetId": {{price.GameAssetId}}, "amount": 7}]} } }]}
            """);

        Assert.Equal([price with { Amount = 7 }], Assert.IsType<ItemAmountsOfferCost>(Layers().Load().Stash.Tiers[0].Upgrade!.Cost).ItemAmounts);
    }

    /// <summary>When this fails, an example of the page names something the shipped content no longer has.</summary>
    [Fact]
    public void The_examples_of_the_documentation_work()
    {
        string page = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "docs", "my-changes.md"));
        (string File, string Json)[] examples = [.. Example().Matches(page).Select(match => (match.Groups["file"].Value, match.Groups["json"].Value))];

        Assert.Equal(4, examples.Length);
        foreach ((string file, string json) in examples)
        {
            Write(Mine, file, json);
            ContentLayers layers = Layers();
            _ = layers.Load();
            Assert.All(layers.Files, changed => Assert.True(changed.Changes > 0));
        }
    }

    [Fact]
    public void Two_different_prices_of_an_offer_are_refused()
    {
        long item = Assert.IsType<ItemAmountsOfferCost>(Offer.Cost).ItemAmounts[0].GameAssetId;
        Write(Mine, AresContent.TraderOffersFile, $$"""
            [{"offerId": {{Offer.OfferId}}, "cost": {"itemAmounts": [{"gameAssetId": {{item}}, "amount": 5}]},
              "costPackage": {"costItems": [{"gameAssetId": {{item}}, "amount": 6, "durability": 1}]} }]
            """);

        string message = Assert.Throws<AresContentException>(() => Layers().Load()).Message;

        Assert.StartsWith(Mine, message, StringComparison.Ordinal);
        Assert.Contains($"offer {Offer.OfferId}", message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_layer_that_brought_the_problem_is_named_even_when_a_later_one_changes_the_same_file()
    {
        Write(Shared, AresContent.PlayerDamageFile, """{"damageMultiplier": -1}""");
        Write(Mine, AresContent.PlayerDamageFile, """{"healthFloor": 5}""");

        string message = Assert.Throws<AresContentException>(() => Layers().Load()).Message;

        Assert.StartsWith($"{Shared}: {Path.Combine(_directory, Shared, AresContent.PlayerDamageFile)}: ", message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Merged));
    }

    [Fact]
    public void A_change_that_breaks_another_file_is_named_too()
    {
        // The texts of the quest stay, without their quest.
        int quest = (int)Shipped(AresContent.QuestsFile).AsArray()[^1]!["gameAssetId"]!;
        Write(Mine, AresContent.QuestsFile, $$"""[{"gameAssetId": {{quest}}, "$remove": true}]""");

        string message = Assert.Throws<AresContentException>(() => Layers().Load()).Message;

        Assert.StartsWith(Mine, message, StringComparison.Ordinal);
        Assert.Contains(AresContent.QuestTextsFile, message, StringComparison.Ordinal);
        Assert.Contains($"{quest}", message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_change_can_offer_a_quest_from_the_start_that_waits_for_another()
    {
        const string Title = "The First Nomads";
        QuestDefinition shipped = ShippedContent.Value.Quests.Single(quest => quest.Description.Title == Title);
        Assert.NotEmpty(shipped.Prerequisites);
        Write(Mine, AresContent.QuestsFile, $$"""[{"gameAssetId": {{shipped.Id}}, "questEdges": []}]""");

        Assert.Empty(Layers().Load().Quests.Single(quest => quest.Description.Title == Title).Prerequisites);
    }

    [Fact]
    public void A_mistake_in_the_content_folder_is_not_blamed_on_a_layer()
    {
        string content = Path.Combine(_directory, "content");
        ShippedContent.CopyTo(content);
        File.WriteAllText(Path.Combine(content, AresContent.CarryingFile), "{}");
        Write(Mine, AresContent.PlayerDamageFile, """{"healthFloor": 5}""");

        string message = Assert.Throws<AresContentException>(() => new ContentLayers(content, [Layer(Mine)], Merged).Load()).Message;

        Assert.StartsWith(Path.Combine(content, AresContent.CarryingFile), message, StringComparison.Ordinal);
        Assert.DoesNotContain(Mine, message, StringComparison.Ordinal);
    }

    // A file the page names, and the first JSON after it.
    [GeneratedRegex("""`my-changes/(?<file>[a-z/-]+\.json)`(?:(?!```|`my-changes/).)*```json\s(?<json>.*?)```""", RegexOptions.Singleline)]
    private static partial Regex Example();

    private static JsonNode Shipped(string file) => JsonNode.Parse(File.ReadAllText(Path.Combine(ShippedContent.Directory, file)))!;

    private JsonNode Result(string file) => JsonNode.Parse(File.ReadAllText(Path.Combine(Merged, file)))!;

    private ContentLayer Layer(string name) => new(name, Path.Combine(_directory, name));

    private ContentLayers Layers() => new(ShippedContent.Directory, [Layer(Shared), Layer(Mine)], Merged);

    private void Write(string layer, string file, string changes)
    {
        string path = Path.Combine(_directory, layer, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, changes);
    }
}
