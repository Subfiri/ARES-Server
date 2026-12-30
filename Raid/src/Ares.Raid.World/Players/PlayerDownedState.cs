using Ares.Common.Game.Players;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// A downed raider's downed health from going down to death or revive, as the game's bleed effects run it, without clocks:
/// callers pass world times in seconds, never earlier than the last one passed.
/// <para>
/// The bleed effect is applied when the raider goes down and the movement bleed while they crawl; each executes every
/// period from its application (the first execution one period after it, unless the effect executes on application),
/// adding its magnitude (its coefficient times the raider's bleed rate) to the downed health, which stops at 0. While a
/// bleed block is active the bleed effects are inhibited: the periods keep running and the executions they reach are
/// skipped; when the block ends each effect's period inhibition policy applies. Damage while down comes off the downed
/// health, after the downing immunity. The raider dies when the downed health reaches 0.
/// </para>
/// Executions a change reaches (a crawl start or stop, a block, damage) are reported by the next <see cref="Advance"/>.
/// </summary>
public sealed class PlayerDownedState
{
    private readonly PlayerDownedSettings _settings;
    private readonly double _bleedRate;
    private readonly double _downedAt;
    private readonly BleedTimer _bleed;
    private readonly GameplayEffectDefinition _movementEffect;
    private readonly List<DownedBleedTick> _pending = [];
    private BleedTimer? _movement;
    private int _blocks;
    private double _time;

    /// <summary>A raider going down at <paramref name="downedAt"/> with <paramref name="dbnoHealth"/>.</summary>
    /// <param name="data">The character's downed settings from the game data.</param>
    /// <param name="settings">The downed rules the game files do not hold.</param>
    /// <param name="downedAt">World time the raider went down.</param>
    /// <param name="dbnoHealth">Downed health the raider goes down with (see <see cref="PlayerDowning.Hit"/>).</param>
    /// <param name="bleedRate">The raider's bleed rate (<c>DBNOBleedRateHealthPerSecond</c>; 1 without a skill that lowers it).</param>
    /// <exception cref="ArgumentException">A bleed effect has a modifier this state cannot run.</exception>
    public PlayerDownedState(PlayerDownedDefinition data, PlayerDownedSettings settings, double downedAt, double dbnoHealth, double bleedRate = 1)
    {
        ArgumentNullException.ThrowIfNull(data);
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        Check(data.BleedEffect);
        Check(data.MovementBleedEffect);
        _bleedRate = bleedRate;
        _movementEffect = data.MovementBleedEffect;
        _downedAt = downedAt;
        _time = downedAt;
        DbnoHealth = Math.Max(0, dbnoHealth);
        _bleed = Start(data.BleedEffect, downedAt);
        if (DbnoHealth <= 0)
        {
            DiedAt = downedAt;
        }
    }

    /// <summary>The downed health.</summary>
    public double DbnoHealth { get; private set; }

    /// <summary>World time the raider died, or null while they are down.</summary>
    public double? DiedAt { get; private set; }

    /// <summary>Whether the raider died (downed health 0).</summary>
    public bool IsDead => DiedAt is not null;

    /// <summary>Whether the movement bleed runs (the raider crawls).</summary>
    public bool Crawling => _movement is not null;

    private bool BleedBlocked => _blocks > 0;

    /// <summary>
    /// Runs the bleed up to <paramref name="now"/> and returns the executions since the last call, in time order; the
    /// last one of a death leaves the downed health at 0.
    /// </summary>
    /// <param name="now">World time.</param>
    /// <returns>The executions that took downed health.</returns>
    public IReadOnlyList<DownedBleedTick> Advance(double now)
    {
        RunTo(now);
        DownedBleedTick[] ticks = [.. _pending];
        _pending.Clear();
        return ticks;
    }

    /// <summary>Starts or stops the movement bleed at <paramref name="at"/>: it runs while the raider crawls.</summary>
    /// <param name="crawling">Whether the raider crawls.</param>
    /// <param name="at">World time of the change.</param>
    public void SetCrawling(bool crawling, double at)
    {
        RunTo(at);
        if (IsDead || crawling == Crawling)
        {
            return;
        }

        _movement = crawling ? Start(_movementEffect, at) : null;
    }

    /// <summary>Starts a bleed block (for example a stabilizing effect) at <paramref name="at"/>; blocks can overlap.</summary>
    /// <param name="at">World time the block starts.</param>
    public void AddBleedBlock(double at)
    {
        RunTo(at);
        _blocks++;
    }

    /// <summary>Ends a bleed block at <paramref name="at"/>; the bleed resumes when the last one ends.</summary>
    /// <param name="at">World time the block ends.</param>
    /// <exception cref="InvalidOperationException">No block is active.</exception>
    public void RemoveBleedBlock(double at)
    {
        RunTo(at);
        if (_blocks == 0)
        {
            throw new InvalidOperationException("No bleed block is active");
        }

        if (--_blocks != 0 || IsDead)
        {
            return;
        }

        Uninhibited(_bleed, at);
        if (_movement is { } movement)
        {
            Uninhibited(movement, at);
        }
    }

