using Ares.Common.Game.Players;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Players;

/// <summary>What burns a character.</summary>
/// <param name="Name">What dealt it, for the damage log: an ARC, a player's round or a closed room.</param>
/// <param name="Shown">
/// Where it comes from as clients are shown it, with the thermal damage tag. Each execution lands where the character is then.
/// </param>
public sealed record BurnSource(string Name, PlayerHitSource Shown)
{
    /// <summary>User id of the player whose round set the character on fire; null for any other fire.</summary>
    public long? Attacker { get; init; }

    /// <summary>Damage each execution deals besides the effect's own; none by default.</summary>
    public IReadOnlyList<PlayerDamagePart> ExtraDamage { get; init; } = [];
}

/// <summary>A burn a character has.</summary>
/// <param name="Effect">The effect.</param>
/// <param name="Source">What applied it last.</param>
/// <param name="StartedAt">World time it was first applied: its executions follow each period from there.</param>
/// <param name="EndsAt">World time it ends; infinite for a burn that lasts until removed.</param>
public sealed record PlayerBurn(BurningEffect Effect, BurnSource Source, double StartedAt, double EndsAt)
{
    /// <summary>How many times it executed.</summary>
    public int Executions { get; init; }

    /// <summary>World time of its next execution; the first comes at once when the effect says so, otherwise a period after it was applied.</summary>
    public double NextAt => StartedAt + ((Executions + (Effect.Definition.ExecutePeriodicOnApplication ? 0 : 1)) * Effect.Definition.Period);
}

/// <summary>
/// The burns of a character (<see cref="BurningEffects"/>), each effect at most once: applying one that runs already starts
/// its duration again and leaves its period as it is, so a character in a flame burns at a steady rate. Dying and leaving
/// the raid put every burn out. Times are the raid's world time, in seconds.
/// </summary>
public sealed class PlayerBurning
{
    // What a rounded sum of periods may miss an execution or the end by.
    private const double Tolerance = 1e-6;

    private readonly Lock _lock = new();
    private readonly PlayerVitals _vitals;
    private PlayerBurn[] _burns = [];
    private bool _closed;

    /// <summary>Creates the state of a character that does not burn.</summary>
    /// <param name="vitals">The character's vitals: a dead one does not burn.</param>
    public PlayerBurning(PlayerVitals vitals)
    {
        _vitals = vitals ?? throw new ArgumentNullException(nameof(vitals));
        _vitals.StatusChanged += _ =>
        {
            if (Dead)
            {
                End();
            }
        };
    }

    /// <summary>The burns that run, in the order they were applied.</summary>
    public IReadOnlyList<PlayerBurn> Burns => Volatile.Read(ref _burns);

    /// <summary>Whether the character burns.</summary>
    public bool IsBurning => Burns.Count > 0;

    private bool Dead => _vitals.Status is not (PlayerStateStatus.Alive or PlayerStateStatus.Dbno);

    /// <summary>Burns the character, or keeps the burn of the same effect going.</summary>
    /// <param name="effect">The effect.</param>
    /// <param name="source">What applies it.</param>
    /// <param name="now">World time.</param>
    /// <returns>False when it does nothing: the character is dead or left the raid.</returns>
    public bool Apply(BurningEffect effect, BurnSource source, double now)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(source);
        lock (_lock)
        {
            if (!double.IsFinite(now) || _closed || Dead)
            {
                return false;
            }

            double endsAt = now + (effect.Definition.Duration ?? double.PositiveInfinity);
            int running = Array.FindIndex(_burns, burn => Same(burn, effect));
            Volatile.Write(ref _burns, running < 0
                ? [.. _burns, new PlayerBurn(effect, source, now, endsAt)]
                : [.. _burns.Select((burn, index) => index == running ? burn with { Source = source, EndsAt = Math.Max(burn.EndsAt, endsAt) } : burn)]);
            return true;
        }
    }

    /// <summary>Puts out the burn of an effect.</summary>
    /// <param name="effect">The effect.</param>
    /// <returns>False when the character does not have it.</returns>
    public bool Remove(BurningEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        lock (_lock)
        {
            PlayerBurn[] left = [.. _burns.Where(burn => !Same(burn, effect))];
            bool removed = left.Length < _burns.Length;
            Volatile.Write(ref _burns, left);
            return removed;
        }
    }

    /// <summary>Executes the burns up to a time, the one at a burn's end included, and puts out those that ran out.</summary>
    /// <param name="now">World time.</param>
    /// <param name="execute">Deals one execution's damage.</param>
    public void Advance(double now, Action<PlayerHit, BurnSource> execute)
    {
        ArgumentNullException.ThrowIfNull(execute);
        if (!double.IsFinite(now))
        {
            return;
        }

        while (Next(now) is { } burn)
        {
            execute(new PlayerHit([new PlayerDamagePart(ArcDamageType.Thermal, burn.Effect.Damage), .. burn.Source.ExtraDamage], null), burn.Source);
        }
    }

    /// <summary>Puts every burn out.</summary>
    private void End()
    {
        lock (_lock)
        {
            Volatile.Write(ref _burns, []);
        }
    }

    /// <summary>The character left the raid: puts every burn out, and no other one starts.</summary>
    internal void Close()
    {
        lock (_lock)
        {
            _closed = true;
            Volatile.Write(ref _burns, []);
        }
    }

    // Takes the next execution that is due, and drops the burns that ended before their next one.
    private PlayerBurn? Next(double now)
    {
        lock (_lock)
        {
            PlayerBurn? due = _burns.Where(burn => burn.NextAt <= Math.Min(now, burn.EndsAt) + Tolerance).MinBy(burn => burn.NextAt);
            PlayerBurn[] left = [.. _burns.Select(burn => burn == due ? burn with { Executions = burn.Executions + 1 } : burn)
                .Where(burn => burn.EndsAt > now || burn.NextAt <= burn.EndsAt + Tolerance)];
            Volatile.Write(ref _burns, left);
            return due;
        }
    }

    private static bool Same(PlayerBurn burn, BurningEffect effect) =>
        burn.Effect.Definition.EffectClass.Equals(effect.Definition.EffectClass, StringComparison.Ordinal);
}
