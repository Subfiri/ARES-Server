using Ares.Host.Services.Social;

namespace Ares.Host.Services.Matchmaking;

/// <summary>Lifecycle states of a player or party matchmaking ticket.</summary>
public enum LobbyQueueState
{
    Idle,
    Matching,
    Allocated,
    InRaid,
    Cancelled,
}

/// <summary>Outcome of evaluating whether a party may enter matchmaking.</summary>
public sealed record LobbyStartCheck(
    bool Allowed,
    string? Error,
    IReadOnlyList<long> UnreadyMemberIds)
{
    public static LobbyStartCheck Ok { get; } = new(true, null, []);
}

/// <summary>
/// Stateless matchmaking, party readiness, and lobby transition guards grounded in
/// <see cref="PartyRoster"/> and scenario squad-size rules.
/// </summary>
public static class LobbyReadinessGuard
{
    /// <summary>
    /// Validates whether <paramref name="requesterUserId"/> may queue <paramref name="roster"/>
    /// for a scenario with <paramref name="maxSquadSize"/>.
    /// </summary>
    public static LobbyStartCheck CanStart(
        PartyRoster roster,
        long requesterUserId,
        long preferredSquadSize,
        int maxSquadSize,
        bool isOptionalCondition,
        string? activeMapCondition,
        bool requireAllReady = true)
    {
        ArgumentNullException.ThrowIfNull(roster);
        if (roster.Members.Count == 0)
        {
            return new LobbyStartCheck(false, "empty_party", []);
        }

        if (maxSquadSize < 1 || preferredSquadSize < 1 || preferredSquadSize > maxSquadSize)
        {
            return new LobbyStartCheck(false, "invalid_local_squad_size", []);
        }

        if (roster.Members.Count > maxSquadSize)
        {
            return new LobbyStartCheck(false, "party_exceeds_squad_size", []);
        }

        if (roster.Members.Count > 1 && roster.Leader != requesterUserId)
        {
            return new LobbyStartCheck(false, "not_party_leader", []);
        }

        if (isOptionalCondition && string.IsNullOrWhiteSpace(activeMapCondition))
        {
            return new LobbyStartCheck(false, "map_condition_not_active", []);
        }

        if (requireAllReady && roster.Members.Count > 1)
        {
            long[] unready = [.. roster.Members.Where(m => !m.Ready).Select(m => m.UserId)];
            if (unready.Length > 0)
            {
                return new LobbyStartCheck(false, "party_members_not_ready", unready);
            }
        }

        return LobbyStartCheck.Ok;
    }

    /// <summary>Returns whether a transition from <paramref name="current"/> to <paramref name="next"/> is legal.</summary>
    public static bool CanTransition(LobbyQueueState current, LobbyQueueState next) => (current, next) switch
    {
        (LobbyQueueState.Idle, LobbyQueueState.Matching) => true,
        (LobbyQueueState.Matching, LobbyQueueState.Allocated) => true,
        (LobbyQueueState.Matching, LobbyQueueState.Cancelled) => true,
        (LobbyQueueState.Allocated, LobbyQueueState.InRaid) => true,
        (LobbyQueueState.Allocated, LobbyQueueState.Cancelled) => true,
        (LobbyQueueState.InRaid, LobbyQueueState.Idle) => true,
        (LobbyQueueState.Cancelled, LobbyQueueState.Idle) => true,
        _ => false,
    };

    /// <summary>Returns whether <paramref name="userId"/> belongs to <paramref name="roster"/> and may confirm its ticket.</summary>
    public static bool CanMemberConfirm(PartyRoster roster, long userId, LobbyQueueState state)
    {
        ArgumentNullException.ThrowIfNull(roster);
        return userId > 0 && state == LobbyQueueState.Matching && roster.Members.Any(m => m.UserId == userId);
    }
}
