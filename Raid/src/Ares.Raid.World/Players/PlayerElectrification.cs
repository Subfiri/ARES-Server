using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Players;

/// <summary>Where a character is in an electric shock.</summary>
public enum ElectrifiedPhase : byte
{
    /// <summary>No shock runs.</summary>
    None = 0,

    /// <summary>The character is stunned and slowed.</summary>
    Stunned = 1,

    /// <summary>The stun ran its time: the character cannot be stunned.</summary>
    Immune = 2,

    /// <summary>The character is still stunned, but the slow is over.</summary>
    StunnedOnly = 3,
}

/// <summary>
/// The electric shock of a character (<see cref="ElectrifiedEffects"/>): a stun with its slow, then an immunity. The stun is
/// refused while one runs, without starting it again, and during the immunity. The immunity ends the slow with the stun; a stun
/// that lasts longer than the slow goes on without it.
/// Going down, dying, becoming invulnerable and leaving the raid end the shock, without an immunity. Times are the raid's world time, in seconds.
/// </summary>
public sealed class PlayerElectrification
{
    private static readonly double s_slowSeconds = Seconds(ElectrifiedEffects.Slow);
    private static readonly double s_immunitySeconds = Seconds(ElectrifiedEffects.Immunity);
    private static readonly Shock s_none = new(ElectrifiedEffects.Stun, double.NegativeInfinity);

    private readonly PlayerVitals _vitals;
    private Shock _shock = s_none;
    private bool _closed;

    /// <summary>Creates the state of a character without a shock.</summary>
    /// <param name="vitals">The character's vitals: only one that <see cref="PlayerVitals.CanBeAffected"/> is stunned.</param>
    public PlayerElectrification(PlayerVitals vitals)
    {
        _vitals = vitals ?? throw new ArgumentNullException(nameof(vitals));
        _vitals.StatusChanged += _ => End();
        _vitals.MadeInvulnerable += End;
    }

    /// <summary>World time the running shock's stun started; not finite without a shock.</summary>
    public double StunnedAt => Volatile.Read(ref _shock).At;

    /// <summary>World time the running shock's immunity starts; not finite without a shock.</summary>
    public double ImmuneAt => Volatile.Read(ref _shock).Ends;

    /// <summary>The stun of the running or the latest shock.</summary>
    public GameplayEffectDefinition Stun => Volatile.Read(ref _shock).Stun;

    /// <summary>An electric shock hits the character now: it is stunned and slowed, then immune.</summary>
    /// <param name="now">World time.</param>
    /// <param name="stun">The stun; null for that of a Hornet.</param>
    /// <returns>False when it does nothing: the character is stunned or immune already, is not up, is invulnerable, or left the raid.</returns>
    public bool Electrify(double now, GameplayEffectDefinition? stun = null)
    {
        if (!double.IsFinite(now) || Volatile.Read(ref _closed) || !_vitals.CanBeAffected || PhaseAt(now) != ElectrifiedPhase.None)
        {
            return false;
        }

        Volatile.Write(ref _shock, new Shock(stun ?? ElectrifiedEffects.Stun, now));
        return true;
    }

    /// <summary>Where the character is in its shock.</summary>
    /// <param name="now">World time.</param>
    /// <returns>The phase.</returns>
    public ElectrifiedPhase PhaseAt(double now)
    {
        Shock shock = Volatile.Read(ref _shock);
        if (!double.IsFinite(now) || !double.IsFinite(shock.At) || now < shock.At)
        {
            return ElectrifiedPhase.None;
        }

        double elapsed = now - shock.At;
        return elapsed switch
        {
            _ when elapsed < Math.Min(shock.Lasts, s_slowSeconds) => ElectrifiedPhase.Stunned,
            _ when elapsed < shock.Lasts => ElectrifiedPhase.StunnedOnly,
            _ when elapsed < shock.Lasts + s_immunitySeconds => ElectrifiedPhase.Immune,
            _ => ElectrifiedPhase.None,
        };
    }

    /// <summary>
    /// Whether the character is stunned: it cannot fire, reload, use or equip an item, interact, jump, sprint, crouch or roll.
    /// </summary>
    /// <param name="now">World time.</param>
    /// <returns>True while the stun runs.</returns>
    public bool IsStunned(double now) => PhaseAt(now) is ElectrifiedPhase.Stunned or ElectrifiedPhase.StunnedOnly;

    /// <summary>Whether the character is slowed, which the immunity ends with the stun.</summary>
    /// <param name="now">World time.</param>
    /// <returns>True while the slow runs.</returns>
    public bool IsSlowed(double now) => PhaseAt(now) == ElectrifiedPhase.Stunned;

    /// <summary>Whether the character is immune to electric shocks.</summary>
    /// <param name="now">World time.</param>
    /// <returns>True while the immunity runs.</returns>
    public bool IsImmune(double now) => PhaseAt(now) == ElectrifiedPhase.Immune;

    /// <summary>Ends the shock at once, without an immunity.</summary>
    private void End() => Volatile.Write(ref _shock, s_none);

    /// <summary>The character left the raid: ends the shock, and no other one starts.</summary>
    internal void Close()
    {
        Volatile.Write(ref _closed, true);
        End();
    }

    private static double Seconds(GameplayEffectDefinition effect) =>
        effect.Duration ?? throw new InvalidOperationException($"{effect.EffectClass} has no duration");

    // A shock, whose parts change together: its stun and when it started.
    private sealed record Shock(GameplayEffectDefinition Stun, double At)
    {
        public double Lasts { get; } = Seconds(Stun);

        public double Ends => At + Lasts;
    }
}
