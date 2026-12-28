using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>What the Tick is: a small crawler that waits on a ceiling, jumps at its target and holds on to it.</summary>
public static class TickArc
{
    /// <summary>Its only part, which holds its life and is searched on its wreck.</summary>
    public const int FramePartId = 0;

    /// <summary>Slot of its explosions (<see cref="ArcExplosions"/>). A Tick has none.</summary>
    public const int ExplosionsSlot = 6;

    /// <summary>Slot of its transform (<see cref="ArcSurfaceTransform"/>).</summary>
    public const int TransformSlot = 7;

    /// <summary>The Tick. It has no <see cref="ArcBlackboard.CombatRecordSlot"/> (-1), like the Pop.</summary>
    public static ArcClass Class { get; } = new(
        "tick",
        new ArchetypeClass("/Game/Pioneer/Enemies/Tick/C_TickBot.C_TickBot_C", "/Game/Pioneer/Enemies/Tick/C_TickBot.Default__C_TickBot_C"),
        "DA_EnemyType_Tick",
        new ArcBlackboard(14, 20, TransformSlot, 4, -1, 0, 2, 1, 0,
        [
            new PendulumVariable(0, 0, 8, ArcDamageTable.DescriptorId, []),
            new PendulumVariable(1, 8, 5, ArcTurretAim.DescriptorId, []),
            new PendulumVariable(2, 13, 4, ArcDebrisList.DescriptorId, []),
            new PendulumVariable(3, 17, 1, 29, []),
            new PendulumVariable(4, 18, 1, ArcAiState.DescriptorId, []),
            new PendulumVariable(5, 19, 1, 25, []),
            new PendulumVariable(ExplosionsSlot, 20, 1, ArcExplosions.DescriptorId, []),
            new PendulumVariable(TransformSlot, 21, 1, ArcSurfaceTransform.DescriptorId, []),
        ]),
        ArcAttributeSets.OnePartSet,
        7500,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal))
    {
        TurretAimKind = 0,
        GroundAgent = GroundAgents.ExtraSmall,
        WreckBody = new ArcPieceBody(default, Quaternion.Identity, default, 20),
        Crawler = new ArcCrawler(
            Jump: new ArcAbility(0, JumpStates),
            Grab: new ArcAbility(1, new AbilityStates(
                WindUp: new CapabilityStatePath([20, 36]),
                Ready: new CapabilityStatePath([20, 22]),
                Active: new CapabilityStatePath([20, 24]),
                Success: new CapabilityStatePath([20, 11]),
                Failure: new CapabilityStatePath([20, 0]),
                Ending: new CapabilityStatePath([20, 14]),
                EndingFailed: new CapabilityStatePath([20, 18]),
                WindDown: new CapabilityStatePath([20, 3]),
                WindDownFailed: new CapabilityStatePath([20, 26]),
                Idle: new CapabilityStatePath([20, 8]))),
            Drop: new ArcAbility(3, JumpStates),
            Climb: new ArcAbility(5, JumpStates)),
    };

    // Its jump, its drop off a ceiling and its climb share the states of one machine.
    private static AbilityStates JumpStates => new(
        WindUp: new CapabilityStatePath([7, 32]),
        Ready: new CapabilityStatePath([7, 0]),
        Active: new CapabilityStatePath([7, 15]),
        Success: new CapabilityStatePath([7, 26]),
        Failure: new CapabilityStatePath([7, 3]),
        Ending: new CapabilityStatePath([7, 16]),
        EndingFailed: new CapabilityStatePath([7, 2]),
        WindDown: new CapabilityStatePath([7, 10]),
        WindDownFailed: new CapabilityStatePath([7, 4]),
        Idle: new CapabilityStatePath([7, 29]));
}
