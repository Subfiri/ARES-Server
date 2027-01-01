using System.Text.Json.Serialization;

namespace Ares.Common.Game.Events;

/// <summary>A live event: what belongs to it is open together.</summary>
/// <param name="Name">Its English name, which tells it apart.</param>
/// <param name="State">See <see cref="LiveEventStates"/>.</param>
/// <param name="RewardPasses">The ids of its Reward Passes.</param>
/// <param name="Projects">The ids of its projects.</param>
/// <param name="StartAt">When it starts, in Unix seconds; null for when each of its passes and projects does.</param>
/// <param name="EndAt">When it ends, in Unix seconds; null for when each of its passes and projects does.</param>
public sealed record LiveEvent(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("state")] string State,
    [property: JsonPropertyName("rewardPasses")] IReadOnlyList<long> RewardPasses,
    [property: JsonPropertyName("projects")] IReadOnlyList<int> Projects,
    [property: JsonPropertyName("startAt")] long? StartAt = null,
    [property: JsonPropertyName("endAt")] long? EndAt = null)
{
    /// <summary>The days an event that is on by hand for good has left on the game's clock, today and every day after: its banner and clock need an end.</summary>
    public const int DaysLeft = 30;

    /// <summary>Seconds in a day.</summary>
    private const long Day = 86_400;

    // A day before the game came out.
    private static readonly EventDates s_over = new(1_735_689_600, 1_735_776_000);

    /// <summary>When something of the event is open.</summary>
    /// <param name="own">Its own dates.</param>
    /// <param name="state">The state the event is in, see <see cref="LiveEventStates"/>.</param>
    /// <param name="now">The time, in Unix seconds.</param>
    /// <param name="until">When an event that is <see cref="LiveEventStates.On"/> ends, in Unix seconds; null for never.</param>
    public EventDates Dates(EventDates own, string state, long now, long? until = null) => state switch
    {
        LiveEventStates.On when until is { } end => new EventDates(Math.Min(Math.Min(own.StartAt, now / Day * Day), end - Day), end),
        LiveEventStates.On => new EventDates(Math.Min(own.StartAt, now / Day * Day), EndAfter(DaysLeft, now)),
        LiveEventStates.Off => s_over,
        _ => new EventDates(StartAt ?? own.StartAt, EndAt ?? own.EndAt),
    };

    /// <summary>
    /// The end of the day (UTC) that comes <paramref name="days"/> days after today, in Unix seconds. The game shows whole days, rounded down, so it
    /// reads that many days left for all of today.
    /// </summary>
    /// <param name="days">The days.</param>
    /// <param name="now">The time, in Unix seconds.</param>
    public static long EndAfter(int days, long now) => ((now / Day) + days + 1) * Day;
}

/// <summary>From when until when something is open, in Unix seconds.</summary>
/// <param name="StartAt">When it starts.</param>
/// <param name="EndAt">When it ends.</param>
public readonly record struct EventDates(long StartAt, long EndAt);

/// <summary>The states of a <see cref="LiveEvent"/>.</summary>
public static class LiveEventStates
{
    /// <summary>It starts and ends by its dates.</summary>
    public const string Dates = "dates";

    /// <summary>It is on, whatever its dates.</summary>
    public const string On = "on";

    /// <summary>It is off, whatever its dates.</summary>
    public const string Off = "off";

    /// <summary>Every state.</summary>
    public static IReadOnlyList<string> All { get; } = [Dates, On, Off];
}
