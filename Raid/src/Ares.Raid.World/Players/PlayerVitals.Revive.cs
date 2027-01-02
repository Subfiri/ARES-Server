using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Players;

/// <summary>A squadmate holding the revive interaction of a downed character.</summary>
/// <param name="Reviver">The player reviving the character.</param>
/// <param name="StartedAt">The raid's world time the hold started, in seconds.</param>
/// <param name="Duration">How long the revive hold takes, in seconds.</param>
public sealed record PlayerRevive(long Reviver, double StartedAt, double Duration)
{
    /// <summary>The raid's world time the hold completes, in seconds.</summary>
    public double CompletesAt => StartedAt + Duration;
}

/// <summary>
/// A downed character being revived by a squadmate: one player at a time holds its revive interaction; the hold ends when
/// it completes (the character gets up with <see cref="PlayerDowning.ReviveHealth"/>), when the reviver stops, or when the
/// character's life state changes (it died or got up otherwise).
/// </summary>
public sealed partial class PlayerVitals
{
    /// <summary>The revive in progress on the downed character, or null.</summary>
    public PlayerRevive? Reviving { get; private set; }

    /// <summary>Whether another player's defibrillator use is currently active against this downed character.</summary>
    public bool DefibInProgress { get; private set; }

    /// <summary>Whether this standing character is currently using a defibrillator on a downed player.</summary>
    public bool DefibUsing { get; private set; }

    /// <summary>Whether the character is held in place: a downed character during a knockout or defibrillator use, or a standing character using a defibrillator.</summary>
    public bool HeldInPlace => (Status == PlayerStateStatus.Dbno && (Knockout is not null || DefibInProgress))
        || (Status == PlayerStateStatus.Alive && DefibUsing);

    /// <summary>World time the character was last revived and started getting up, in seconds; not finite when it never was.</summary>
    public double GotUpAt { get; private set; } = double.NegativeInfinity;

    /// <summary>Whether the revived character is still getting up (<see cref="GettingUpEffect"/>).</summary>
    /// <param name="now">World time, in seconds.</param>
    /// <returns>True until it can move, jump, fire and aim again.</returns>
    public bool IsGettingUp(double now) => Status == PlayerStateStatus.Alive && now < GotUpAt + PlayerDownedDefaults.GettingUpSeconds;

    /// <summary>Marks whether another player's defibrillator use is actively running against this downed character.</summary>
    /// <param name="active">True while the defibrillator use is active; false when cancelled, interrupted or completed.</param>
    public void SetDefibInProgress(bool active)
    {
        bool next = Status == PlayerStateStatus.Dbno && active;
        if (DefibInProgress == next)
        {
            return;
        }

        DefibInProgress = next;
        HoldBleed(BleedHolds.Defib, next);
    }

    /// <summary>Marks whether this standing character is currently using a defibrillator on a downed player.</summary>
    /// <param name="active">True while the defibrillator use is active; false when cancelled, interrupted or completed.</param>
    public void SetDefibUsing(bool active)
    {
        DefibUsing = Status == PlayerStateStatus.Alive && active;
    }

    /// <summary>A player starts holding the downed character's revive interaction now.</summary>
    /// <param name="reviver">The player.</param>
    /// <param name="duration">How long the hold takes, in seconds.</param>
    /// <returns>False when the character is not downed, is already being revived, knocked out or defibbed, or the duration is not positive.</returns>
    public bool StartRevive(long reviver, double duration)
    {
        double now = Now();
        Advance(now);
        if (Status != PlayerStateStatus.Dbno || Reviving is not null || Knockout is not null || DefibInProgress || !double.IsFinite(duration) || duration <= 0)
        {
            return false;
        }

        Reviving = new PlayerRevive(reviver, now, duration);
        return true;
    }

    /// <summary>The player reviving the character stopped before the hold completed: the character stays downed.</summary>
    /// <param name="reviver">The player.</param>
    /// <remarks>Nothing changes when that player does not revive the character.</remarks>
    public void InterruptRevive(long reviver)
    {
        if (Reviving?.Reviver == reviver)
        {
            Reviving = null;
        }
    }

    /// <summary>The revive's hold completed: the downed character gets up now with <see cref="PlayerDowning.ReviveHealth"/>.</summary>
    /// <param name="reviver">The player.</param>
    /// <returns>False when the character is no longer downed or that player does not revive it.</returns>
    public bool CompleteRevive(long reviver)
    {
        double now = Now();
        Advance(now);
        if (Status != PlayerStateStatus.Dbno || Reviving?.Reviver != reviver)
        {
            return false;
        }

        return Revive();
    }

    /// <summary>A player revived the downed character with a defibrillator: it gets up now with <paramref name="health"/>.</summary>
    /// <param name="health">Health the character gets up with, clamped to <see cref="MaxHealth"/>.</param>
    /// <returns>False when the character is not downed, is being knocked out, or <paramref name="health"/> is not positive.</returns>
    public bool DefibRevive(double health)
    {
        double now = Now();
        Advance(now);
        if (Status != PlayerStateStatus.Dbno || Knockout is not null || !double.IsFinite(health) || health <= 0)
        {
            return false;
        }

        return ReviveAt(health);
    }
}
