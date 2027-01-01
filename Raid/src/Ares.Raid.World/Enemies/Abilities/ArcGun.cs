using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// An ARC's gun, mortar or launcher: it fires patterns at its target while the ARC is in combat (<see cref="ArcFireControl"/>).
/// What it fires flies on without it.
/// </summary>
/// <param name="control">What starts and stops its patterns.</param>
/// <param name="ground">What moves an ARC that does not fly; null for one that does.</param>
internal sealed class ArcGun(ArcFireControl control, ArcGround? ground) : IArcWeaponAbility, IArcAttack
{
    /// <summary>What starts and stops its patterns.</summary>
    public ArcFireControl Control => control;

    /// <summary>Whether a pattern runs, from its wind-up until it has cooled down.</summary>
    public bool Fires => control.Phase != ArcFirePhase.Idle;

    /// <inheritdoc/>
    public int CapabilityId => control.Weapon.CapabilityId;

    /// <inheritdoc/>
    public ArcWeaponStage Stage => control.Phase switch
    {
        ArcFirePhase.WindingUp => ArcWeaponStage.WindingUp,
        ArcFirePhase.Firing or ArcFirePhase.PatternEnded => ArcWeaponStage.Firing,
        ArcFirePhase.CoolingDown or ArcFirePhase.WindingDown => ArcWeaponStage.CoolingDown,
        _ => ArcWeaponStage.Idle,
    };

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Gun;

    /// <inheritdoc/>
    public bool Idle => control is { Phase: ArcFirePhase.Idle, ForcePending: false, Hold: null };

    /// <summary>
    /// Whether the ARC keeps its place for it: while it fires, but one that fires on the move only while it cools down, and one
    /// that lobs its shells on the move not at all; and while it stays to fire again (<see cref="ArcFireControl.HoldsPosition"/>).
    /// </summary>
    public bool HoldsStill => control.HoldsPosition
        || (Fires && (ground is not { FiresOnTheMove: true } || control is { Phase: ArcFirePhase.CoolingDown, Weapon: { Mortar.Lob: null } or { Mortar: null, Missile: null or { Homing: null } } }));

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <inheritdoc/>
    public ArcAttackState? StateOf(int capabilityId, IReadOnlyList<double> health) => capabilityId != CapabilityId ? null : control.Phase switch
    {
        ArcFirePhase.Idle => IntactPart(control.Weapon, health) is null ? ArcAttackState.Unusable : ArcAttackState.Ready,
        ArcFirePhase.CoolingDown or ArcFirePhase.WindingDown => ArcAttackState.Cools,
        _ => ArcAttackState.Runs,
    };

    /// <summary>The first unbroken part of a weapon.</summary>
    /// <param name="weapon">The weapon.</param>
    /// <param name="health">The health of the ARC's parts.</param>
    /// <returns>The part; null when too few are left for the weapon to fire.</returns>
    public static int? IntactPart(ArcWeapon weapon, IReadOnlyList<double> health) =>
        ArcCapabilityRules.Works(weapon.PartIds, weapon.RequiredIntactness, health) ? weapon.PartIds.First(part => health[part] > 0) : null;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        ArcGunner gunner = new(control, ground, arc, situation, world);
        if (control.Update(now, gunner.Aimed(), gunner) is { } summary)
        {
            world.LogPattern(arc, summary);
        }

        if (ground is not null && control.Weapon.Mortar is not null)
        {
            // Its shell leaves ahead of a target that moves, not toward it.
            ground.Aim = control.Aims ? gunner.Wanted(control.Target) : null;
        }

        if (control is not { Phase: ArcFirePhase.Idle, ForcePending: false, Hold: { } hold })
        {
            return;
        }

        control.Hold = null;
        world.GiveBack(arc, hold.Hold, hold.Previous);
    }

    /// <inheritdoc/>
    public void Abandon(double now, WorldArc arc, IArcSurroundings world) => control.Abandon();
}
