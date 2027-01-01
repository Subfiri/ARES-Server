using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

public sealed partial class InventoryStore
{
    /// <summary>Buys products of the store (<c>POST /v1/pioneer/store/purchase-embark-products</c>). Refused while a raid is reserved.</summary>
    public ServiceReply BuyProducts(PurchaseProductsRequest request, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return ServiceReply.Error(409, "inventory_reserved_for_raid");
            }

            return _rules.BuyProducts(_state, request, NextETag(), now.ToUnixTimeMilliseconds(), now.ToUnixTimeSeconds(), out string rejection) is { } bought
                ? ServiceReply.Ok(new StoreReconcileResponse(SaveItems(bought), request.ProductIds!)
                {
                    BattlePassStates = Catalog.RewardPassBook.States(_state, now.ToUnixTimeSeconds()),
                })
                : ServiceReply.Error(400, rejection);
        }
    }
}
