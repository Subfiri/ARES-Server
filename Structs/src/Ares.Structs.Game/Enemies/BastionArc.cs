using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What the Bastion is: a heavy body on six legs of two parts each, whose head turns on it and carries a gatling gun.
/// </summary>
public static class BastionArc
{
    /// <summary>The body, which holds the Bastion's life.</summary>
    public const int FramePartId = 0;

    /// <summary>What the head turns on: it stays level while the body tilts. Clients are told nothing about it.</summary>
    public const int HeadPivotPartId = 1;

    /// <summary>The head, which is searched once the Bastion is dead.</summary>
    public const int HeadPartId = 2;

    /// <summary>Slot of its legs and head (<see cref="ArcPartPoses"/>).</summary>
    public const int PartPosesSlot = 2;

    /// <summary>Slot of its transform, laid out like the <see cref="LeaperArc"/>'s.</summary>
    public const int TransformSlot = 6;

    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>); it has <see cref="CoolDownAnimation"/> only.</summary>
    public const int AnimationsSlot = 7;

    /// <summary>The animation of its gun that plays while the gun cools down.</summary>
    public const int CoolDownAnimation = 0;

    /// <summary>Capability id with which it shakes players off its back.</summary>
    public const byte ThrowOffCapabilityId = 1;

    /// <summary>The Bastion. It has no debris list (-1): its parts are in the slot of its legs.</summary>
    public static ArcClass Class { get; } = new(
        "bastion",
        new ArchetypeClass("/Game/Pioneer/Enemies/Chonk/C_Chonk.C_Chonk_C", "/Game/Pioneer/Enemies/Chonk/C_Chonk.Default__C_Chonk_C"),
        "DA_EnemyType_Chonk",
        new ArcBlackboard(14, 20, TransformSlot, 4, -1, 0, -1, 1, 0,
        [
            new PendulumVariable(0, 0, 16, ArcDamageTable.LargeDescriptorId, []),
            new PendulumVariable(1, 16, 5, ArcTurretAim.DescriptorId, []),
            new PendulumVariable(PartPosesSlot, 21, 11, ArcPartPoses.DescriptorId, []),
            new PendulumVariable(3, 32, 1, 31, []),
            new PendulumVariable(4, 33, 1, ArcAiState.DescriptorId, []),
            new PendulumVariable(5, 34, 1, 25, []),
            new PendulumVariable(TransformSlot, 35, 1, LeaperArc.TransformDescriptorId, []),
            new PendulumVariable(AnimationsSlot, 36, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(1).Values()),
            new PendulumVariable(8, 37, 1, 33, []),
        ]),
        ArcAttributeSets.OnePartSet,
        30000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal) { [BastionGun.StateMachineClass] = BastionGun.States })
    {
        GroundAgent = GroundAgents.Large,
        PartPosesSlot = PartPosesSlot,
        HeadPartId = HeadPartId,
        TurretAimKind = 2,
        SearchedPart = ("Scavengeable Part", HeadPartId),
        OtherSearchedParts = [4, 5, 6, 7, 16, 17, 22, 23, 28, 29, 34, 35, 40, 41, 46, 47],
        ThrowOff = new ArcThrowOff(ThrowOffCapabilityId, HeadPivotPartId),

        // The armour plates on the left are those on the right turned over; the rear ones lean by 5 degrees.
        HeadPartTurns = new Dictionary<int, Quaternion>
        {
            [4] = new(0, -1, 0, 0),
            [5] = Quaternion.Identity,
            [6] = new(0, -0.999048, 0, 0.043619),
            [7] = new(0, 0.043619, 0, 0.999048),
        },

        // It plays back two seconds in, to be over when the gun has cooled down.
        Animations = new ArcAnimationSet(AnimationsSlot, 1, [])
        {
            OnWeapon = [new ArcWeaponAnimation(CoolDownAnimation, BastionGun.CapabilityId, ArcWeaponStage.CoolingDown) { BackAfterSeconds = 2 }],
        },

        // The weak point of its head takes what is behind it along, that of each leg the lower half of the leg.
        ChainedParts = new Dictionary<int, IReadOnlyList<int>> { [11] = [10], [21] = [17], [27] = [23], [33] = [29], [39] = [35], [45] = [41], [51] = [47] },
    };
}

/// <summary>The Bastion's gatling gun: its capability and its state machine.</summary>
public static class BastionGun
{
    /// <summary>The gun's capability id.</summary>
    public const byte CapabilityId = 0;

    /// <summary>The part with the gun, whose barrel the head carries.</summary>
    public const int PartId = 15;

    /// <summary>Class path of its state machine.</summary>
    public const string StateMachineClass = "/Game/Pioneer/Enemies/Chonk/Capabilities/CSM_Chonk_Gatlinger_Continuous.CSM_Chonk_Gatlinger_Continuous_C";

    /// <summary>
    /// The states of the turret it fires with, one of the three its state machine holds. A burst cut short stops at once.
    /// </summary>
    public static TurretStates States { get; } = new(
        Windup: new CapabilityStatePath([106, 24]),
        Ready: new CapabilityStatePath([106, 132]),
        Shot: new CapabilityStatePath([106, 78]),
        Wait: new CapabilityStatePath([106, 96]),
        PatternEnd: new CapabilityStatePath([106, 103]),
        Cooldown: new CapabilityStatePath([106, 54]),
        Idle: new CapabilityStatePath([106, 62]),
        Interrupted: new CapabilityStatePath([106, 54]))
    {
        StopsWhenCut = true,
    };
}
