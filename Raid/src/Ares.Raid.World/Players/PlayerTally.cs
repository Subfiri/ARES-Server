using Ares.Structs.Backend.Progression;

namespace Ares.Raid.World.Players;

/// <summary>
/// What a raid counts about a player for the statistics in their Codex (<see cref="PlayerStatEvents"/>), until their raid ends. The
/// raid's game loop counts; the end may come from another thread.
/// </summary>
public sealed class PlayerTally
{
    private readonly Lock _lock = new();
    private readonly Dictionary<(int Event, long Target), double> _sums = [];
    private readonly HashSet<ulong> _containers = [];
    private IReadOnlyList<PlayerStat>? _final;

    /// <summary>Adds to a sum. Nothing once the player's raid ended.</summary>
    /// <param name="statEvent">What happened, see <see cref="PlayerStatEvents"/>.</param>
    /// <param name="target">What it happened with; 0 for nothing in particular.</param>
    /// <param name="amount">How much of it.</param>
    public void Add(int statEvent, long target, double amount = 1)
    {
        lock (_lock)
        {
            if (_final is null && amount > 0)
            {
                _sums[(statEvent, target)] = _sums.GetValueOrDefault((statEvent, target)) + amount;
            }
        }
    }

    /// <summary>The player opened a container, which counts once.</summary>
    /// <param name="container">Its interaction component.</param>
    public void Opened(ulong container)
    {
        lock (_lock)
        {
            if (_containers.Add(container))
            {
                Add(PlayerStatEvents.LootedContainer, 0);
            }
        }
    }

    /// <summary>The player's raid ended: nothing counts after that. A later call changes nothing.</summary>
    /// <param name="round">What to add about the raid as a whole.</param>
    /// <returns>All sums as whole numbers, without those that round to zero.</returns>
    public IReadOnlyList<PlayerStat> Finish(IEnumerable<PlayerStat> round)
    {
        ArgumentNullException.ThrowIfNull(round);
        lock (_lock)
        {
            return _final ??=
            [
                .. _sums.Select(sum => new PlayerStat(sum.Key.Event, sum.Key.Target, (long)Math.Round(sum.Value, MidpointRounding.AwayFromZero))).Concat(round)
                    .Where(stat => stat.Amount > 0).OrderBy(stat => stat.EventId).ThenBy(stat => stat.TargetId),
            ];
        }
    }
}
