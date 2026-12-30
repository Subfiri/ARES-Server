using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>What a gun's bash reads on a tick, after the gun's own update.</summary>
/// <param name="Time">Simulation time at the end of the tick, in time units.</param>
/// <param name="Pressed">Whether the control of the bash went down with the tick.</param>
/// <param name="Blocked">Whether the character cannot attack now, or the gun fires or charges.</param>
/// <param name="Aim">Which way a bash goes now, a unit vector; null while the client says none.</param>
public readonly record struct BashInput(long Time, bool Pressed, bool Blocked, Vector3D? Aim);

/// <summary>One tick on which a gun's bash can hit.</summary>
/// <param name="Attack">The gun's bash.</param>
/// <param name="Direction">Which way it goes, a unit vector.</param>
public readonly record struct BashStroke(MeleeAttackDefinition Attack, Vector3D Direction);

/// <summary>
/// The bash of a gun in hand, which a skill allows (<c>UPendulumWeaponNodeData.UpdateMeleeBash</c>) and the client simulates
/// by the same rules. It winds up, hits the first thing in its way for a moment, and the gun is brought back; the next one
/// starts after all of that.
/// </summary>
public readonly record struct WeaponBash
{
    /// <summary>A gun that has not bashed yet.</summary>
    public static WeaponBash Resting { get; } = new() { Phase = MeleeAttackPhase.Idle, StartedAt = WeaponBashProtocol.NoTime, HitAt = WeaponBashProtocol.NoTime };

    /// <summary>What the bash is doing.</summary>
    public MeleeAttackPhase Phase { get; private init; }

    /// <summary>Simulation time at the end of the tick the latest bash started on; <see cref="WeaponBashProtocol.NoTime"/> before any.</summary>
    public long StartedAt { get; private init; }

    /// <summary>Simulation time at the end of the tick a bash last hit something on; <see cref="WeaponBashProtocol.NoTime"/> before any.</summary>
    public long HitAt { get; private init; }

    /// <summary>Which way it goes, a unit vector: it follows the aim but while it hits. Null before any.</summary>
    public Vector3D? Direction { get; private init; }

    /// <summary>Whether a bash could start on this tick.</summary>
    public bool Available { get; private init; }

    /// <summary>Stamina of the bash that started with this tick, before the flow meter scales it; 0 when none did.</summary>
    public double StaminaCost { get; private init; }

    /// <summary>Whether a bash runs.</summary>
    public bool Running => Phase != MeleeAttackPhase.Idle;

    /// <summary>Whether the bash keeps the character from sprinting: from its hit on, not while it winds up.</summary>
    public bool BlocksSprint => Phase is MeleeAttackPhase.Damage or MeleeAttackPhase.Recovery;

    /// <summary>One tick of the gun in hand.</summary>
    /// <param name="input">What the bash reads.</param>
    /// <param name="attack">The gun's bash.</param>
    /// <returns>The state after the tick.</returns>
    public WeaponBash Step(BashInput input, MeleeAttackDefinition attack)
    {
        ArgumentNullException.ThrowIfNull(attack);
        bool available = !Running && !input.Blocked
            && (StartedAt < 0 || MeleeSwing.Seconds(input.Time - StartedAt) >= MeleeSwing.NextFrom(attack) - MeleeSwing.TimeSlack);
        WeaponBash bash = this with { Available = available, StaminaCost = 0 };
        if (available && input.Pressed)
        {
            double stamina = double.IsFinite(attack.StaminaCost) && attack.StaminaCost > 0 ? attack.StaminaCost : 0;
            bash = bash with { Phase = MeleeAttackPhase.WindUp, StartedAt = input.Time, StaminaCost = stamina };
        }

        if (!bash.Running)
        {
            return bash;
        }

        bash = bash with { Phase = MeleeSwing.Advance(bash.Phase, MeleeSwing.Seconds(input.Time - bash.StartedAt), attack) };
        return bash.Phase is MeleeAttackPhase.WindUp or MeleeAttackPhase.Recovery ? bash with { Direction = input.Aim ?? bash.Direction } : bash;
    }

    /// <summary>The gun after it has left the character's hand: its bash ends.</summary>
    /// <returns>The state.</returns>
    public WeaponBash PutAway() => this with { Phase = MeleeAttackPhase.Idle, StartedAt = WeaponBashProtocol.NoTime, Available = false, StaminaCost = 0 };

    /// <summary>The bash has hit something: it hits nothing else.</summary>
    /// <param name="time">Simulation time at the end of the tick, in time units.</param>
    /// <returns>The state.</returns>
    public WeaponBash Land(long time) => this with { HitAt = time };

    /// <summary>What the bash can hit on the tick that led to this state.</summary>
    /// <param name="attack">The gun's bash.</param>
    /// <returns>The stroke, or null while it does not hit or after it has.</returns>
    public BashStroke? Stroke(MeleeAttackDefinition attack) =>
        Phase == MeleeAttackPhase.Damage && HitAt < StartedAt && Direction is { } direction ? new BashStroke(attack, direction) : null;
}
