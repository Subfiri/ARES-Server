using Ares.Common.Game.Players;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Players;

/// <summary>What ended a character's life.</summary>
public enum PlayerDeathCause : byte
{
    /// <summary>Damage took the last downed health, or a hit downed the character with none.</summary>
    Damage = 0,

    /// <summary>The bleed took the last downed health.</summary>
    BledOut = 1,

    /// <summary>An operator killed the character.</summary>
    Operator = 2,

    /// <summary>The player left the raid without extracting: their character was killed where it stood.</summary>
    Abandoned = 3,

    /// <summary>The player surrendered from the game's menu: their character was killed where it stood.</summary>
    Surrendered = 4,

    /// <summary>The downed player gave up: their character died where it lay.</summary>
    GaveUp = 5,

    /// <summary>Another player finished the downed character with its knockout interaction.</summary>
    Knockout = 6,

    /// <summary>A fall's damage took the last health or downed health.</summary>
    Fall = 7,

    /// <summary>The raid's time ran out with the character still in it.</summary>
    TimeExpired = 8,
}

/// <summary>A character's death.</summary>
/// <param name="At">The raid's world time of the death, in seconds.</param>
/// <param name="Cause">What ended the character's life.</param>
/// <param name="Killer">The player whose hit or knockout killed the character, null when none did (it bled out, for one).</param>
public sealed record PlayerDeath(double At, PlayerDeathCause Cause, long? Killer = null);

/// <summary>
/// The character's life state: up (<see cref="PlayerStateStatus.Alive"/>), downed (<see cref="PlayerStateStatus.Dbno"/>)
/// with a downed health that bleeds out (<see cref="PlayerDownedState"/>), or dead. A downed character crawling bleeds
/// faster; one revived gets up with <see cref="PlayerDowning.ReviveHealth"/>. Death is final: the raid's death exit
/// follows <see cref="Died"/>.
/// </summary>
public sealed partial class PlayerVitals
{
    private readonly PlayerDownedDefinition? _downedData;
    private readonly PlayerDownedSettings _downedSettings;
    private readonly DownedModifiers _downedModifiers;
    private readonly Func<double>? _clock;
    private PlayerDownedState? _downed;
    private bool _bleedHeld;
    private bool _dbnoBleedBlocked;

    /// <summary>Raised when the character's life state changed (it went down, died or was revived), after the change.</summary>
    public event Action<PlayerStateStatus>? StatusChanged;

    /// <summary>
    /// Raised once when the character dies, after <see cref="StatusChanged"/>: the raid's death exit (the end of the
    /// player's round and their body) starts from it.
    /// </summary>
    public event Action<PlayerDeath>? Died;

    /// <summary>The character's life state: <see cref="PlayerStateStatus.Alive"/>, <see cref="PlayerStateStatus.Dbno"/> or <see cref="PlayerStateStatus.Dead"/>.</summary>
    public PlayerStateStatus Status { get; private set; } = PlayerStateStatus.Alive;

    /// <summary>Whether the character is downed (and not dead).</summary>
    public bool IsDbno => Status == PlayerStateStatus.Dbno;

    /// <summary>Whether the character is dead.</summary>
    public bool IsDead => Status == PlayerStateStatus.Dead;

    /// <summary>The raid's world time the vitals reached, in seconds: that of a hit, while <see cref="Damaged"/> is raised.</summary>
    public double Time { get; private set; }

    /// <summary>Counts the life state changes, so readers can tell a change they have not seen yet.</summary>
    public int StatusVersion { get; private set; }

    /// <summary>The raid's world time the character last went down, in seconds; null before the first time.</summary>
    public double? DownedAt { get; private set; }

    /// <summary>What last downed the character; null before the first time.</summary>
    public PlayerDeathCause? DownedCause { get; private set; }

    /// <summary>The character's death, or null while it lives.</summary>
    public PlayerDeath? Death { get; private set; }

    /// <summary>Whether the downed character crawls: the movement bleed runs.</summary>
    public bool Crawling => IsDbno && _downed is { Crawling: true };

    /// <summary>The latest hit with damage the character took, where it came from and landed; null before the first such hit.</summary>
    public DamageTaken? LatestDamage { get; private set; }

