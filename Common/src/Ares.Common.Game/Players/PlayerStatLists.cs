using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Players;

/// <summary>Checks and sums of what raids count about players.</summary>
public static class PlayerStatLists
{
    /// <summary>Most sums one raid can bring: ARES's own limit, far above what a raid brings.</summary>
    public const int Maximum = 1024;

    /// <summary>Most a sum can reach, far below what a number of the client holds.</summary>
    public const long MaximumAmount = 1_000_000_000_000;

    /// <summary>Whether what a raid counted is well formed: no event and target twice, and every amount from zero to <see cref="MaximumAmount"/>.</summary>
    /// <param name="stats">The sums.</param>
    public static bool Valid(IReadOnlyList<PlayerStat>? stats) =>
        stats is { Count: <= Maximum } && stats.All(stat => stat is { EventId: > 0, Amount: >= 0 and <= MaximumAmount })
        && stats.DistinctBy(stat => (stat.EventId, stat.TargetId)).Count() == stats.Count;

    /// <summary>Two lists of sums added up, in the order of their events; sums of zero are left out.</summary>
    /// <param name="before">The sums so far.</param>
    /// <param name="added">What comes on top.</param>
    public static IReadOnlyList<PlayerStat> Sum(IReadOnlyList<PlayerStat> before, IReadOnlyList<PlayerStat> added) =>
    [
        .. before.Concat(added).GroupBy(stat => (stat.EventId, stat.TargetId), stat => stat.Amount)
            .Select(sum => new PlayerStat(sum.Key.EventId, sum.Key.TargetId, Math.Min(sum.Sum(), MaximumAmount)))
            .Where(stat => stat.Amount > 0).OrderBy(stat => stat.EventId).ThenBy(stat => stat.TargetId),
    ];
}
