using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What the Spotter is: a small unarmed flying drone that comes with a bigger ARC, scans the ground around it, and keeps
/// telling the ARCs around it where the players are.
/// </summary>
public static class SpotterArc
{
    /// <summary>The frame part, which holds the Spotter's life.</summary>
    public const int FramePartId = 0;

    /// <summary>The head part. It cannot tell others about its target without it.</summary>
    public const int HeadPartId = 1;

    /// <summary>The part its scanner turns on.</summary>
    public const int ScannerPartId = 3;

    /// <summary>Capability id of its scanner.</summary>
    public const byte ScannerCapabilityId = 0;

    /// <summary>Capability id of its alert.</summary>
    public const byte AlertCapabilityId = 1;

    /// <summary>
    /// The Spotter. The last variable of its blackboard (<see cref="ArcExplosions"/>) stays at its default: like the
    /// Snitch it does not explode, neither by itself nor when it is shot down. Its class does hold an explosion for a broken
    /// frame, with everything that could set it off switched off.
    /// </summary>
    public static ArcClass Class { get; } = new(
        "spotter",
        new ArchetypeClass("/Game/Pioneer/Enemies/Pinger/C_Pinger.C_Pinger_C", "/Game/Pioneer/Enemies/Pinger/C_Pinger.Default__C_Pinger_C"),
        "DA_EnemyType_Pinger",
        new ArcBlackboard(14, 20, 6, 4, 7, 0, 2, 1, 8,
        [
            new PendulumVariable(0, 0, 8, ArcDamageTable.DescriptorId, []),
            new PendulumVariable(1, 8, 5, ArcTurretAim.DescriptorId, []),
            new PendulumVariable(2, 13, 4, ArcDebrisList.DescriptorId, []),
            new PendulumVariable(3, 17, 1, 29, []),
            new PendulumVariable(4, 18, 1, ArcAiState.DescriptorId, []),
            new PendulumVariable(5, 19, 1, 25, []),
            new PendulumVariable(6, 20, 1, ArcTransform.DescriptorId, []),
            new PendulumVariable(7, 21, 1, ArcCombatRecord.DescriptorId, []),
            new PendulumVariable(8, 22, 1, ArcExplosions.DescriptorId, []),
        ]),
        ArcAttributeSets.OnePartSet,
        30000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal))
    {
        TurretAimKind = 2,
        Signals = new ArcSignals(ScannerPartId, ScannerCapabilityId,
            Alert: new ArcSignalAbility(AlertCapabilityId, HeadPartId,
                WindUp: new CapabilityStatePath([10, 29]),
                AfterWindUp:
                [
                    new CapabilityStatePath([10, 16]),
                    new CapabilityStatePath([10, 32]),
                    new CapabilityStatePath([10, 3]),
                    new CapabilityStatePath([10, 19]),
                    new CapabilityStatePath([10, 14]),
                ],
                Idle: new CapabilityStatePath([10, 23])),
            Call: null),
    };
}
