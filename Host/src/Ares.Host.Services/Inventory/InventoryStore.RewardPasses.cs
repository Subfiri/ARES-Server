using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

public sealed partial class InventoryStore
{
    /// <summary>The player's place in the Reward Passes (<c>GET /v1/pioneer/battlepass/list-battlepasses</c>).</summary>
    public BattlePassesResponse RewardPasses(DateTimeOffset now) => new(Catalog.RewardPassBook.States(Inventory.RewardPasses, now.ToUnixTimeSeconds()));

    /// <summary>
    /// Puts the points the player earned into their pass (<c>POST /v1/pioneer/battlepass/reconcile</c>). What they reach comes with
    /// <see cref="ClaimRewardPass"/>. While a raid is reserved nothing changes.
    /// </summary>
    public BattlePassReconcileResponse FillRewardPass(DateTimeOffset now) => ChangeRewardPass(_rules.FillRewardPass, now);

    /// <summary>
    /// Gives the player the rewards their points reach (<c>POST /v1/pioneer/battlepass/autoclaim</c>). While a raid is reserved nothing
    /// changes.
    /// </summary>
    public BattlePassReconcileResponse ClaimRewardPass(DateTimeOffset now) => ChangeRewardPass(_rules.ClaimRewardPass, now);

    /// <summary>
    /// Makes another pass the one the player's points go into (<c>POST /v1/pioneer/battlepass/set-active</c>). The points in a pass stay in
    /// it. Refused while a raid is reserved, and for a pass that is not open or that the player has finished.
    /// </summary>
    public ServiceReply ChooseRewardPass(long pass, DateTimeOffset now)
    {
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return ServiceReply.Error(409, "inventory_reserved_for_raid");
            }

            PlayerRewardPasses chosen = new(pass, _state.RewardPasses?.Claimed ?? []);
            return Catalog.RewardPassBook.Active(chosen, now.ToUnixTimeSeconds())?.BattlePassId != pass ? ServiceReply.Error(400, "battlepass_not_open")
                : ServiceReply.Ok(ChangeRewardPass((inventory, etag, updatedAt, seconds) => _rules.ClaimRewardPass(inventory with { RewardPasses = chosen }, etag, updatedAt, seconds), now));
        }
    }

    private BattlePassReconcileResponse ChangeRewardPass(Func<PlayerInventory, string, long, long, PlayerInventory> change, DateTimeOffset now)
    {
        lock (_lock)
        {
            Refresh();
            long seconds = now.ToUnixTimeSeconds();
            PlayerInventory changed = _state.RaidTicketId is null ? change(_state, NextETag(), now.ToUnixTimeMilliseconds(), seconds) : _state;
            Changeset changes = changed == _state ? Changeset.Empty : SaveItems(changed);
            return new BattlePassReconcileResponse(changes, Catalog.RewardPassBook.States(_state.RewardPasses, seconds));
        }
    }
}
