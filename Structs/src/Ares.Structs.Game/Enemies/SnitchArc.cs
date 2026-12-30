using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What the Snitch is: an unarmed flying drone with six thrusters that scans the ground, alerts the ARCs around it and
/// calls in others.
/// </summary>
public static class SnitchArc
{
    /// <summary>The frame part, which holds the Snitch's life. It cannot call others in without it.</summary>
    public const int FramePartId = 0;

    /// <summary>The head part. It cannot alert the ARCs around it without it.</summary>
    public const int HeadPartId = 1;

    /// <summary>The part its scanner turns on, the only one in its turret aim (<see cref="ArcTurretAim"/>).</summary>
    public const int ScannerPartId = 9;

    /// <summary>
    /// The Snitch. The last variable of its blackboard (<see cref="ArcExplosions"/>) stays at its default: it does not
    /// explode by itself.
    /// </summary>
    public static ArcClass Class { get; } = new(
        "snitch",
        new ArchetypeClass(
            "/Game/Pioneer/Enemies/SnitchBot/Snitch_02/C_SnitchBot_01.C_SnitchBot_01_C",
            "/Game/Pioneer/Enemies/SnitchBot/Snitch_02/C_SnitchBot_01.Default__C_SnitchBot_01_C"),
        "DA_EnemyType_SnitchDrone",
        new ArcBlackboard(14, 20, 6, 4, 7, 0, 2, 1, 6,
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
        60000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal))
    {
        TurretAimKind = 2,
        Signals = new ArcSignals(ScannerPartId, SnitchScanner.CapabilityId,
            Alert: new ArcSignalAbility(SnitchSignals.AlertCapabilityId, HeadPartId, SnitchSignals.Windup, SnitchSignals.AfterWindup, SnitchSignals.Idle),
            Call: new ArcSignalAbility(SnitchSignals.CallCapabilityId, FramePartId, SnitchSignals.Windup, SnitchSignals.AfterWindup, SnitchSignals.Idle)),

        // Its left, right and rear subframes, each with the two thrusters of its side.
        ChainedParts = new Dictionary<int, IReadOnlyList<int>>
        {
            [6] = [10, 15],
            [7] = [12, 14],
            [8] = [11, 13],
        },
    };
}

/// <summary>The Snitch's scanner, which the Spotter has too: a capability that runs from its spawn on, one state for each alertness.</summary>
public static class SnitchScanner
{
    /// <summary>The Snitch's capability id for it.</summary>
    public const byte CapabilityId = 1;

    /// <summary>Its state while the Snitch is idle.</summary>
    public static CapabilityStatePath Idle { get; } = new([8]);

    /// <summary>Its state while the Snitch is alert.</summary>
    public static CapabilityStatePath Alert { get; } = new([4]);

    /// <summary>Its state while the Snitch is in combat.</summary>
    public static CapabilityStatePath Combat { get; } = new([7]);
}

/// <summary>The Snitch's two signals, which run the same state machine: the alert to the ARCs around it and the call that brings others in.</summary>
public static class SnitchSignals
{
    /// <summary>Capability id of the call that brings other ARCs in.</summary>
    public const byte CallCapabilityId = 0;

    /// <summary>Capability id of the alert to the ARCs around it.</summary>
    public const byte AlertCapabilityId = 2;

    /// <summary>The state it winds up in.</summary>
    public static CapabilityStatePath Windup { get; } = new([18, 30]);

    /// <summary>The states it goes through once wound up, one after the other; it winds down in the last.</summary>
    public static IReadOnlyList<CapabilityStatePath> AfterWindup { get; } =
    [
        new([18, 0]),
        new([18, 4]),
        new([18, 7]),
        new([18, 20]),
        new([18, 8]),
    ];

    /// <summary>The state it rests in between two runs.</summary>
    public static CapabilityStatePath Idle { get; } = new([18, 28]);
}
