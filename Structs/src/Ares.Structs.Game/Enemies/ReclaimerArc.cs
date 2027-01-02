using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What the Reclaimer is: an unarmed, flat ferry on three thrusters that lands beside wrecks, docks at the Frigate and carries
/// up there whoever stands on it.
/// </summary>
public static class ReclaimerArc
{
    /// <summary>Slot of what it is up to with the ship (<see cref="ArcDockingStatus"/>).</summary>
    public const int DockingSlot = 6;

    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>).</summary>
    public const int AnimationsSlot = 8;

    /// <summary>Capability id of its take-off in a hurry.</summary>
    public const byte EmergencyTakeoffCapabilityId = 1;

    /// <summary>Capability id of its call to the ARCs around it.</summary>
    public const byte AlertCapabilityId = 2;

    /// <summary>Capability id of its take-off.</summary>
    public const byte TakeoffCapabilityId = 3;

    /// <summary>Capability id of its landing.</summary>
    public const byte LandCapabilityId = 4;

    /// <summary>Capability id of its docking.</summary>
    public const byte DockCapabilityId = 5;

    // Both take-offs have the same state machine.
    private static readonly AbilityStates s_takeoffStates = AbilityStates.Of(10, windUp: 34, ready: 4, active: 18, success: 2, failure: 21, ending: 32, windDown: 19, end: 28) with
    {
        EndingFailed = new CapabilityStatePath([10, 5]),
        WindDownFailed = new CapabilityStatePath([10, 12]),
    };

    private static readonly AbilityStates s_alertStates = AbilityStates.Of(5, windUp: 21, ready: 23, active: 10, success: 36, failure: 17, ending: 27, windDown: 7, end: 12) with
    {
        EndingFailed = new CapabilityStatePath([5, 28]),
        WindDownFailed = new CapabilityStatePath([5, 32]),
    };

    private static readonly AbilityStates s_landStates = AbilityStates.Of(4, windUp: 23, ready: 2, active: 27, success: 12, failure: 8, ending: 32, windDown: 24, end: 6) with
    {
        EndingFailed = new CapabilityStatePath([4, 17]),
        WindDownFailed = new CapabilityStatePath([4, 3]),
    };

    private static readonly AbilityStates s_dockStates = AbilityStates.Of(23, windUp: 11, ready: 21, active: 31, success: 9, failure: 13, ending: 15, windDown: 3, end: 0) with
    {
        EndingFailed = new CapabilityStatePath([23, 2]),
        WindDownFailed = new CapabilityStatePath([23, 7]),
    };

    /// <summary>The Reclaimer. The numbers of its states and the places of its variables follow from how its class is built.</summary>
    public static ArcClass Class { get; } = new(
        "reclaimer",
        new ArchetypeClass("/Game/Pioneer/Enemies/Courier/C_Courier.C_Courier_C", "/Game/Pioneer/Enemies/Courier/C_Courier.Default__C_Courier_C"),
        "DA_EnemyType_Courier",
        new ArcBlackboard(14, 20, 7, 4, -1, 0, 2, 1, 3,
        [
            new PendulumVariable(0, 0, 8, ArcDamageTable.DescriptorId, []),
            new PendulumVariable(1, 8, 5, ArcTurretAim.DescriptorId, []),
            new PendulumVariable(2, 13, 4, ArcDebrisList.DescriptorId, []),
            new PendulumVariable(3, 17, 1, 29, []),
            new PendulumVariable(4, 18, 1, ArcAiState.DescriptorId, []),
            new PendulumVariable(5, 19, 1, 25, []),
            new PendulumVariable(DockingSlot, 20, 1, ArcDockingStatus.DescriptorId, []),
            new PendulumVariable(7, 21, 1, ArcFloatTransform.DescriptorId, []),
            new PendulumVariable(AnimationsSlot, 22, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(1).Values()),
        ]),
        ArcAttributeSets.OnePartSet,
        60000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal))
    {
        Docking = new ArcDockingClass(DockingSlot)
        {
            Takeoff = new ArcAbility(TakeoffCapabilityId, s_takeoffStates),
            EmergencyTakeoff = new ArcAbility(EmergencyTakeoffCapabilityId, s_takeoffStates),
            Alert = new ArcAbility(AlertCapabilityId, s_alertStates),
            Land = new ArcAbility(LandCapabilityId, s_landStates),
            Dock = new ArcAbility(DockCapabilityId, s_dockStates),
        },
        Animations = new ArcAnimationSet(AnimationsSlot, 1, []) { Breached = 0 },
        ShieldsByItself = true,

        // It is twice as wide as it is high, so it falls as a ball of its height.
        WreckBody = new ArcPieceBody(default, Quaternion.Identity, new Vector3D(10.8, 0, 50.3), 102.1),
    };
}