    /// <summary>The time the character's revive takes, in seconds, before a reviver's skills; null without downed settings.</summary>
    public double? ReviveSeconds => _downedData is not null ? PlayerDowning.ReviveSeconds(_downedData.TimeToReviveFromDbno) : null;

    /// <summary>
    /// Runs a downed character's bleed up to <paramref name="now"/>: each execution takes downed health, and the last one
    /// kills. Earlier times than one already given are taken as that one.
    /// </summary>
    /// <param name="now">The raid's world time, in seconds.</param>
    public void Advance(double now)
    {
        Time = Math.Max(Time, now);
        if (Status != PlayerStateStatus.Dbno || _downed is not { } downed)
        {
            return;
        }

        if (downed.Advance(Time).Count > 0)
        {
            DbnoHealth = downed.DbnoHealth;
        }

        if (downed.DiedAt is { } died)
        {
            Die(died, PlayerDeathCause.BledOut);
        }
    }

    /// <summary>The downed character starts or stops crawling now, which starts or stops the movement bleed.</summary>
    /// <param name="crawling">Whether the character crawls.</param>
    public void SetCrawling(bool crawling)
    {
        double now = Now();
        Advance(now);
        if (!IsDbno || _downed is not { } downed)
        {
            return;
        }

        if (crawling && _dbnoBleedBlocked)
        {
            downed.RemoveBleedBlock(now);
            _dbnoBleedBlocked = false;
        }

        downed.SetCrawling(crawling, now);
    }

    /// <summary>Holds the bleed of the character from now on while it is downed, also when it only goes down later, or lets it run again.</summary>
    /// <param name="held">Whether the bleed is held.</param>
    public void HoldBleed(bool held)
    {
        double now = Now();
        Advance(now);
        if (held == _bleedHeld)
        {
            return;
        }

        _bleedHeld = held;
        if (!IsDbno || _downed is not { } downed)
        {
            return;
        }

        if (held)
        {
            downed.AddBleedBlock(now);
        }
        else
        {
            downed.RemoveBleedBlock(now);
        }
    }

    /// <summary>
    /// Restores up to <paramref name="amount"/> downed health, stopping at <paramref name="ceiling"/>.
    /// Does nothing if the character is not downed or has no downed health left.
    /// </summary>
    /// <param name="amount">Downed health to restore.</param>
    /// <param name="ceiling">Maximum downed health this heal may reach.</param>
    public void HealDbno(double amount, double ceiling)
    {
        double now = Now();
        Advance(now);
        if (Status != PlayerStateStatus.Dbno || _downed is not { } downed || DbnoHealth <= 0)
        {
            return;
        }

        _ = downed.Heal(amount, ceiling, now);
        DbnoHealth = downed.DbnoHealth;
    }

    /// <summary>Pauses or resumes downed bleed-out (for example while Emergency Tourniquet stabilizes a stationary character).</summary>
    /// <param name="blocked">Whether bleed-out is paused.</param>
    public void SetDbnoBleedBlocked(bool blocked)
    {
        double now = Now();
        Advance(now);
        if (Status != PlayerStateStatus.Dbno || _downed is not { } downed || blocked == _dbnoBleedBlocked)
        {
            return;
        }

        if (blocked)
        {
            downed.AddBleedBlock(now);
        }
        else
        {
            downed.RemoveBleedBlock(now);
        }

        _dbnoBleedBlocked = blocked;
    }

    /// <summary>Downs the character now with its full downed health, whatever the damage rules (an operator's command).</summary>
    /// <returns>False when the character is not up or has no downed settings.</returns>
    public bool Down()
    {
        double now = Now();
        Advance(now);
        if (Status != PlayerStateStatus.Alive || _downedData is null)
        {
            return false;
        }

        Health = 0;
        GoDown(now, DbnoMaxHealth * PlayerDownedDefaults.StartingDbnoHealthFraction, PlayerDeathCause.Operator);
        return true;
    }

    /// <summary>The downed character gives up: it dies now, where it lies.</summary>
    /// <remarks>A character that is not downed (up or dead already) is left as it is.</remarks>
    public void GiveUp()
    {
        Advance(Now());
        if (Status == PlayerStateStatus.Dbno)
        {
            Kill(PlayerDeathCause.GaveUp);
        }
    }

