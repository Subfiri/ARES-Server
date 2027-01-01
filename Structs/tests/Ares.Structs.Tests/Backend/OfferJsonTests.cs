using System.Text.Json;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Structs.Tests.Backend;

public sealed class OfferJsonTests
{
    private const long TraderAssetId = 1_000_001;
    private const long PriceAssetId = 1_000_002;
    private const long RewardAssetId = 1_000_003;

    private static readonly OfferDescription s_offer = new(42, "Permanent", "Offer", "", TraderAssetId, 0, true, [],
        new OfferCostPackage([new OfferCostItem(PriceAssetId, 3, 1.0)]), new ItemAmountsOfferCost([new ItemAssetAmount(PriceAssetId, 3)]),
        new OfferRewardPackage([new OfferRewardedItem(RewardAssetId, 1, 1.0, [], "", 0, HideInUi: false)]), 0, OfferDescription.NoDate,
        OfferDescription.NoDate, new OfferLimit(0, 0));

    [Fact]
    public void An_offer_writes_every_member_the_trade_screen_reads()
    {
        OfferDescription offer = s_offer;
        using JsonDocument document = JsonDocument.Parse(JsonSerializer.Serialize(offer, BackendJson.Options));
        JsonElement root = document.RootElement;

        Assert.Equal(
            ["offerId", "offerType", "title", "localizedDescription", "ownerGameAssetId", "durationInSeconds", "isVisible", "requiredItems",
                "costPackage", "cost", "rewardPackage", "orderIndex", "startDate", "endDate", "limited"],
            root.EnumerateObject().Select(property => property.Name));
        Assert.Equal(TraderAssetId, root.GetProperty("ownerGameAssetId").GetInt64());
        Assert.Equal(OfferDescription.NoDate, root.GetProperty("endDate").GetInt64());
        JsonElement cost = root.GetProperty("cost");
        Assert.Equal(["discriminant", "itemAmounts"], cost.EnumerateObject().Select(property => property.Name));
        Assert.Equal("itemAmounts", cost.GetProperty("discriminant").GetString());
        Assert.Equal(["gameAssetId", "amount"], cost.GetProperty("itemAmounts")[0].EnumerateObject().Select(property => property.Name));
        Assert.Equal(["gameAssetId", "amount", "durability"],
            root.GetProperty("costPackage").GetProperty("costItems")[0].EnumerateObject().Select(property => property.Name));
        Assert.Equal(["gameAssetId", "amount", "durability", "slots", "aliasInstanceId", "maxAmount", "hideInUi"],
            root.GetProperty("rewardPackage").GetProperty("rewardedItems")[0].EnumerateObject().Select(property => property.Name));
        Assert.Equal(["refreshInterval", "maxAmount"], root.GetProperty("limited").EnumerateObject().Select(property => property.Name));
        Assert.Equal(offer, JsonSerializer.Deserialize<OfferDescription>(root.GetRawText(), BackendJson.Options)! with
        {
            RequiredItems = offer.RequiredItems,
            CostPackage = offer.CostPackage,
            Cost = offer.Cost,
            RewardPackage = offer.RewardPackage,
        });
    }

    [Fact]
    public void A_scrap_value_cost_writes_its_items_tags_and_value_next_to_the_discriminant()
    {
        OfferCost cost = new ItemScrapValueOfferCost([PriceAssetId], ["UI.Category"], 60_000);

        string json = JsonSerializer.Serialize(cost, BackendJson.Options);

        Assert.Equal($$"""{"discriminant":"itemScrapValue","itemIds":[{{PriceAssetId}}],"itemTags":["UI.Category"],"value":60000}""", json);
        ItemScrapValueOfferCost read = Assert.IsType<ItemScrapValueOfferCost>(JsonSerializer.Deserialize<OfferCost>(json, BackendJson.Options));
        Assert.Equal((60_000L, PriceAssetId, "UI.Category"), (read.Value, Assert.Single(read.ItemIds), Assert.Single(read.ItemTags)));
    }

    [Fact]
    public void An_accept_offer_operation_reads_its_offer_times_and_payment()
    {
        long offerId = s_offer.OfferId;
        string json = $$"""
            {"requestId":"r","operations":[{"discriminator":"acceptOffer","offerId":{{offerId}},"times":2,"payment":[],"paymentByAmounts":[{"itemInstanceId":"metal","amount":3}]}]}
            """;
        InventoryOperationsRequest request = JsonSerializer.Deserialize<InventoryOperationsRequest>(json, BackendJson.Options)!;

        AcceptOffer purchase = Assert.IsType<AcceptOffer>(Assert.Single(request.Operations!));
        Assert.Equal((offerId, 2L), (purchase.OfferId, purchase.Times));
        Assert.Empty(purchase.Payment!);
        Assert.Equal([new ItemAmountToConsume("metal", 3)], purchase.PaymentByAmounts!);
        Assert.StartsWith("""{"discriminator":"acceptOffer",""", JsonSerializer.Serialize<InventoryOperation>(purchase, BackendJson.Options), StringComparison.Ordinal);
    }

    [Fact]
    public void An_offer_transaction_writes_the_official_members()
    {
        const string Owner = "6a1f5b0e-0c3e-4a4b-9a43-6f1f0a3a1c11";
        const string Id = "0b8f3d0c-5a7e-4f3c-8d36-2b51c2f8e0a4";
        OfferTransaction transaction = new(3, 0, s_offer.OfferId, Owner, 1_761_782_400, Id);

        string json = JsonSerializer.Serialize(new TimedOfferTransactionsResponse([transaction]), BackendJson.Options);

        Assert.Equal($$"""{"timedOfferTransactions":[{"amount":3,"durationInSeconds":0,"offerId":42,"ownerInstanceId":"{{Owner}}","startTime":1761782400,"transactionId":"{{Id}}"}]}""",
            json);
        Assert.Equal(transaction, Assert.Single(JsonSerializer.Deserialize<TimedOfferTransactionsResponse>(json, BackendJson.Options)!.TimedOfferTransactions));
    }

    [Fact]
    public void A_changeset_carries_created_and_updated_offer_transactions()
    {
        ChangedOfferTransaction transaction = new("transaction", s_offer.OfferId, 1, 1_761_782_400);
        Changeset changes = Changeset.Empty with { Offers = new OfferChanges([transaction], [transaction with { Amount = 2 }], []) };

        using JsonDocument document = JsonDocument.Parse(JsonSerializer.Serialize(changes, BackendJson.Options));
        JsonElement offers = document.RootElement.GetProperty("offers");

        Assert.Equal(["transactionsCreated", "transactionsUpdated", "transactionsDeleted"], offers.EnumerateObject().Select(property => property.Name));
        Assert.Equal("""{"id":"transaction","offerId":42,"amount":1,"startTime":1761782400}""", offers.GetProperty("transactionsCreated")[0].GetRawText());
        Assert.Equal(2, offers.GetProperty("transactionsUpdated")[0].GetProperty("amount").GetInt64());
        Assert.Equal(0, offers.GetProperty("transactionsDeleted").GetArrayLength());
    }
}
