namespace Ares.Common.Game.Raids;

/// <summary>
/// Which map conditions each map offers, and when (<c>map-conditions.json</c>). A map condition is a raid with rules of its
/// own, not a weather. The game files hold the conditions; which map has which one at what time is the backend's to say.
/// </summary>
/// <param name="Clock">When each entry of a rotation is in force.</param>
/// <param name="Maps">The rotations of each map, by scenario name.</param>
/// <param name="NoFreeLoadout">Condition keys that forbid queueing with a free loadout; null or empty for none.</param>
public sealed record MapConditionSchedule(
    MapConditionClock Clock,
    IReadOnlyDictionary<string, MapConditionRotations> Maps,
    IReadOnlyList<string>? NoFreeLoadout = null);

/// <summary>
/// The turns of the rotations, counted from the Unix epoch, so they are the same after a restart. Each day the rotations can
/// start some turns later than the day before: with one turn of an hour and a rotation of 24, every entry comes an hour later
/// than on the day before, and the last one of a day stays for the first turn of the next.
/// </summary>
/// <param name="Turn">How long each entry of a rotation lasts, in whole seconds; a part of a day when there is a daily shift.</param>
/// <param name="DailyShift">How many turns later the rotations start each day.</param>
/// <param name="UtcOffset">How far the clock whose midnight starts a day, and whose hours start the turns, is ahead of UTC.</param>
public sealed record MapConditionClock(TimeSpan Turn, int DailyShift = 0, TimeSpan UtcOffset = default)
{
    private const long DaySeconds = 24 * 60 * 60;

    /// <summary>Seconds a turn lasts.</summary>
    public long TurnSeconds => (long)Turn.TotalSeconds;

    /// <summary>The turn a time is in.</summary>
    /// <param name="time">The time.</param>
    /// <returns>Number of the turn.</returns>
    public long TurnAt(DateTimeOffset time) => (time.ToUnixTimeSeconds() + (long)UtcOffset.TotalSeconds) / TurnSeconds;

    /// <summary>When a turn starts.</summary>
    /// <param name="turn">Number of the turn.</param>
    /// <returns>Unix time in seconds.</returns>
    public long StartOf(long turn) => turn * TurnSeconds - (long)UtcOffset.TotalSeconds;

    /// <summary>The entry of a rotation that is in force during a turn.</summary>
    /// <param name="turn">Number of the turn.</param>
    /// <param name="count">How many entries the rotation has.</param>
    /// <returns>Index of the entry.</returns>
    public int EntryOf(long turn, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        Int128 entry = (turn - DailyShift * (((Int128)turn * TurnSeconds) / DaySeconds)) % count;
        return (int)(entry < 0 ? entry + count : entry);
    }
}

/// <summary>The two rotations of a map. Each starts again after its last entry; entries are condition names, null for none.</summary>
/// <param name="Regular">The condition the map's regular raid has; null leaves it a plain raid.</param>
/// <param name="Optional">The condition of a second raid offered next to the regular one; null offers none.</param>
/// <param name="OffRotation">Conditions the map has too, as an optional raid, but which only come when the operator chooses them.</param>
public sealed record MapConditionRotations(IReadOnlyList<string?> Regular, IReadOnlyList<string?> Optional, IReadOnlyList<string> OffRotation)
{
    /// <summary>Every condition the map can have, each once.</summary>
    public IEnumerable<string> Names => Regular.Concat(Optional).Concat(OffRotation).OfType<string>().Distinct(StringComparer.Ordinal);
}
