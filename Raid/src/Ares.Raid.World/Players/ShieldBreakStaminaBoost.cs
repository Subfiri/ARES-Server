using Ares.Common.Game.Players;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Players;

/// <summary>
/// The stamina a character with an augment for it gets when its shield breaks (the skill Emergency Adrenaline): a weak
/// Adrenaline Shot, which gives a little every <see cref="AdrenalineShotEffect.PeriodSeconds"/> for a while. Then it takes a
/// while before another break gives any. How much, how long and how often is server content
/// (<see cref="AugmentSkillRules"/>). Going down ends it. Times are the raid's world time, in seconds.
/// <para>Not thread-safe: the raid's game loop owns it.</para>
/// </summary>
public sealed class ShieldBreakStaminaBoost
{
    // The period is a rounded number, so an execution can fall right before its time.
    private const double PeriodTolerance = 1e-4;

    private readonly double _perPeriod;
    private readonly int _periods;
    private double _readyAt = double.NegativeInfinity;
    private double? _startedAt;
    private int _given;

    /// <summary>Starts with the boost ready.</summary>
    /// <param name="vitals">The character's vitals.</param>
    /// <param name="rules">What a break gives, and how often.</param>
    /// <param name="blocked">Whether something keeps the character from getting stamina now: a break then gives none, and the boost stays ready.</param>
    public ShieldBreakStaminaBoost(PlayerVitals vitals, AugmentSkillRules rules, Func<bool>? blocked = null)
    {
        ArgumentNullException.ThrowIfNull(vitals);
        ArgumentNullException.ThrowIfNull(rules);
        // The first one comes at once.
        _periods = (int)Math.Floor((rules.EmergencyAdrenalineSeconds / AdrenalineShotEffect.PeriodSeconds) + PeriodTolerance) + 1;
        _perPeriod = rules.EmergencyAdrenalineStamina / _periods;
        vitals.Damaged += outcome =>
        {
            if (!outcome.ShieldBroke || vitals.Status != PlayerStateStatus.Alive || vitals.Time < _readyAt || blocked?.Invoke() == true)
            {
                return;
            }

            _startedAt = vitals.Time;
            _given = 0;
            _readyAt = vitals.Time + rules.EmergencyAdrenalineCooldownSeconds;
        };
        vitals.StatusChanged += _ => _startedAt = null;
    }

    /// <summary>Takes the stamina due since the last call, for the character's simulation to add.</summary>
    /// <param name="now">World time.</param>
    /// <returns>The stamina; 0 when none is due.</returns>
    public float Take(double now)
    {
        if (_startedAt is not { } startedAt)
        {
            return 0;
        }

        int due = (int)Math.Clamp(Math.Floor(((now - startedAt) / AdrenalineShotEffect.PeriodSeconds) + PeriodTolerance) + 1, _given, _periods);
        float taken = (float)((due - _given) * _perPeriod);
        _given = due;
        if (due == _periods)
        {
            _startedAt = null;
        }

        return taken;
    }
}