    /// <summary>
    /// Damage to the downed raider at <paramref name="at"/>: <paramref name="damage"/> times
    /// <paramref name="multiplier"/> (the downed damage multiplier of the raider's skills; 1 without one) comes off the
    /// downed health, except during the downing immunity.
    /// </summary>
    /// <param name="damage">The health damage of the hit (after shield and resistance).</param>
    /// <param name="at">World time of the hit.</param>
    /// <param name="multiplier">The downed damage multiplier.</param>
    /// <returns>The downed health the hit took.</returns>
    public double TakeDamage(double damage, double at, double multiplier = 1)
    {
        RunTo(at);
        if (IsDead || !(damage > 0) || at < _downedAt + _settings.DownedImmunitySeconds)
        {
            return 0;
        }

        double taken = Math.Min(DbnoHealth, damage * multiplier);
        DbnoHealth -= taken;
        if (DbnoHealth > 0)
        {
            return taken;
        }

        DbnoHealth = 0;
        DiedAt = at;
        return taken;
    }

    /// <summary>
    /// Restores up to <paramref name="amount"/> downed health at <paramref name="at"/>, stopping at <paramref name="ceiling"/>.
    /// Does nothing if dead or already at or above the ceiling.
    /// </summary>
    /// <param name="amount">Downed health to restore.</param>
    /// <param name="ceiling">Maximum downed health this heal may reach.</param>
    /// <param name="at">World time of the heal.</param>
    /// <returns>The downed health actually restored.</returns>
    public double Heal(double amount, double ceiling, double at)
    {
        RunTo(at);
        if (IsDead || !(amount > 0) || DbnoHealth >= ceiling)
        {
            return 0;
        }

        double before = DbnoHealth;
        DbnoHealth = Math.Min(ceiling, DbnoHealth + amount);
        return DbnoHealth - before;
    }

    private static void Check(GameplayEffectDefinition effect)
    {
        if (!effect.IsPeriodic || effect.Modifiers.Any(modifier => modifier.Attribute != PropertyNames.DbnoHealth
                || modifier.Operation != GameplayModifierOperation.AddBase
                || modifier.MagnitudeKind is not (GameplayMagnitudeKind.ScalableFloat or GameplayMagnitudeKind.AttributeBased)
                || (modifier.MagnitudeKind == GameplayMagnitudeKind.AttributeBased && modifier.BackingAttribute != PropertyNames.DbnoBleedRateHealthPerSecond)))
        {
            throw new ArgumentException($"{effect.EffectClass} is not a periodic downed health bleed by bleed rate", nameof(effect));
        }
    }

    private BleedTimer Start(GameplayEffectDefinition effect, double at)
    {
        double magnitude = effect.Modifiers.Sum(modifier => modifier.Magnitude(_bleedRate));
        BleedTimer timer = new(effect, magnitude, at + effect.Period);
        if (effect.ExecutePeriodicOnApplication && !BleedBlocked)
        {
            Execute(timer, at);
        }

        return timer;
    }

    private void Uninhibited(BleedTimer timer, double at)
    {
        switch (timer.Effect.PeriodInhibitionPolicy)
        {
            case GameplayPeriodInhibitionPolicy.ResetPeriod:
                timer.Next = at + timer.Effect.Period;
                break;
            case GameplayPeriodInhibitionPolicy.ExecuteAndResetPeriod:
                timer.Next = at + timer.Effect.Period;
                Execute(timer, at);
                break;
            case GameplayPeriodInhibitionPolicy.NeverReset:
            default:
                break;
        }
    }

    // Runs every execution due up to the time, earliest first (the bleed before the movement bleed at the same time).
    private void RunTo(double now)
    {
        if (!double.IsFinite(now))
        {
            throw new ArgumentOutOfRangeException(nameof(now), now, "World time must be finite");
        }

        if (now < _time)
        {
            throw new ArgumentOutOfRangeException(nameof(now), now, $"World time went back from {_time}");
        }

        while (!IsDead)
        {
            BleedTimer timer = _movement is { } movement && movement.Next < _bleed.Next ? movement : _bleed;
            if (timer.Next > now)
            {
                break;
            }

            double at = timer.Next;
            timer.Next += timer.Effect.Period;
            if (!BleedBlocked)
            {
                Execute(timer, at);
            }
        }

        _time = now;
    }

    private void Execute(BleedTimer timer, double at)
    {
        DbnoHealth = Math.Max(0, DbnoHealth + timer.Magnitude);
        _pending.Add(new DownedBleedTick(at, timer.Effect, timer.Magnitude, DbnoHealth));
        if (DbnoHealth <= 0)
        {
            DiedAt = at;
        }
    }

    /// <summary>A running bleed effect: its magnitude per execution and the time of its next execution.</summary>
    private sealed class BleedTimer(GameplayEffectDefinition effect, double magnitude, double next)
    {
        public GameplayEffectDefinition Effect { get; } = effect;

        public double Magnitude { get; } = magnitude;

        public double Next { get; set; } = next;
    }
}

/// <summary>An execution of a bleed effect on a downed raider.</summary>
/// <param name="At">World time of the execution.</param>
/// <param name="Effect">The bleed effect that executed.</param>
/// <param name="Magnitude">What it added to the downed health (negative for a bleed), before the downed health stopped at 0.</param>
/// <param name="DbnoHealth">The downed health after it.</param>
public sealed record DownedBleedTick(double At, GameplayEffectDefinition Effect, double Magnitude, double DbnoHealth);
