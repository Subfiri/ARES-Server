using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>What the Turret is: a gun that stands on a floor, a wall or a ceiling and fires long bursts.</summary>
public static class TurretArc
{
    /// <summary>The body part, its frame, which stands on the surface.</summary>
    public const int BodyPartId = 0;

    /// <summary>The head part, which turns on the body and carries the arm.</summary>
    public const int HeadPartId = 1;

    /// <summary>The arm part with the gun, which is searched on its wreck.</summary>
    public const int ArmPartId = 2;

    /// <summary>Kind of the arm part in the name of its search interaction (<see cref="Arcs.PartInteractionName"/>).</summary>
    public const string ArmPartKind = "Scavengeable Part";

    /// <summary>
    /// The Turret. It never moves, so it has no <see cref="ArcBlackboard.TransformSlot"/>, and no
    /// <see cref="ArcBlackboard.CombatRecordSlot"/> either (both -1): the last variable is its gun's dispersion.
    /// </summary>
    public static ArcClass Class { get; } = new(
        "turret",
        new ArchetypeClass(
            "/Game/Pioneer/Enemies/Turret/TurretEnemy/C_TurretEnemy.C_TurretEnemy_C",
            "/Game/Pioneer/Enemies/Turret/TurretEnemy/C_TurretEnemy.Default__C_TurretEnemy_C"),
        "DA_EnemyType_TurretEnemy",
        ArcBlackboard.Standing,
        ArcAttributeSets.OnePartSet,
        10000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal) { [TurretRifle.StateMachineClass] = TurretRifle.States })
    {
        // Without its arm it does not live on, and its arm does not stay on a head that broke off.
        ChainedParts = new Dictionary<int, IReadOnlyList<int>> { [HeadPartId] = [BodyPartId, ArmPartId], [ArmPartId] = [BodyPartId] },
        SearchedPart = (ArmPartKind, ArmPartId),
        WreckBody = new ArcPieceBody(new Vector3D(0, 0, 21), Quaternion.Identity, new Vector3D(1.6, 0, -3.5), 16),
        Pieces =
        [
            new ArcPiece(HeadPartId, null) { Carries = ArmPartId },
            new ArcPiece(ArmPartId, new ArcPieceBody(new Vector3D(16.6, -13.3, 81.2), Quaternion.Identity, new Vector3D(27.2, 16.2, 5.2), 18)),
        ],
    };
}

/// <summary>The Turret's rifle: its capability and its state machine.</summary>
public static class TurretRifle
{
    /// <summary>The rifle's capability id.</summary>
    public const byte CapabilityId = 0;

    /// <summary>Class path of its state machine.</summary>
    public const string StateMachineClass = "/Game/Pioneer/Enemies/Turret/TurretEnemy/Behavior/CSM_TurretEnemy_Rifle.CSM_TurretEnemy_Rifle_C";

    /// <summary>The states of its state machine, which goes from one burst straight into the next.</summary>
    public static TurretStates States { get; } = TurretStates.Looping(
        windup: new CapabilityStatePath([5, 18]),
        ready: new CapabilityStatePath([5, 20]),
        shot: new CapabilityStatePath([5, 16]),
        wait: new CapabilityStatePath([5, 8]),
        patternEnd: new CapabilityStatePath([5, 14]));
}
