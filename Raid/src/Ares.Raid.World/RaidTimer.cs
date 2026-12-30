using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <summary>
/// A raid's session timer. It starts when the first player's client enters the world, and runs for the round's session
/// length. Players see it reach zero a grace period before the raid ends (<see cref="DisplayedTimeLeft"/>). Times are
/// readings of the raid clock (<see cref="RaidWorld.Clock"/>), in seconds. Used on the game loop only.
/// </summary>
public sealed class RaidTimer
{
    private double? _startedAt;

    /// <summary>Creates the timer of a raid that has not started.</summary>
    /// <param name="round">The raid's round: its session length and grace period.</param>
    public RaidTimer(RoundConfiguration round)
    {
        ArgumentNullException.ThrowIfNull(round);
        if (!double.IsFinite(round.MaxSessionLength) || !double.IsFinite(round.GracePeriod) || round.GracePeriod < 0 || round.MaxSessionLength <= round.GracePeriod)
        {
            throw new ArgumentException("The round's session must last longer than its grace period.", nameof(round));
        }

        Length = round.MaxSessionLength;
        GracePeriod = round.GracePeriod;
    }

    /// <summary>Seconds the raid lasts from its start to its end, grace period included.</summary>
    public double Length { get; }

    /// <summary>Seconds the raid goes on after the time players see reached zero.</summary>
    public double GracePeriod { get; }

    /// <summary>Whether the raid has started.</summary>
    public bool Started => _startedAt is not null;

    /// <summary>Starts the raid; does nothing once it has started or when <paramref name="now"/> is not finite.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Start(double now)
    {
        if (double.IsFinite(now))
        {
            _startedAt ??= now;
        }
    }

    /// <summary>Seconds since the raid started: 0 before its start, <see cref="Length"/> at most.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>The seconds.</returns>
    public double Elapsed(double now) => _startedAt is { } startedAt && double.IsFinite(now) ? Math.Clamp(now - startedAt, 0, Length) : 0;

    /// <summary>Seconds until the raid ends, grace period included; 0 once it has ended.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>The seconds.</returns>
    public double TimeLeft(double now) => Length - Elapsed(now);

    /// <summary>
    /// Seconds left as players see them: <see cref="TimeLeft"/> without the grace period, negative during it. The game
    /// data's times before the end of a raid count to its zero.
    /// </summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>The seconds.</returns>
    public double DisplayedTimeLeft(double now) => TimeLeft(now) - GracePeriod;

    /// <summary>Whether the raid's time is over, grace period included.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>Whether it is over.</returns>
    public bool Expired(double now) => TimeLeft(now) <= 0;

    /// <summary>Moves the timer, starting the raid if needed, so that players see a given time left.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="displayed">Seconds left as players see them, from 0 to the raid's full displayed time.</param>
    /// <returns>Whether the time is in that range; the timer is unchanged when it is not.</returns>
    public bool SetDisplayedTimeLeft(double now, double displayed)
    {
        if (!double.IsFinite(now) || !(displayed >= 0 && displayed <= Length - GracePeriod))
        {
            return false;
        }

        _startedAt = now - (Length - GracePeriod - displayed);
        return true;
    }
}
