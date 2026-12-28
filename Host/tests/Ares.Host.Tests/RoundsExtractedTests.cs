using Ares.Common.Game.Inventory;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

public sealed class RoundsExtractedTests
{
    [Fact]
    public void Projection_omits_rounds_extracted_when_unset_or_zero()
    {
        Assert.Equal(573822120, SyncedLevelTrackingItems.RoundsExtracted);
        Assert.Equal(0, PlayerInventory.Empty.KnownRaidsExtracted);

        InventorySnapshot empty = InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, PlayerInventory.Empty).Snapshot;
        Assert.DoesNotContain(empty.Items, item => item.GameAssetId == SyncedLevelTrackingItems.RoundsExtracted);

        PlayerInventory playedOnly = PlayerInventory.Empty with { RaidsPlayed = 3, RaidsExtracted = 0 };
        InventorySnapshot snapshot = InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, playedOnly).Snapshot;
        Assert.Contains(snapshot.Items, item => item.GameAssetId == SyncedLevelTrackingItems.RoundsPlayed && item.Amount == 3);
        Assert.DoesNotContain(snapshot.Items, item => item.GameAssetId == SyncedLevelTrackingItems.RoundsExtracted);
    }

    [Fact]
    public void Projection_includes_rounds_extracted_alongside_rounds_played()
    {
        PlayerInventory inventory = PlayerInventory.Empty with { RaidsPlayed = 5, RaidsExtracted = 3 };
        Assert.Equal(3, inventory.KnownRaidsExtracted);

        InventorySnapshot snapshot = InventoryProjection.Create(TestCatalog.Real, TestDatabase.UserId, inventory).Snapshot;
        InventoryItem played = Assert.Single(snapshot.Items, item => item.GameAssetId == SyncedLevelTrackingItems.RoundsPlayed);
        InventoryItem extracted = Assert.Single(snapshot.Items, item => item.GameAssetId == SyncedLevelTrackingItems.RoundsExtracted);
        Assert.Equal(5, played.Amount);
        Assert.Equal(3, extracted.Amount);
        Assert.Equal("ares-raids-extracted-3", extracted.ETag);
        Assert.Equal(OwnedItem.FullDurability, extracted.Durability);
        Assert.Equal(OwnedItem.FullDurability, extracted.MaxDurability);
    }
}
