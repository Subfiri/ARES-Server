using System.Globalization;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

public sealed partial class InventoryStore
{
    /// <summary>
    /// Moves what Scrappy gathered to the stash, all or nothing. When there is nothing, the reply has no changes.
    /// </summary>
    public ServiceReply CollectScrappy(DateTimeOffset now)
    {
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return ServiceReply.Error(409, "inventory_reserved_for_raid");
            }

            if (_state.Scrappy is not { } scrappy || scrappy.Finds.Count == 0 && !scrappy.Food.Any(food => food.Eaten))
            {
                return ServiceReply.Ok(new ClaimRoundCraftingOffersResponse(Changeset.Empty));
            }

            long revision = checked(_state.Revision + 1);
            if (_rules.Collect(_state, scrappy, ItemETag(revision), now.ToUnixTimeMilliseconds()) is not { } collected)
            {
                return ServiceReply.Error(400, "stash_full");
            }

            Dictionary<string, InventoryItem> before = _projection.Snapshot.Items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
            Save(collected with { Revision = revision });
            IReadOnlyList<InventoryItem> after = _projection.Snapshot.Items;
            return ServiceReply.Ok(new ClaimRoundCraftingOffersResponse(Changeset.Empty with
            {
                Items = new ItemChanges([.. after.Where(item => !before.ContainsKey(item.InstanceId))],
                    [.. after.Where(item => before.TryGetValue(item.InstanceId, out InventoryItem? previous) && previous.ETag != item.ETag)], []),
            }));
        }
    }

    // Sets Scrappy's level from the operator console; what he gathered stays. A level of his that is set aside does not come back over it.
    private void SetScrappyLevel(long level, long quantity)
    {
        lock (_lock)
        {
            Refresh();
            if (quantity != 1 || _state.Scrappy is not { } scrappy)
            {
                throw new InvalidDataException("Invalid Scrappy level");
            }

            if (_state.RaidTicketId is not null)
            {
                throw new InvalidOperationException("The inventory is reserved for a raid");
            }

            Save(_state with
            {
                Revision = checked(_state.Revision + 1),
                Scrappy = scrappy.At(Catalog.Scrappy, level),
                SetAside = _state.SetAside is { } aside && aside with { ScrappyLevels = [] } is { Count: > 0 } rest ? rest : null,
            });
        }
    }

    // Scrappy's finds and food as the game reads them: a find's amount is how many raids gave it, the amount of food is 0
    // until he ate it.
    private IEnumerable<OfferTransaction> Transactions(PlayerScrappy scrappy)
    {
        string owner = InventoryProjection.ScrappyInstanceId(_userId);
        return scrappy.Finds.Select(find => new OfferTransaction(find.Rounds, Catalog.Scrappy.Offer(find.OfferId).DurationInSeconds, find.OfferId, owner, find.FoundAt,
                InventoryProjection.StructuralId(_userId, "scrappy/finds/" + find.OfferId.ToString(CultureInfo.InvariantCulture))))
            .Concat(scrappy.Food.Select(food => new OfferTransaction(food.Eaten ? 1 : 0, Catalog.Scrappy.Offer(food.OfferId).DurationInSeconds, food.OfferId, owner, food.FedAt, food.Id)));
    }
}
