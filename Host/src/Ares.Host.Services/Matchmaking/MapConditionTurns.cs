using Ares.Common.Game.Raids;
using Ares.Structs.Backend.Matchmaking;
using Ares.Structs.Game.World;

namespace Ares.Host.Services.Matchmaking;

/// <summary>The map conditions a scenario goes through, one after the other. A single condition is always in force.</summary>
public sealed class MapConditionTurns
{
    // The client moves from one condition to the next by itself, and asks for the list again now and then.
    private static readonly TimeSpan s_announced = TimeSpan.FromDays(1);

    private readonly IReadOnlyList<RoundConfiguration?> _conditions;
    private readonly MapConditionClock _clock;

    /// <summary>Creates a rotation over <paramref name="conditions"/> driven by <paramref name="clock"/>.</summary>
    public MapConditionTurns(IReadOnlyList<RoundConfiguration?> conditions, MapConditionClock clock)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(clock);
        if (conditions.Count == 0)
        {
            throw new ArgumentException("At least one map condition entry is required.", nameof(conditions));
        }

        _conditions = conditions;
        _clock = clock;
    }

    /// <summary>The conditions that take turns, each once.</summary>
    public IEnumerable<RoundConfiguration> Conditions => _conditions.OfType<RoundConfiguration>().DistinctBy(condition => condition.Key);

    /// <summary>The condition in force at a time.</summary>
    /// <param name="now">The time.</param>
    /// <returns>The condition, or null during a turn without one.</returns>
    public RoundConfiguration? At(DateTimeOffset now) => Of(_clock.TurnAt(now));

    /// <summary>The condition in force and those of the next day, as the client gets them.</summary>
    /// <param name="now">The time.</param>
    /// <returns>The conditions with their times, in order.</returns>
    public IReadOnlyList<MapConditionSetting> Announced(DateTimeOffset now)
    {
        if (_conditions is [{ } always])
        {
            return [new MapConditionSetting(always.Key, 0, 0, always.AssetId)];
        }

        List<MapConditionSetting> announced = [];
        long last = _clock.TurnAt(now + s_announced);
        for (long turn = _clock.TurnAt(now); turn <= last; turn++)
        {
            if (Of(turn) is { } condition)
            {
                announced.Add(new MapConditionSetting(condition.Key, _clock.StartOf(turn), _clock.TurnSeconds, condition.AssetId));
            }
        }

        return announced;
    }

    private RoundConfiguration? Of(long turn) => _conditions[_clock.EntryOf(turn, _conditions.Count)];
}
