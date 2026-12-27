using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Players;

/// <summary>
/// The downed health a character with an augment for it gets back while it lies still (the skill Emergency Tourniquet,
/// <see cref="FullBodyTourniquet"/>): it stops bleeding out and recovers up to a share of its full downed health. Crawling and
/// leaving the downed state end it. It never gets the character up. Times are the raid's world time, in seconds.
/// <para>Not thread-safe: the raid's game loop owns it.</para>
/// </summary>
public sealed class DownedHealthRegeneration
{
    private const double HealthPerPeriod = FullBodyTourniquet.HealthPerSecond * FullBodyTourniquet.PeriodSeconds;

    private readonly PlayerVitals _vitals;
    private double? _nextAt;

    /// <summary>Starts with nothing regenerating.</summary>
    /// <param name="vitals">The character's vitals.</param>
    public DownedHealthRegeneration(PlayerVitals vitals)
    {
        _vitals = vitals ?? throw new ArgumentNullException(nameof(vitals));
        _vitals.StatusChanged += _ => _nextAt = null;
    }

    /// <summary>Whether downed health regeneration is currently active.</summary>
    public bool IsRunning => _nextAt is not null;

    /// <summary>Advances downed regeneration up to <paramref name="now"/>.</summary>
    /// <param name="now">World time in seconds.</param>
    public void Advance(double now)
    {
        if (_vitals.Status != PlayerStateStatus.Dbno || _vitals.DbnoHealth <= 0 || _vitals.Crawling)
        {
            _nextAt = null;
            _vitals.SetDbnoBleedBlocked(false);
            return;
        }

        double ceiling = _vitals.DbnoMaxHealth * FullBodyTourniquet.HealToFraction;
        if (_vitals.DbnoHealth > ceiling)
        {
            _nextAt = null;
            _vitals.SetDbnoBleedBlocked(false);
            return;
        }

        _vitals.SetDbnoBleedBlocked(true);
        double next = _nextAt ?? (now + FullBodyTourniquet.PeriodSeconds);
        while (next <= now && _vitals.DbnoHealth < ceiling)
        {
            _vitals.HealDbno(HealthPerPeriod, ceiling);
            next += FullBodyTourniquet.PeriodSeconds;
        }

        _nextAt = _vitals.DbnoHealth < ceiling ? next : null;
    }
}
