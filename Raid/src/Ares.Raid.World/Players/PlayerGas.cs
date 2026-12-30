using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Players;

/// <summary>
/// The gas a character breathed (<see cref="GassedEffects.StaminaDrain"/>): it takes stamina every period and keeps the character
/// from sprinting until it wears off. Breathing it again while it lasts makes it last longer and leaves its period as it is.
/// Going down, dying, becoming invulnerable and leaving the raid end it. Times are the raid's world time, in seconds.
/// </summary>
public sealed class PlayerGas
{
    // What a rounded sum of periods may miss an execution by.
    private const double Tolerance = 1e-6;

    private static readonly double s_period = GassedEffects.StaminaDrain.Period;
    private static readonly double s_lasts = GassedEffects.StaminaDrain.Duration ?? double.PositiveInfinity;

    // A player whose time to connect again ran out leaves the raid from outside the game loop.
    private readonly Lock _lock = new();
    private readonly PlayerVitals _vitals;
    private Breath? _breath;
    private int _owed;
    private bool _starts;
    private bool _closed;

    /// <summary>Creates the state of a character that breathed none.</summary>
    /// <param name="vitals">The character's vitals: only one that <see cref="PlayerVitals.CanBeAffected"/> breathes gas.</param>
    public PlayerGas(PlayerVitals vitals)
    {
        _vitals = vitals ?? throw new ArgumentNullException(nameof(vitals));
        _vitals.StatusChanged += _ => End();
        _vitals.MadeInvulnerable += End;
    }

    /// <summary>The character breathes gas now.</summary>
    /// <param name="now">World time.</param>
    public void Breathe(double now)
    {
        if (!double.IsFinite(now))
        {
            return;
        }

        lock (_lock)
        {
            if (_closed || !_vitals.CanBeAffected)
            {
                return;
            }

            Execute(now);
            _breath = _breath is { } breath && now < breath.EndsAt ? breath with { EndsAt = now + s_lasts } : new Breath(now, now + s_lasts, 0);
        }
    }

    /// <summary>World time the gas in the character started to have its effect.</summary>
    /// <param name="now">World time.</param>
    /// <returns>The time, or null when it has none in it.</returns>
    public double? SinceAt(double now)
    {
        if (!double.IsFinite(now))
        {
            return null;
        }

        lock (_lock)
        {
            return _breath is { } breath && now < breath.EndsAt ? breath.StartedAt : null;
        }
    }

    /// <summary>Takes the stamina the gas cost since the last call, for the character's simulation to take off.</summary>
    /// <param name="now">World time.</param>
    /// <returns>The stamina; 0 when it cost none.</returns>
    public float Take(double now)
    {
        if (!double.IsFinite(now))
        {
            return 0;
        }

        lock (_lock)
        {
            Execute(now);
            int owed = _starts ? 0 : _owed;
            (_owed, _starts) = (0, false);
            return owed * GassedEffects.StaminaPerExecution;
        }
    }

    /// <summary>The character's simulation starts anew: what the gas cost until it first takes something is forgotten.</summary>
    internal void StartAnew()
    {
        lock (_lock)
        {
            _starts = true;
        }
    }

    /// <summary>The character left the raid: ends the gas, and it breathes no more.</summary>
    internal void Close()
    {
        lock (_lock)
        {
            _closed = true;
            End();
        }
    }

    // Counts the executions up to a time, the one at the end included.
    private void Execute(double now)
    {
        if (_breath is not { } breath)
        {
            return;
        }

        int due = (int)Math.Floor(((Math.Min(now, breath.EndsAt) - breath.StartedAt) / s_period) + Tolerance);
        _owed += Math.Max(0, due - breath.Executions);
        _breath = breath with { Executions = Math.Max(due, breath.Executions) };
    }

    private void End()
    {
        lock (_lock)
        {
            _breath = null;
            _owed = 0;
        }
    }

    // What the character has in it: since when, until when, and how often it took stamina.
    private sealed record Breath(double StartedAt, double EndsAt, int Executions);
}
