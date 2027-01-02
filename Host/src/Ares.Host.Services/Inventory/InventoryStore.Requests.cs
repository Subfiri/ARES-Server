using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Host.Services.Persistence;
using Ares.Structs.Backend;

namespace Ares.Host.Services.Inventory;

/// <summary>How a request of the game is known again when the game sends it once more because no answer came.</summary>
/// <param name="Id">The id the game gave it.</param>
/// <param name="Sha256">Digest of what it asks for, in lowercase hex.</param>
public sealed record RequestKey(string Id, string Sha256)
{
    /// <summary>Whether <paramref name="id"/> can be kept as the id of a request.</summary>
    public static bool IsValidId([NotNullWhen(true)] string? id) => id is { Length: > 0 and <= 128 } && !id.Any(character => char.IsControl(character) || char.IsWhiteSpace(character));
}

public sealed partial class InventoryStore
{
    private const int MaximumReceipts = 32;

    // Removed item ids that the receipts before the newest keep together. A full stash of weapons has about 3000.
    private const int MaximumOlderDeletedIds = 4096;

    // Characters of the newest reply that is kept, and of all before it together. One that names every slot of the largest stash takes about 120000,
    // and the game may change something else before it sends a request again.
    private const int MaximumReply = 524288;
    private const int MaximumOlderReplies = 262144;

    // What the request being carried out changed so far; null outside of one.
    private HeldChange? _held;

    /// <summary>
    /// Carries out a request of the game once. What <paramref name="change"/> does to the inventory is saved in one step together with
    /// its reply, so the same request sent again gets that reply and changes nothing. A refused request changes nothing and can be tried again.
    /// </summary>
    /// <param name="request">The request; null when it has no id, which makes every one of them a new one.</param>
    /// <param name="change">Changes the inventory. It reserves and releases no raid.</param>
    public ServiceReply Once(RequestKey? request, Func<ServiceReply> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (request is null)
        {
            return change();
        }

        ServiceReply reply;
        ReservedLook? look;
        lock (_lock)
        {
            Refresh();
            if (_state.OperationReceipts.FirstOrDefault(entry => entry.RequestId == request.Id) is { } receipt)
            {
                return Repeated(request, receipt);
            }

            (PlayerInventory state, InventoryProjection projection) = (_state, _projection);
            HeldChange held = _held = new HeldChange();
            bool saved = false;
            try
            {
                reply = change();
                if (held.HasSaved && reply.StatusCode == 200)
                {
                    string body = JsonSerializer.Serialize(reply.Body, reply.Body.GetType(), BackendJson.Options);
                    Write(_state with
                    {
                        OperationReceipts = WithReceipt(_state.OperationReceipts,
                            new InventoryOperationReceipt(request.Id, request.Sha256) { Reply = body.Length <= MaximumReply ? body : null }),
                    }, _projection, copy: held.Copy);
                    saved = true;
                }
            }
            finally
            {
                _held = null;
                if (!saved)
                {
                    (_state, _projection) = (state, projection);
                }
            }

            look = saved ? held.Look : null;
        }

        if (look is not null)
        {
            ReservedLookChanged?.Invoke(look);
        }

        return reply;
    }

    private ServiceReply Repeated(RequestKey request, InventoryOperationReceipt receipt)
    {
        if (receipt.Sha256 != request.Sha256)
        {
            return ServiceReply.Error(409, "inventory_request_id_conflict");
        }

        _log?.Write(new JsonObject { ["repeated_request"] = request.Id, ["player"] = _userId });
        return receipt.Reply is { } reply ? ServiceReply.Ok(JsonNode.Parse(reply)!) : ServiceReply.Error(409, "request_already_carried_out");
    }

    // A look is announced only once it is saved: with the request it is part of, or at once.
    private ReservedLook? Announced(ReservedLook? look)
    {
        if (_held is null)
        {
            return look;
        }

        _held.Look = look ?? _held.Look;
        return null;
    }

    // The receipts with a new one, so that big sales don't fill the save. The oldest forget their reply and which items went away first: such a
    // request still isn't carried out twice.
    private static List<InventoryOperationReceipt> WithReceipt(IReadOnlyList<InventoryOperationReceipt> receipts, InventoryOperationReceipt added)
    {
        int ids = MaximumOlderDeletedIds;
        int replies = MaximumOlderReplies;
        List<InventoryOperationReceipt> kept = [added];
        foreach (InventoryOperationReceipt receipt in receipts.Where(receipt => receipt.RequestId != added.RequestId).Reverse().Take(MaximumReceipts - 1))
        {
            ids -= receipt.DeletedItemIds.Count;
            replies -= receipt.Reply?.Length ?? 0;
            kept.Add(receipt with { DeletedItemIds = ids >= 0 ? receipt.DeletedItemIds : [], Reply = replies >= 0 ? receipt.Reply : null });
        }

        kept.Reverse();
        return kept;
    }

    private sealed class HeldChange
    {
        public bool HasSaved { get; set; }

        public ReservedLook? Look { get; set; }

        /// <summary>A copy of the account that is kept with the change.</summary>
        public ExpeditionCopy? Copy { get; set; }
    }
}