    /// <summary>
    /// Kills the character now, both its health and its downed health taken: one who is up goes down and dies at once,
    /// one who is downed dies.
    /// </summary>
    /// <param name="cause">What kills it: an operator's command, its player surrendering or leaving the raid.</param>
    /// <returns>False when the character is dead already or has no downed settings.</returns>
    public bool Kill(PlayerDeathCause cause = PlayerDeathCause.Operator)
    {
        double now = Now();
        Advance(now);
        if (Status == PlayerStateStatus.Dead || _downedData is null)
        {
            return false;
        }

        if (Status == PlayerStateStatus.Alive)
        {
            Health = 0;
            GoDown(now, DbnoMaxHealth * PlayerDownedDefaults.StartingDbnoHealthFraction, cause);
        }

        if (Status != PlayerStateStatus.Dead)
        {
            Die(now, cause);
        }

        return true;
    }

    /// <summary>Revives the downed character now: it gets up with <see cref="PlayerDowning.ReviveHealth"/> and its bleed ends.</summary>
    /// <returns>False when the character is not downed.</returns>
    public bool Revive() => ReviveAt(PlayerDowning.ReviveHealth(MaxHealth));

    // Revives the downed character now with `health` clamped to [0, MaxHealth] and ends its bleed.
    private bool ReviveAt(double health)
    {
        Advance(Now());
        if (Status != PlayerStateStatus.Dbno)
        {
            return false;
        }

        _downed = null;
        _dbnoBleedBlocked = false;
        Health = Math.Min(MaxHealth, Math.Max(0, health));
        SetStatus(PlayerStateStatus.Alive);
        return true;
    }

    // What a hit's outcome does to the life state: a lethal hit downs a character who is up, a downed character loses
    // downed health, either for the given cause and by the given player. Returns whether the life state or the downed health changed.
    private bool Hit(PlayerDamageOutcome outcome, double now, PlayerDeathCause cause, long? attacker)
    {
        switch (Status)
        {
            case PlayerStateStatus.Alive when _downedData is not null:
            {
                PlayerDowningOutcome downing = PlayerDowning.Hit(_rules, _downedSettings, DbnoMaxHealth, outcome);
                if (!downing.Downed)
                {
                    return false;
                }

                Health = downing.Health;
                GoDown(now, downing.DbnoHealth, cause, attacker);
                return true;
            }
            case PlayerStateStatus.Dbno when _downed is { } downed:
            {
                if (!(downed.TakeDamage(outcome.HealthDamage, now) > 0))
                {
                    return false;
                }

                DbnoHealth = downed.DbnoHealth;
                if (downed.DiedAt is { } died)
                {
                    Die(died, cause, attacker);
                }

                return true;
            }
            default:
                return false;
        }
    }

    private void GoDown(double at, double dbnoHealth, PlayerDeathCause cause, long? attacker = null)
    {
        _downed = new PlayerDownedState(_downedData!, _downedSettings, at, dbnoHealth, _downedModifiers.BleedRate);
        if (_bleedHeld)
        {
            _downed.AddBleedBlock(at);
        }

        DbnoHealth = _downed.DbnoHealth;
        DownedAt = at;
        DownedCause = cause;
        SetStatus(PlayerStateStatus.Dbno);
        if (_downed.DiedAt is { } died)
        {
            Die(died, cause, attacker);
        }
    }

    private void Die(double at, PlayerDeathCause cause, long? killer = null)
    {
        _dbnoBleedBlocked = false;
        DbnoHealth = 0;
        Death = new PlayerDeath(at, cause, killer);
        SetStatus(PlayerStateStatus.Dead);
        Died?.Invoke(Death);
    }

    // A change of the life state ends any knockout, revive or defib in progress: the character died or got up.
    private void SetStatus(PlayerStateStatus status)
    {
        Knockout = null;
        Reviving = null;
        DefibInProgress = false;
        Status = status;
        StatusVersion++;
        StatusChanged?.Invoke(status);
    }

    // The raid's world time now, never earlier than a time already given.
    private double Now() => Time = Math.Max(Time, _clock?.Invoke() ?? Time);
}
