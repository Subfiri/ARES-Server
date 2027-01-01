using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

public sealed partial class InventoryStore
{
    public ServiceReply Commit(InventoryOperationsRequest request, DateTimeOffset now)
    {
        ServiceReply reply = Commit(request, now, out ReservedLook? look);
        if (look is not null)
        {
            ReservedLookChanged?.Invoke(look);
        }

        return reply;
    }

    private ServiceReply Commit(InventoryOperationsRequest request, DateTimeOffset now, out ReservedLook? look)
    {
        look = null;
        if (!_rules.TryValidate(request, out IReadOnlyList<InventoryOperation>? operations, out string invalid))
        {
            return ServiceReply.Error(400, invalid);
        }

        string digest = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(operations, BackendJson.Options)));
        lock (_lock)
        {
            Refresh();
            InventoryOperationReceipt? receipt = _state.OperationReceipts.FirstOrDefault(entry => entry.RequestId == request.RequestId);
            if (receipt is not null)
            {
                HashSet<string> currentIds = _projection.Snapshot.Items.Select(item => item.InstanceId).ToHashSet(StringComparer.Ordinal);
                return receipt.Sha256 == digest ? Reply(_projection.Snapshot.Items, [.. receipt.DeletedItemIds.Where(id => !currentIds.Contains(id))],
                        OfferTransactionsOf(_state, operations))
                    : ServiceReply.Error(409, "inventory_request_id_conflict");
            }

            PlayerInventory saved = _state;
            PlayerInventory candidate;
            long revision = checked(_state.Revision + 1);
            bool changed;
            Dictionary<string, InventoryItem> before = _projection.Snapshot.Items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
            SetItemParents[] parentMoves = [.. operations.OfType<SetItemParents>()];
            HashSet<string> movedIds = [.. parentMoves.Select(operation => operation.ItemInstanceId)];
            HashSet<string> predictedParents = [.. parentMoves.SelectMany(operation => operation.ParentInstanceIds)];
            // Moves of stations, furniture and Scrappy arrange the workshop or the Outpost, those of the customization branches equip cosmetics, those of
            // emotes fill the emote wheel; the others place owned item stacks, on furniture too.
            CosmeticBranches cosmetics = _projection.Cosmetics;
            ItemSkinBranches itemSkins = _projection.ItemSkins;
            EmoteBranches emotes = _projection.Emotes;
            WorkshopBranch workshop = _projection.Workshop;
            OutpostBranch outpost = _projection.Outpost;
            string scrappy = InventoryProjection.ScrappyInstanceId(_userId);
            ILookup<bool, SetItemParents> stationMoves = parentMoves.ToLookup(move => AtHome(move.ItemInstanceId));
            // Only what stands in the Outpost can be put away. An item on furniture goes back to the stash.
            HashSet<string> displayed = [.. InventoryAreas.Items(_state, InventoryArea.Outpost).Select(item => item.InstanceId)];
            SetItemParents[] otherMoves = [.. stationMoves[false].Select(move => move.ParentInstanceIds.Count == 0 && displayed.Contains(move.ItemInstanceId) ? ToStash(move.ItemInstanceId) : move)];
            if ((_state.Outpost is null ? stationMoves[true] : []).Concat(otherMoves).Any(move => move.ParentInstanceIds.Count == 0))
            {
                return ServiceReply.Error(400, "invalid_inventory_move");
            }

            ILookup<bool, SetItemParents> skinMoves = otherMoves.ToLookup(move => itemSkins.Contains(move.ItemInstanceId) || (move.ParentInstanceIds.Count > 0 && itemSkins.Contains(move.ParentInstanceIds[0])));
            SetItemParents[] skinEquips = [.. skinMoves[true]];
            ILookup<bool, SetItemParents> cosmeticMoves = skinMoves[false].ToLookup(move => cosmetics.Contains(move.ItemInstanceId) || (move.ParentInstanceIds.Count > 0 && cosmetics.Contains(move.ParentInstanceIds[0])));
            SetItemParents[] equips = [.. cosmeticMoves[true]];
            ILookup<bool, SetItemParents> emoteMoves = cosmeticMoves[false].ToLookup(move => emotes.Contains(move.ItemInstanceId) || (move.ParentInstanceIds.Count > 0 && emotes.Contains(move.ParentInstanceIds[0])));
            SetItemParents[] picks = [.. emoteMoves[true]];
            // A raid reservation freezes the carried loadout; the look, skins and the emotes are not part of it, so a batch of those alone stays allowed.
            if (_state.RaidTicketId is not null && equips.Length + skinEquips.Length + picks.Length != operations.Count)
            {
                return ServiceReply.Error(409, "inventory_reserved_for_raid");
            }

            List<string> displaced = [];
            try
            {
                string etag = ItemETag(revision);
                long updatedAt = now.ToUnixTimeMilliseconds();
                if (_rules.Apply(_state, operations, before, etag, updatedAt, now.ToUnixTimeSeconds(), out string rejection) is not { } applied)
                {
                    return ServiceReply.Error(400, rejection);
                }

                bool equipped = false;
                if (equips.Length > 0)
                {
                    if (applied.Inventory.Cosmetics is not { } owned || cosmetics.Equip(owned, equips, displaced, out equipped) is not { } looks)
                    {
                        return ServiceReply.Error(400, "invalid_inventory_move");
                    }

                    applied = applied with { Inventory = applied.Inventory with { Cosmetics = looks } };
                }

                bool skinEquipped = false;
                if (skinEquips.Length > 0)
                {
                    if (itemSkins.Equip(applied.Inventory.EquippedItemSkins, skinEquips, displaced, out skinEquipped) is not { } nextSkins)
                    {
                        return ServiceReply.Error(400, "invalid_inventory_move");
                    }

                    applied = applied with { Inventory = applied.Inventory with { EquippedItemSkins = nextSkins } };
                }

                if (emotes.Equip(picks, displaced, out bool picked) is not { } wheel)
                {
                    return ServiceReply.Error(400, "invalid_inventory_move");
                }

                if (picked)
                {
                    applied = applied with { Inventory = applied.Inventory with { EmoteWheel = wheel } };
                }

                bool arranged = false;
                if (stationMoves[true].Any())
                {
                    if (applied.Inventory.Outpost is { } home)
                    {
                        if (outpost.Move(home, [.. stationMoves[true]], Fittings(applied.Inventory)) is not { } furnished)
                        {
                            return ServiceReply.Error(400, "invalid_inventory_move");
                        }

                        arranged = !furnished.Places.ToHashSet().SetEquals(home.Places);
                        applied = applied with { Inventory = applied.Inventory with { Outpost = furnished } };
                    }
                    else if (applied.Inventory.Workshop is not { } room || workshop.Move(room, stationMoves[true], out arranged) is not { } arrangement)
                    {
                        return ServiceReply.Error(400, "invalid_inventory_move");
                    }
                    else
                    {
                        applied = applied with { Inventory = applied.Inventory with { Workshop = arrangement } };
                    }
                }

                // Moving in stores every station until the client says where they stand.
                if (_state.Outpost is not null && Stored(applied.Inventory) is > OutpostBranch.StoragePlaces and var stored && stored > Stored(_state))
                {
                    return ServiceReply.Error(400, "too_many_stored_pieces");
                }

                string augmentSlot = _projection.Snapshot.Items.Single(item => item.GameAssetId == Catalog.AugmentContentSlotAssetId).InstanceId;
                // What stood on a piece goes to the stash when the piece is put away or taken apart. With no room for it there, nothing of the batch happens.
                // Guess for a piece put away: the game's menu announces it only for one that is taken apart.
                IEnumerable<SetItemParents> returned = applied.Inventory.Outpost is not { } standing ? []
                    : standing.Items.Where(item => !movedIds.Contains(item.InstanceId) && !applied.Created.Contains(item.InstanceId)
                        && !OutpostBranch.Displays(Catalog.Outpost, standing, item.InstanceId, Catalog.AssetId(item.Type))).Select(item => ToStash(item.InstanceId));
                if (ParentMoveLayout.Apply(Catalog, _userId, applied, emoteMoves[false].Concat(returned), augmentSlot, etag, updatedAt, out bool moved) is not { } placed)
                {
                    return ServiceReply.Error(400, "invalid_inventory_move");
                }

                // Refuse any move that leaves more containers or slots (mod slots included) than the client can carry into a raid.
                if (moved && !Catalog.FitsInRaid(placed.Loadout))
                {
                    return ServiceReply.Error(400, "invalid_inventory_move");
                }

                changed = applied.Changed || moved || equipped || skinEquipped || picked || arranged;
                candidate = changed ? WithCodexOfItems(placed) : placed;
            }
            catch (Exception error) when (error is InvalidDataException or InvalidOperationException or OverflowException)
            {
                return ServiceReply.Error(400, "invalid_inventory_move");
            }

            candidate = candidate with { Revision = changed ? revision : _state.Revision };
            IReadOnlyList<string> deleted;
            try
            {
                InventoryProjection projection = Project(candidate);
                HashSet<string> remaining = projection.Snapshot.Items.Select(item => item.InstanceId).ToHashSet(StringComparer.Ordinal);
                deleted = [.. before.Keys.Where(id => !remaining.Contains(id))];
                candidate = candidate with
                {
                    OperationReceipts = string.IsNullOrEmpty(request.RequestId) ? _state.OperationReceipts
                        : WithReceipt(_state.OperationReceipts, new InventoryOperationReceipt(request.RequestId, digest) { DeletedItemIds = deleted }),
                };
                Save(candidate, projection);
                look = Announced(ReservedLookChange(saved));
            }
            catch (InvalidDataException)
            {
                return ServiceReply.Error(400, "invalid_inventory_move");
            }

            IReadOnlyList<InventoryItem> after = _projection.Snapshot.Items;
            // The client has already predicted the requested parents. Reassert those slots and
            // the canonical parents even when storage is unchanged, so stash sorting cannot leave
            // a predicted copy behind or hide the authoritative item after a no-op/retry.
            return ServiceReply.Ok(new InventoryOperationsResponse(Changeset.Empty with
            {
                Items = new ItemChanges(
                    [.. after.Where(item => !before.ContainsKey(item.InstanceId))],
                    [.. after.Where(item => before.TryGetValue(item.InstanceId, out InventoryItem? previous)
                        && (predictedParents.Contains(item.InstanceId) || movedIds.Contains(item.InstanceId) || displaced.Contains(item.InstanceId)
                            || item.Slots.Any(movedIds.Contains)
                            || item with { Slots = previous.Slots } != previous || !item.Slots.SequenceEqual(previous.Slots)))],
                    deleted),
                Offers = ChangedTransactions(saved, _state),
            }));

            bool AtHome(string id) => workshop.Contains(id) || outpost.Contains(id) || _state.Outpost is not null && id == scrappy;

            SetItemParents ToStash(string id) => new(id, [_projection.StashSlotId ?? throw new InvalidDataException("The player has no stash")]);

            Dictionary<string, long> Stations(PlayerInventory inventory) =>
                (inventory.Workshop?.Stations ?? []).ToDictionary(station => WorkshopBranch.StationInstanceId(Catalog.Workshop, _userId, station.AssetId), station => station.AssetId);

            int Stored(PlayerInventory inventory) => OutpostBranch.Stored(Catalog.Outpost, inventory.Outpost!, Stations(inventory).Keys);

            // The stations and Scrappy as the Outpost can hold them.
            Dictionary<string, long> Fittings(PlayerInventory inventory)
            {
                Dictionary<string, long> fittings = Stations(inventory);
                if (inventory.Scrappy is { } owned)
                {
                    fittings.Add(scrappy, owned.Level);
                }

                return fittings;
            }
        }
    }

    /// <summary>The operation batch that performs a direct item upgrade call.</summary>
    public static InventoryOperationsRequest UpgradeOperations(UpgradeInventoryItemRequest request) =>
        new([new UpgradeItem(request.InstanceId ?? "",
            new UpgradePayment([.. (request.ItemsToConsume ?? []).Select(item => new ItemAmountToConsume(item.InstanceId, item.Amount))]),
            request.TargetItemGameAssetId)], request.RequestId);

    /// <summary>Turns the reply to <see cref="UpgradeOperations"/> into the direct upgrade call's reply.</summary>
    public static ServiceReply UpgradeReply(ServiceReply reply, string instanceId) =>
        reply.Body is InventoryOperationsResponse { Changeset: var changes }
        && changes.Items.Updated.FirstOrDefault(item => item.InstanceId == instanceId) is { } upgraded
            ? ServiceReply.Ok(new UpgradeInventoryItemResponse(upgraded, changes))
            : reply;

    /// <summary>The operation batch that performs a direct offer call.</summary>
    public InventoryOperationsRequest OfferOperations(AcceptOfferRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new InventoryOperationsRequest([new AcceptOffer(request.OfferId, request.Amount, Payment(request.OfferId, request.Amount, request.ItemsToConsume), [])],
            request.RequestId);
    }

    /// <summary>The operation batch that buys a workshop station, a skin, or a room or furniture of the Outpost into the slot the player chose.</summary>
    public InventoryOperationsRequest BuildOperations(AcceptBuildOfferRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        AcceptOffer purchase = new(request.OfferId, 1, Payment(request.OfferId, 1, request.ItemsToConsume), []) { SlotInstanceId = request.SlotInstanceId };
        return new InventoryOperationsRequest(BuiltStation(request.OfferId) is { } station && request.SlotInstanceId is { Length: > 0 } slot
            ? [purchase, new SetItemParents(station, [slot])] : [purchase], null);
    }

    /// <summary>Turns the reply to <see cref="BuildOperations"/> into that call's reply.</summary>
    public ServiceReply BuildReply(ServiceReply reply, long offerId)
    {
        ArgumentNullException.ThrowIfNull(reply);
        if (reply.Body is not InventoryOperationsResponse { Changeset: var changes })
        {
            return reply;
        }

        long? skin = Catalog.Offer(offerId) is { } offer ? Catalog.SkinOf(offer) : null;
        string? built = skin is not null ? changes.Items.Created.FirstOrDefault(item => item.GameAssetId == skin)?.InstanceId
            : BuiltStation(offerId) ?? changes.Items.Created.FirstOrDefault(item => Catalog.Outpost.IsPiece(item.GameAssetId))?.InstanceId;
        return ServiceReply.Ok(new AcceptBuildOfferResponse(changes, built ?? ""));
    }

    // The instance id of the station an offer gives, or null when it gives none.
    private string? BuiltStation(long offerId) =>
        Catalog.Offer(offerId)?.RewardPackage.RewardedItems.FirstOrDefault(reward => Catalog.Workshop.IsStation(reward.GameAssetId)) is { } station
            ? WorkshopBranch.StationInstanceId(Catalog.Workshop, _userId, station.GameAssetId) : null;

    // The direct offer calls name whole stacks to pay with; takes from each only what the offer still needs. Null when they
    // do not cover the cost, so the server chooses the stacks.
    private List<ItemAmountToConsume>? Payment(long offerId, long times, IReadOnlyList<InventoryItem>? stacks)
    {
        if (stacks is not [_, ..] || times <= 0 || Catalog.Offer(offerId)?.Cost is not ItemAmountsOfferCost cost)
        {
            return null;
        }

        Dictionary<long, decimal> due = cost.ItemAmounts.GroupBy(price => price.GameAssetId).ToDictionary(group => group.Key, group => group.Sum(price => (decimal)price.Amount) * times);
        List<ItemAmountToConsume> payment = [];
        foreach (InventoryItem stack in stacks.DistinctBy(stack => stack.InstanceId))
        {
            long taken = (long)Math.Min(stack.Amount, due.GetValueOrDefault(stack.GameAssetId));
            if (taken <= 0)
            {
                continue;
            }

            payment.Add(new ItemAmountToConsume(stack.InstanceId, taken));
            due[stack.GameAssetId] -= taken;
        }

        return due.Values.All(amount => amount == 0) ? payment : null;
    }

    /// <summary>Version stamped on items an inventory change creates or modifies.</summary>
    private static string ItemETag(long revision) => "ares-host-inventory-" + revision.ToString(CultureInfo.InvariantCulture);

    private static ServiceReply Reply(IReadOnlyList<InventoryItem> updated, IReadOnlyList<string> deleted, IReadOnlyList<ChangedOfferTransaction> transactions) =>
        ServiceReply.Ok(new InventoryOperationsResponse(Changeset.Empty with
        {
            Items = new ItemChanges([], updated, deleted),
            Offers = new OfferChanges([], transactions, []),
        }));
}
