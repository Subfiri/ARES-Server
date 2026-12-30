using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Inventory;

/// <summary>What a melee item reads on a tick.</summary>
/// <param name="Time">Simulation time at the end of the tick, in time units.</param>
/// <param name="PrimaryPressed">Whether the primary control went down with the tick.</param>
/// <param name="SecondaryPressed">Whether the secondary control went down with the tick.</param>
/// <param name="Blocked">Whether something keeps the character from attacking (a roll, a vault, a ladder, a stun).</param>
/// <param name="Exhausted">Whether the character was exhausted after the tick before.</param>
public readonly record struct MeleeInput(long Time, bool PrimaryPressed, bool SecondaryPressed, bool Blocked = false, bool Exhausted = false);

/// <summary>
/// The attack of a melee item (<c>UPendulumMeleeItemNode</c>), which the client simulates by the same rules. A press starts
/// the weapon's wind-up, then it hits for a moment and is brought back. A press during the hit or the way back waits until
/// the running attack lets the next one start; early enough, that one is chained to it.
/// </summary>
public readonly record struct MeleeSwing
{
    /// <summary>How far into its animation an attack starts that follows a chained one, in seconds.</summary>
    private const double FollowingAttackOffsetSeconds = 0.2;

    /// <summary>Slack of the comparisons between times, far below a time unit: sums of authored seconds are not exact.</summary>
    internal const double TimeSlack = 1e-6;

    /// <summary>What an attack is measured by while none runs, or when the item does not have it.</summary>
    private static readonly MeleeAttackDefinition s_unset = new("", "", MeleeAttackDefaults.Damage, MeleeAttackDefaults.DamageRadius,
        MeleeAttackDefaults.StaminaCost, MeleeAttackDefaults.WindUpSeconds, MeleeAttackDefaults.DamageSeconds, MeleeAttackDefaults.RecoverySeconds,
        CanCombo: false, MeleeAttackDefaults.MinimumDelaySeconds, MeleeAttackDefaults.MaximumDelaySeconds, MeleeAttackDefaults.SpeedScale,
        MeleeAttackDefaults.MinimumPitch, MeleeAttackDefaults.MaximumPitch, []);

    /// <summary>A melee item that has not attacked yet.</summary>
    public static MeleeSwing Resting { get; } = new() { Phase = MeleeAttackPhase.Idle };

    /// <summary>What the attack is doing.</summary>
    public MeleeAttackPhase Phase { get; private init; }

    /// <summary>Simulation time at the end of the tick the latest attack started on, in time units; 0 before any.</summary>
    public long StartedAt { get; private init; }

    /// <summary>How far into its animation that attack started, in time units.</summary>
    public int Offset { get; private init; }

    /// <summary>The tag of the latest attack, or null before any.</summary>
    public string? Attack { get; private init; }

    /// <summary>Whether a primary attack waits for the running one.</summary>
    public bool PrimaryBuffered { get; private init; }

    /// <summary>Whether a secondary attack waits for the running one.</summary>
    public bool SecondaryBuffered { get; private init; }

    /// <summary>Stamina of the attack that started with this tick, before the character's skills change it; 0 when none did.</summary>
    public double StaminaCost { get; init; }

    /// <summary>Whether the attack keeps the character from rolling, vaulting, interacting and changing its item.</summary>
    public bool BlocksActions => Phase is MeleeAttackPhase.WindUp or MeleeAttackPhase.Damage;

    /// <summary>Whether the attack keeps the character from sprinting: from its hit on, not while it winds up.</summary>
    public bool BlocksSprint => Phase is MeleeAttackPhase.Damage or MeleeAttackPhase.Recovery;

    /// <summary>One tick of the item in hand.</summary>
    /// <param name="input">What the item reads.</param>
    /// <param name="attacks">The item's attacks.</param>
    /// <returns>The state after the tick.</returns>
    public MeleeSwing Step(MeleeInput input, IReadOnlyList<MeleeAttackDefinition> attacks)
    {
        ArgumentNullException.ThrowIfNull(attacks);
        string? running = Phase is MeleeAttackPhase.Idle or MeleeAttackPhase.ChargeUp ? null : Attack;
        MeleeAttackDefinition attack = running is null ? s_unset : attacks.FirstOrDefault(candidate => candidate.Tag == running) ?? s_unset;
        double elapsed = Seconds(input.Time - StartedAt + Offset);
        MeleeSwing swing = this with { Phase = running is null ? Phase : Advance(Phase, elapsed, attack), StaminaCost = 0 };
        if (!input.Blocked && swing.Phase != MeleeAttackPhase.WindUp && (input.PrimaryPressed || input.SecondaryPressed))
        {
            swing = swing with { PrimaryBuffered = input.PrimaryPressed, SecondaryBuffered = !input.PrimaryPressed };
        }

        return (swing.PrimaryBuffered || swing.SecondaryBuffered) && (swing.Phase == MeleeAttackPhase.Idle || elapsed > NextFrom(attack) + TimeSlack)
            ? swing.Start(input, attack, elapsed)
            : swing;
    }

    /// <summary>The item after it has left the character's hand: its attack ends, a waiting one keeps waiting.</summary>
    /// <returns>The state.</returns>
    public MeleeSwing PutAway() => this with { Phase = MeleeAttackPhase.Idle, StartedAt = 0, StaminaCost = 0 };

    /// <summary>The item after something kept its holder from attacking at all: its attack ends, and a waiting one with it.</summary>
    /// <returns>The state.</returns>
    public MeleeSwing Interrupt() => Phase == MeleeAttackPhase.Idle && !PrimaryBuffered && !SecondaryBuffered
        ? this
        : PutAway() with { PrimaryBuffered = false, SecondaryBuffered = false };

    /// <summary>What the attack hits along on the tick that led to this state.</summary>
    /// <param name="time">Simulation time at the end of that tick, in time units.</param>
    /// <param name="attacks">The item's attacks.</param>
    /// <returns>The stroke, or null while the attack does not hit or when the item does not have it.</returns>
    public MeleeStroke? Stroke(long time, IReadOnlyList<MeleeAttackDefinition> attacks)
    {
        ArgumentNullException.ThrowIfNull(attacks);
        string? running = Attack;
        if (Phase != MeleeAttackPhase.Damage || attacks.FirstOrDefault(candidate => candidate.Tag == running) is not { SwingPositions.Count: > 0 } attack)
        {
            return null;
        }

        long elapsed = time - StartedAt + Offset;
        return new MeleeStroke(attack, StartedAt, Place(attack, elapsed - PawnBlackboard.TimePerTick), Place(attack, elapsed));
    }

    // Where the sphere that hits is some time units into an attack.
    private static Vector3D Place(MeleeAttackDefinition attack, long elapsed)
    {
        double place = Math.Round(Seconds(elapsed) * attack.SpeedScale * MeleeAttackDefaults.SwingPositionsPerSecond, MidpointRounding.AwayFromZero);
        return attack.SwingPositions[(int)Math.Clamp(place, 0, attack.SwingPositions.Count - 1)];
    }

    // The attack that waits starts. It costs what the attack it follows says, as the game looks the cost up before it changes
    // the attack.
    private MeleeSwing Start(MeleeInput input, MeleeAttackDefinition previous, double elapsed)
    {
        bool inTime = previous.CanCombo && elapsed >= NextFrom(previous) - TimeSlack && elapsed <= (previous.MaximumDelaySeconds / SafeSpeedScale(previous.SpeedScale)) + TimeSlack;
        bool chained = inTime && GameNames.MeleeAttackTags.IsFirst(Attack);
        return this with
        {
            Phase = MeleeAttackPhase.WindUp,
            Attack = GameNames.MeleeAttackTags.Select(SecondaryBuffered, input.Exhausted, chained),
            PrimaryBuffered = false,
            SecondaryBuffered = false,
            Offset = inTime && !chained ? checked((int)SimulationUnits.Units(FollowingAttackOffsetSeconds)) : 0,
            StartedAt = input.Time,
            StaminaCost = double.IsFinite(previous.StaminaCost) && previous.StaminaCost > 0 ? previous.StaminaCost : 0,
        };
    }

    /// <summary>The phase of a running attack after a tick: at most one further.</summary>
    /// <param name="phase">The phase before.</param>
    /// <param name="elapsed">Seconds since the attack started.</param>
    /// <param name="attack">The attack.</param>
    /// <returns>The phase.</returns>
    internal static MeleeAttackPhase Advance(MeleeAttackPhase phase, double elapsed, MeleeAttackDefinition attack)
    {
        double end = attack.WindUpSeconds
            + (phase >= MeleeAttackPhase.Damage ? attack.DamageSeconds : 0)
            + (phase >= MeleeAttackPhase.Recovery ? attack.RecoverySeconds : 0);
        return elapsed >= (end / SafeSpeedScale(attack.SpeedScale)) - TimeSlack ? phase + 1 : phase;
    }

    /// <summary>Seconds after which the next attack can start; one that cannot be chained to has to end first.</summary>
    /// <param name="attack">The attack.</param>
    /// <returns>The seconds.</returns>
    internal static double NextFrom(MeleeAttackDefinition attack) =>
        (attack.CanCombo ? attack.MinimumDelaySeconds : attack.WindUpSeconds + attack.DamageSeconds + attack.RecoverySeconds) / SafeSpeedScale(attack.SpeedScale);

    internal static double SafeSpeedScale(double speedScale) => double.IsFinite(speedScale) && speedScale > 0 ? speedScale : MeleeAttackDefaults.SpeedScale;

    /// <summary>Time units as seconds, not rounded.</summary>
    /// <param name="units">The time units.</param>
    /// <returns>The seconds.</returns>
    internal static double Seconds(long units) => units * PawnBlackboard.TickSeconds / PawnBlackboard.TimePerTick;
}
