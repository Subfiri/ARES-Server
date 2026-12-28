using Ares.Common.Game.Content;
using Ares.Host.Services.Plugins;

namespace Ares.Host.Services.Inventory;

/// <summary>Builds free-loadout states from validated <see cref="FreeLoadoutRules"/>.</summary>
/// <param name="rules">The kits.</param>
/// <param name="plugins">The plugins, which may change a loadout.</param>
public sealed class FreeLoadoutConfig(FreeLoadoutRules rules, HostPlugins? plugins = null)
{
    /// <summary>
    /// Builds a fresh, isolated <see cref="PlayerLoadoutState"/> of one kit, picked using <paramref name="nextInt"/>, with newly generated
    /// instance IDs, and has the plugins change it.
    /// </summary>
    public PlayerLoadoutState BuildLoadoutState(DateTimeOffset now, Func<int, int>? nextInt = null)
    {
        long updatedAt = now.ToUnixTimeMilliseconds();
        const string ETag = "ares-free-loadout";

        FreeLoadoutKit kit = rules.RollKit(nextInt);

        PlayerLoadoutState loadout = new(
            Augment: CreateItem(rules.Augment, 1),
            Shield: CreateItem(rules.Shield, 1),
            MainWeapon: CreateItem(kit.Weapon, 1),
            SecondaryWeapon: null,
            Backpack: CreateContainer(kit.Backpack),
            QuickUse: CreateContainer(kit.QuickUse),
            SafePockets: new PlayerItemContainer([]));
        return plugins?.ChangeFreeLoadout(loadout, now) ?? loadout;

        PlayerItemContainer CreateContainer(IReadOnlyList<FreeLoadoutItem> items) =>
            new([.. items.Select((item, slot) => CreateItem(item.Item, item.Quantity, slot))]);

        OwnedItem CreateItem(string type, long quantity, int? slot = null) => new(
            Guid.NewGuid().ToString("D"),
            type,
            quantity,
            OwnedItem.FullDurability,
            OwnedItem.FullDurability,
            ETag,
            updatedAt)
        {
            Slot = slot,
        };
    }
}
