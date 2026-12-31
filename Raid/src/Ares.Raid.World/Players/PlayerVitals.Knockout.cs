using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Players;

/// <summary>Another player holding the knockout interaction of a downed character.</summary>
/// <param name="Attacker">The player knocking the character out.</param>
/// <param name="StartedAt">The raid's world time the hold started, in seconds.</param>
public sealed record PlayerKnockout(long Attacker, double StartedAt)
{
    /// <summary>The raid's world time the hold completes, in seconds (<see cref="PlayerDownedDefaults.KnockoutHoldDuration"/> after its start).</summary>
    public double CompletesAt => StartedAt + PlayerDownedDefaults.KnockoutHoldDuration;
}

/// <summary>
/// A downed character being knocked out: one player at a time holds its knockout interaction; the hold ends when it
/// completes (the character dies, killed by that player), when the attacker stops or when the character's life state
/// changes (it died otherwise or got up).
/// </summary>
public sealed partial class PlayerVitals
{
    /// <summary>The knockout in progress on the downed character, or null.</summary>
    public PlayerKnockout? Knockout { get; private set; }

    /// <summary>A player starts holding the downed character's knockout interaction now.</summary>
    /// <param name="attacker">The player.</param>
    /// <returns>False when the character is not downed or someone already knocks it out.</returns>
    public bool StartKnockout(long attacker)
    {
        double now = Now();
        Advance(now);
        if (Status != PlayerStateStatus.Dbno || Invulnerable || Knockout is not null || Reviving is not null || DefibInProgress)
        {
            return false;
        }

        Knockout = new PlayerKnockout(attacker, now);
        return true;
    }

    /// <summary>The player knocking the character out stopped before the hold completed: the character stays downed.</summary>
    /// <param name="attacker">The player.</param>
    /// <remarks>Nothing changes when that player does not knock the character out.</remarks>
    public void InterruptKnockout(long attacker)
    {
        if (Knockout?.Attacker == attacker)
        {
            Knockout = null;
        }
    }

    /// <summary>The knockout's hold completed: the downed character dies now, killed by the player who held it.</summary>
    /// <param name="attacker">The player.</param>
    /// <returns>False when the character is no longer downed or that player does not knock it out.</returns>
    public bool CompleteKnockout(long attacker)
    {
        double now = Now();
        Advance(now);
        if (Status != PlayerStateStatus.Dbno || Invulnerable || Knockout?.Attacker != attacker)
        {
            return false;
        }

        Die(now, PlayerDeathCause.Knockout, attacker);
        return true;
    }
}
