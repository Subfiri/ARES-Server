using Ares.Common.GameData;

namespace Ares.Host.Services.Inventory;

public sealed partial class InventoryStore
{
    /// <summary>
    /// Teaches the idle player the weapon skins <paramref name="skins"/> from the local operator console, as learning their stencils
    /// does, but without taking one. Putting a skin on a weapon still costs its Stencil Parts.
    /// </summary>
    /// <returns>How many became known, and how many were known already.</returns>
    /// <exception cref="InvalidOperationException">The inventory is reserved for a raid.</exception>
    public (int Learned, int AlreadyKnown) LearnSkins(IReadOnlyCollection<ItemSkin> skins)
    {
        ArgumentNullException.ThrowIfNull(skins);
        lock (_lock)
        {
            RefreshIdle();
            long[] learned = [.. skins.Select(skin => skin.UnlockAssetId).OfType<long>().Except(_state.Unlocks)];
            if (learned.Length > 0)
            {
                Save(_state with { Revision = checked(_state.Revision + 1), Unlocks = [.. _state.Unlocks, .. learned] });
            }

            return (learned.Length, skins.Count - learned.Length);
        }
    }

    /// <summary>Puts one stencil of each of <paramref name="skins"/> in the idle player's stash from the local operator console, all or none.</summary>
    /// <exception cref="InvalidOperationException">The inventory is reserved for a raid.</exception>
    /// <exception cref="InvalidDataException">The stash has no room for them.</exception>
    public void AddStencils(IEnumerable<ItemSkin> skins, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(skins);
        lock (_lock)
        {
            RefreshIdle();
            OwnedItem[] stencils =
            [
                .. skins.Select(skin => skin.RecipeAssetId).OfType<long>().Select(stencil => new OwnedItem(Guid.NewGuid().ToString("D"), Catalog.TechnicalName(stencil), 1,
                    OwnedItem.FullDurability, OwnedItem.FullDurability, "ares-operator", now.ToUnixTimeMilliseconds())),
            ];
            Save(_state with { Revision = checked(_state.Revision + 1), Stash = _state.Stash with { Items = [.. _state.Stash.Items, .. stencils] } });
        }
    }

    // Reads the saved inventory, which no raid may hold.
    private void RefreshIdle()
    {
        Refresh();
        if (_state.RaidTicketId is not null)
        {
            throw new InvalidOperationException("The inventory is reserved for a raid");
        }
    }
}
