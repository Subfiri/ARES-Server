using Ares.Common.Game.Skills;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>A player's skills and the points they can still spend.</summary>
/// <param name="Ranks">The unlocked skills, in the order they were unlocked.</param>
/// <param name="PointsLeft">Points left to spend.</param>
public sealed record PlayerSkillState(IReadOnlyList<SkillRank> Ranks, int PointsLeft);

public sealed partial class InventoryStore
{
    /// <summary>The player's skills and points.</summary>
    public PlayerSkillState Skills
    {
        get
        {
            PlayerInventory state = Inventory;
            return new PlayerSkillState(state.Skills, SkillTree.PointsLeft(Catalog.SkillPointsEarned(state.Experience), state.Skills));
        }
    }

    /// <summary>
    /// Spends one point on node <paramref name="nodeId"/> of the skill tree. Refused while a raid is reserved, since the raid
    /// has the skills the player entered with.
    /// </summary>
    public ServiceReply UpgradeSkill(long nodeId)
    {
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return ServiceReply.Error(409, "inventory_reserved_for_raid");
            }

            SkillTree tree = Catalog.Skills.Tree;
            return tree.Refusal(Catalog.SkillPointsEarned(_state.Experience), _state.Skills, nodeId) is { } refusal
                ? ServiceReply.Error(400, refusal switch
                {
                    SkillPointRefusal.UnknownNode => "unknown_skill",
                    SkillPointRefusal.HighestRank => "skill_at_highest_rank",
                    SkillPointRefusal.NoPoints => "no_skill_points",
                    SkillPointRefusal.NoPath => "skill_not_reachable",
                    SkillPointRefusal.GroupTaken => "skill_group_taken",
                    SkillPointRefusal.BranchPoints => "skill_branch_points_not_met",
                    _ => throw new InvalidOperationException($"No error code for {refusal}"),
                })
                : SaveChange(_state with { Skills = tree.Raise(_state.Skills, nodeId) });
        }
    }

    /// <summary>
    /// Takes back every point the player spent, for <see cref="SkillCatalog.ResetCoins"/> coins each. Refused while a raid is
    /// reserved, without a skill, and when the player cannot pay.
    /// </summary>
    public ServiceReply RefundSkills(DateTimeOffset now)
    {
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return ServiceReply.Error(409, "inventory_reserved_for_raid");
            }

            if (_state.Skills.Count == 0)
            {
                return ServiceReply.Error(400, "no_skills_to_refund");
            }

            long price = checked(SkillRanks.Spent(_state.Skills) * Catalog.Skills.ResetCoins);
            return _rules.PayCoins(_state, price, ItemETag(checked(_state.Revision + 1)), now.ToUnixTimeMilliseconds()) is { } paid
                ? SaveChange(paid with { Skills = [] })
                : ServiceReply.Error(400, "skill_refund_cost_not_met");
        }
    }

    /// <summary>Takes back every point the player spent, from the local operator console: for free.</summary>
    /// <returns>The points taken back; null when a raid is reserved, which changes nothing.</returns>
    public int? ResetSkills()
    {
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return null;
            }

            int spent = SkillRanks.Spent(_state.Skills);
            if (spent > 0)
            {
                Save(_state with { Revision = checked(_state.Revision + 1), Skills = [] });
            }

            return spent;
        }
    }

    // Saves a changed inventory as its next revision and replies with the items that changed.
    private ServiceReply SaveChange(PlayerInventory candidate) => ServiceReply.Ok(new InventoryOperationsResponse(SaveItems(candidate)));

    // Saves a changed inventory as its next revision and gives the items that changed. With overflow its stash may hold more items than slots.
    private Changeset SaveItems(PlayerInventory candidate, bool overflow = false)
    {
        Dictionary<string, InventoryItem> before = _projection.Snapshot.Items.ToDictionary(item => item.InstanceId, StringComparer.Ordinal);
        candidate = candidate with { Revision = checked(_state.Revision + 1) };
        Save(candidate, overflow ? InventoryProjection.Create(Catalog, _userId, candidate, candidate.Stash.Items.Count) : Project(candidate));
        IReadOnlyList<InventoryItem> after = _projection.Snapshot.Items;
        HashSet<string> remaining = [.. after.Select(item => item.InstanceId)];
        return Changeset.Empty with
        {
            Items = new ItemChanges(
                [.. after.Where(item => !before.ContainsKey(item.InstanceId))],
                [.. after.Where(item => before.TryGetValue(item.InstanceId, out InventoryItem? previous)
                    && (item with { Slots = previous.Slots } != previous || !item.Slots.SequenceEqual(previous.Slots)))],
                [.. before.Keys.Where(id => !remaining.Contains(id))]),
        };
    }
}
