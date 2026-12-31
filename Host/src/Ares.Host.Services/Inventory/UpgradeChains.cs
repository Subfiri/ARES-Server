using Ares.Common.Game.Content;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// Where the items of <c>item-upgrades.json</c> stand in their chains. The client is served the first item of the chain and the
/// number of upgrades for each: it takes the plain name of an amplified weapon from the first, the weapon's level I.
/// </summary>
internal static class UpgradeChains
{
    /// <summary>The first item of its chain and the upgrades from there, for each item that upgrades or is upgraded into.</summary>
    /// <param name="rows">The upgrades, by the upgraded item.</param>
    /// <returns>The places, by item; a chain that goes in a circle has no first item and is left out.</returns>
    internal static IReadOnlyDictionary<long, (long First, int Upgrades)> Of(IReadOnlyDictionary<long, ItemUpgradeRow> rows)
    {
        Dictionary<long, (long First, int Upgrades)> places = [];
        Queue<long> pending = [];
        foreach (long first in rows.Keys.Except(rows.Values.SelectMany(row => row.Upgrades).Select(upgrade => upgrade.NextItemGameAssetId)))
        {
            places[first] = (first, 0);
            pending.Enqueue(first);
        }

        while (pending.TryDequeue(out long item))
        {
            (long first, int upgrades) = places[item];
            foreach (ItemUpgradeOption next in rows.GetValueOrDefault(item)?.Upgrades ?? [])
            {
                if (places.TryAdd(next.NextItemGameAssetId, (first, upgrades + 1)))
                {
                    pending.Enqueue(next.NextItemGameAssetId);
                }
            }
        }

        return places;
    }
}
