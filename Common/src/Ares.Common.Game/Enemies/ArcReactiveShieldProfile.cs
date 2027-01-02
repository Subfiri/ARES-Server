namespace Ares.Common.Game.Enemies;

/// <summary>
/// How the shield of an ARC works that goes up by itself: a dome around it that stops what is fired into it from outside,
/// until it took too many hits or its time is over. Only while it is down do its hits come back.
/// </summary>
/// <param name="Hits">How many hits it takes.</param>
/// <param name="LeastHits">It goes up only with at least this many left.</param>
/// <param name="RefillSeconds">Seconds in which one hit comes back.</param>
/// <param name="TimeOutHits">How many it loses when its time is over.</param>
/// <param name="Seconds">Seconds it stays up.</param>
/// <param name="HitSeconds">Seconds it stays longer for each hit it takes.</param>
/// <param name="MostSeconds">Seconds it stays up at most.</param>
/// <param name="CooldownSeconds">Seconds after it went down before it may go up again.</param>
/// <param name="DamageShare">It goes up once the ARC lost this share of the health of its body within <paramref name="DamageSeconds"/>, from 0 to 1.</param>
/// <param name="DamageSeconds">How many seconds of damage count together.</param>
/// <param name="ObjectDistance">It goes up when something thrown or launched at the ARC is this near to the dome, in centimetres.</param>
/// <param name="ObjectSpeed">And is at least this fast, in centimetres per second.</param>
/// <param name="Radius">Radius of the dome's sphere, in centimetres.</param>
public sealed record ArcReactiveShieldProfile(
    int Hits,
    int LeastHits,
    double RefillSeconds,
    int TimeOutHits,
    double Seconds,
    double HitSeconds,
    double MostSeconds,
    double CooldownSeconds,
    double DamageShare,
    double DamageSeconds,
    double ObjectDistance,
    double ObjectSpeed,
    double Radius)
{
    /// <summary>How far above the middle of the ARC's frame the one of the sphere is, in centimetres.</summary>
    public double Height { get; init; }
}
