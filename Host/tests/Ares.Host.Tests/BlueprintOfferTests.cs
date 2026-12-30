using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>Verifies non-outpost blueprint and crafting unlock invariants without requiring a database or real game data.</summary>
public sealed class BlueprintOfferTests
{
    private const string Crafting = "Crafting";

    [Fact]
    public void Unrequired_non_outpost_blueprints_have_visible_default_recipes()
    {
        // Arpeggio Blueprint, Rattler Blueprint, and Door Blocker Blueprint correspond to visible recipes that require no unlock.
        (long OfferId, string ExpectedTitle)[] offers =
        [
            (760238027, "Damaged  Arpeggio"),
            (574941463, "Damaged Rattler"),
            (528254777, "Door Blocker"),
        ];

        Assert.All(offers, expected =>
        {
            OfferDescription offer = Assert.Single(TestCatalog.Content.WorkshopOffers, candidate => candidate.OfferId == expected.OfferId);
            Assert.Equal(Crafting, offer.OfferType);
            Assert.Equal(expected.ExpectedTitle, offer.Title);
            Assert.True(offer.IsVisible);
            Assert.Empty(offer.RequiredItems);
        });
    }

    [Fact]
    public void Every_hidden_crafting_offer_requires_at_least_one_unlock_item()
    {
        OfferDescription[] hidden = [.. TestCatalog.Content.WorkshopOffers.Where(offer => offer.OfferType == Crafting && !offer.IsVisible)];

        Assert.NotEmpty(hidden);
        Assert.All(hidden, offer => Assert.NotEmpty(offer.RequiredItems));
    }
}
