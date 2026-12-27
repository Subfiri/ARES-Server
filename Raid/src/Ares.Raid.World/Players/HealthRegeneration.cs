using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Players;

/// <summary>
/// The health a character gets back on its own: that of a badly hurt one (the skill Back On Your Feet,
/// <see cref="CriticalHealthRegeneration"/>) or that of one with an augment for it (<see cref="AugmentHealthRegeneration"/>). A
/// little comes back every period once it took no damage for a while, up to a ceiling. Losing health ends it. A revived
/// character waits less. Times are the raid's world time, in seconds.
/// <para>Not thread-safe: the raid's game loop owns it.</para>
/// </summary>
public sealed class HealthRegeneration
{
    private readonly PlayerVitals _vitals;
    private readonly DamageCooldown _cooldown;
    private readonly double _healthPerPeriod;
    private readonly double _periodSeconds;
    private readonly double _ceiling;
    private double? _nextAt;

    /// <summary>Starts with nothing regenerating; by default for a badly hurt character (<see cref="CriticalHealthRegeneration"/>).</summary>
    /// <param name="vitals">The character's vitals.</param>
    /// <param name="healthPerPeriod">Health that comes back each period.</param>
    /// <param name="periodSeconds">Seconds between two periods.</param>
    /// <param name="ceiling">It starts only below this health, and ends once it is reached.</param>
    public HealthRegeneration(PlayerVitals vitals, double healthPerPeriod = CriticalHealthRegeneration.HealthPerPeriod,
        double periodSeconds = CriticalHealthRegeneration.PeriodSeconds, double ceiling = CriticalHealthRegeneration.Ceiling)
    {
        _vitals = vitals ?? throw new ArgumentNullException(nameof(vitals));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(periodSeconds);
        _healthPerPeriod = healthPerPeriod;
        _periodSeconds = periodSeconds;
        _ceiling = ceiling;
        _cooldown = new DamageCooldown(vitals, CriticalHealthRegeneration.CooldownAfterDamageSeconds);
        _vitals.Damaged += outcome =>
        {
            if (outcome.HealthDamage > 0)
            {
                _nextAt = null;
            }
        };
        _vitals.StatusChanged += status =>
        {
            _nextAt = null;
            if (status == PlayerStateStatus.Alive)
            {
                _cooldown.Restart(CriticalHealthRegeneration.CooldownAfterReviveSeconds);
            }
        };
    }

    /// <summary>Whether health comes back now.</summary>
    public bool IsRunning => _nextAt is not null;

    /// <summary>Gives the health due up to a time, the first at once when it starts.</summary>
    /// <param name="now">World time.</param>
    public void Advance(double now)
    {
        if (_vitals.Status != PlayerStateStatus.Alive || (_nextAt is null && !_cooldown.IsReady(now)))
        {
            return;
        }

        double next = _nextAt ?? now;
        while (next <= now && _vitals.Health < _ceiling)
        {
            _vitals.Heal(_healthPerPeriod);
            next += _periodSeconds;
        }

        _nextAt = _vitals.Health < _ceiling ? next : null;
    }
}
