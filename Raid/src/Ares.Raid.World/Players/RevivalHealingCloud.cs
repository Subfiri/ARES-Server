using Ares.Common.Game.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Players;

/// <summary>
/// The healing cloud a character with an augment for it releases when revived from being downed (the skill Cloud of Renewal).
/// <para>
/// Verified from Paks (<c>DA_UIMetaData_CharacterSkill_RevivalTopUp.Modifiers</c> and <c>BP_WItem_HealthCloud</c>):
/// restores 45 HP over 3 s (1.5 HP every 0.1 s = 15 HP/s) within a 150 cm radius (<c>GasGameplayEffectRadius</c>),
/// with <c>MaxEffectDuration</c> = 3.1 s and a 45 s cooldown (<c>ThirdModifierValue</c>).
/// The cloud stays at the fixed location where the revive happened and heals every alive raider inside its radius. It is an object of
/// its own in the world, so it stays when the revived raider goes down again.
/// </para>
/// Times are the raid's world time, in seconds.
/// <para>Not thread-safe: the raid's game loop owns it.</para>
/// </summary>
public sealed class RevivalHealingCloud
{
    private readonly double _maxEffectDuration;
    private readonly double _period;
    private readonly double _healthPerPeriod;
    private readonly double _radiusCm;
    private readonly double _cooldown;
    private readonly int _maxTicks;
    private PlayerVitals? _target;
    private Vector3D? _center;
    private double _startedAt;
    private double _endsAt;
    private int _ticksApplied;
    private double _readyAt = double.NegativeInfinity;

    /// <summary>Monotonically increasing count of healing cloud triggers for replication to owner and observers.</summary>
    public int EffectSequence { get; private set; }

    /// <summary>Duration of the latest triggered cloud effect, in seconds.</summary>
    public double LastEffectDuration { get; private set; }

    /// <summary>Starts with no cloud running and cooldown ready.</summary>
    /// <param name="rules">Verified Cloud of Renewal parameters from <c>content/augment-skills.json</c>.</param>
    public RevivalHealingCloud(AugmentSkillRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        _maxEffectDuration = rules.RevivalTopUpMaxEffectDurationSeconds;
        _period = rules.RevivalTopUpPeriodSeconds;
        _healthPerPeriod = rules.RevivalTopUpHealthPerSecond * _period;
        _radiusCm = rules.RevivalTopUpRadiusCm;
        _cooldown = rules.RevivalTopUpCooldownSeconds;
        _maxTicks = Math.Max(1, (int)Math.Round(rules.RevivalTopUpDurationSeconds / _period));
    }

    /// <summary>Whether the healing cloud is currently active.</summary>
    public bool IsActive => _target is not null;

    /// <summary>Fixed world location where the active cloud was deployed; null when no cloud is active.</summary>
    public Vector3D? Center => _target is not null ? _center : null;

    /// <summary>Starts the healing cloud at the revive location if off cooldown.</summary>
    /// <param name="target">The revived raider's vitals.</param>
    /// <param name="now">World time when the revive completed, in seconds.</param>
    /// <param name="origin">Fixed world position where the revive happened; null when it is not known, then only the revived raider is healed.</param>
    /// <returns>True if the cloud was deployed, false if skipped due to cooldown or target status.</returns>
    public bool Trigger(PlayerVitals target, double now, Vector3D? origin)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Status != PlayerStateStatus.Alive || now < _readyAt)
        {
            return false;
        }

        _target = target;
        _center = origin;
        _startedAt = now;
        _endsAt = now + _maxEffectDuration;
        _ticksApplied = 0;
        _readyAt = now + _cooldown;
        EffectSequence++;
        LastEffectDuration = _maxEffectDuration;
        return true;
    }

    /// <summary>Advances the healing cloud up to <paramref name="now"/>, healing every alive raider inside its fixed radius.</summary>
    /// <param name="now">World time, in seconds.</param>
    /// <param name="players">All players in the raid.</param>
    public void Advance(double now, IReadOnlyList<RaidPlayer> players)
    {
        ArgumentNullException.ThrowIfNull(players);
        if (_target is not { } target)
        {
            return;
        }

        while (_ticksApplied < _maxTicks)
        {
            double nextAt = _startedAt + ((_ticksApplied + 1) * _period);
            if (nextAt > now + 1e-9)
            {
                break;
            }

            _ticksApplied++;
            if (_center is { } center)
            {
                foreach (RaidPlayer player in players)
                {
                    if (player is { Left: false, Departed: false, Vitals: { Status: PlayerStateStatus.Alive, IsFullHealth: false }, Motion.Motion.Position: var position }
                        && IsWithinRadius(center, position))
                    {
                        player.Vitals.Heal(_healthPerPeriod);
                    }
                }
            }
            else if (target is { Status: PlayerStateStatus.Alive, IsFullHealth: false })
            {
                target.Heal(_healthPerPeriod);
            }
        }

        if (_ticksApplied >= _maxTicks || now >= _endsAt)
        {
            Clear();
        }
    }

    private bool IsWithinRadius(Vector3D center, Vector3D position)
    {
        double dx = position.X - center.X;
        double dy = position.Y - center.Y;
        double dz = position.Z - center.Z;
        return (dx * dx) + (dy * dy) + (dz * dz) <= _radiusCm * _radiusCm;
    }

    private void Clear()
    {
        _target = null;
        _center = null;
    }
}
