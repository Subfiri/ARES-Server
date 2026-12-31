using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

internal sealed partial class InventoryRules
{
    /// <summary>
    /// Puts skin <paramref name="skinAssetId"/> on the item whose skin slot is <paramref name="slotInstanceId"/> in the client
    /// view <paramref name="before"/>. The skin the item wore is gone. Returns null with the reason when there is no such slot,
    /// it does not allow the skin, or the item wears that skin already.
    /// </summary>
    private PlayerInventory? PutOnSkin(PlayerInventory inventory, long skinAssetId, string? slotInstanceId, IReadOnlyDictionary<string, InventoryItem> before,
        string etag, long updatedAt, out string rejection)
    {
        rejection = "invalid_skin_slot";
        if (slotInstanceId is null || !before.TryGetValue(slotInstanceId, out InventoryItem? slot)
            || before.Values.FirstOrDefault(shown => shown.Slots.Contains(slotInstanceId)) is not { } holder
            || Find(inventory, holder.InstanceId) is not var (area, item)
            || catalog.Items.SkinSlot(catalog.AssetId(item.Type)) != slot.GameAssetId
            || !catalog.Items.Skins.Allows(catalog.AssetId(item.Type), skinAssetId))
        {
            return null;
        }

        if (item.Skin?.AssetId == skinAssetId)
        {
            rejection = "already_owned";
            return null;
        }

        rejection = "";
        return Replace(inventory, area, item.InstanceId, item with { Skin = new OwnedSkin(Guid.NewGuid().ToString("D"), skinAssetId, etag, updatedAt) });
    }
}
