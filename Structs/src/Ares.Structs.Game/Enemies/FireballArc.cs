using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>What the Fireball is: an armored ball that rolls up to its target, opens and burns it.</summary>
public static class FireballArc
{
    /// <summary>The part the others hang from, which its wreck's piece names (<see cref="ArcDebrisEntry.OfPart"/>).</summary>
    public const int RootPartId = 0;

    /// <summary>The frame part, which holds the Fireball's life and is searched on its wreck.</summary>
    public const int FramePartId = 3;

    /// <summary>The axis the ball rolls around, whose <see cref="ArcPartFacing"/> tells where the Fireball faces.</summary>
    public const int CenterAxisPartId = 4;

    /// <summary>The left arm, half of its flamethrower.</summary>
    public const int LeftArmPartId = 5;

    /// <summary>The right arm, the other half.</summary>
    public const int RightArmPartId = 7;

    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>), by the indexes below.</summary>
    public const int AnimationsSlot = 7;

    /// <summary>The animation that brings out its flamethrower; played backward, it puts it away.</summary>
    public const int WeaponsAnimation = 2;

    /// <summary>The animation that closes the ball; played backward, it opens it again.</summary>
    public const int FoldAnimation = 3;

    /// <summary>The animation of a Fireball that has noticed something. It stays played when the Fireball calms down.</summary>
    public const int AlertedAnimation = 4;

    /// <summary>How many animations it has.</summary>
    public const int AnimationCount = 7;

    /// <summary>How long it stays closed after it was alerted, in seconds, as seen on one Fireball.</summary>
    private const double FoldedSeconds = 2;

    /// <summary>The Fireball. It has no <see cref="ArcBlackboard.CombatRecordSlot"/> (-1), like the Pop.</summary>
    public static ArcClass Class { get; } = new(
        "fireball",
        new ArchetypeClass(
            "/Game/Pioneer/Enemies/FireBall/C_RollBot_Flamethrower.C_RollBot_Flamethrower_C",
            "/Game/Pioneer/Enemies/FireBall/C_RollBot_Flamethrower.Default__C_RollBot_Flamethrower_C"),
        "DA_EnemyType_RollBot_Flamethrower",
        new ArcBlackboard(14, 20, 6, 4, -1, 0, 2, 1, 0,
        [
            new PendulumVariable(0, 0, 8, ArcDamageTable.DescriptorId, []),
            new PendulumVariable(1, 8, 5, ArcTurretAim.DescriptorId, []),
            new PendulumVariable(2, 13, 4, ArcDebrisList.DescriptorId, []),
            new PendulumVariable(3, 17, 1, 29, []),
            new PendulumVariable(4, 18, 1, ArcAiState.DescriptorId, []),
            new PendulumVariable(5, 19, 1, 25, []),
            new PendulumVariable(6, 20, 1, ArcGroundTransform.DescriptorId, []),
            new PendulumVariable(AnimationsSlot, 21, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(AnimationCount).Values()),
        ]),
        ArcAttributeSets.OnePartSet,
        10000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal))
    {
        TurretAimKind = 0,
        GroundAgent = GroundAgents.ExtraSmall,
        WreckPartId = RootPartId,
        SearchedPart = (Arcs.FramePartKind, FramePartId),
        Pieces =
        [
            // The axis falls through the ground, the arms onto it.
            new ArcPiece(CenterAxisPartId, new ArcPieceBody(default, Quaternion.Identity, default, 0)) { Held = Hold(3) },
            new ArcPiece(LeftArmPartId, Arm(-1, new Quaternion(0, 0.2164, 0, -0.9763))) { Held = Hold(1) },
            new ArcPiece(RightArmPartId, Arm(1, new Quaternion(0, -0.9763, 0, -0.2164))) { Held = Hold(2) },
        ],
        Animations = new ArcAnimationSet(AnimationsSlot, AnimationCount, [new ArcAlertnessAnimation(AlertedAnimation, ArcAiState.Alert, ArcAiState.Idle)])
        {
            Fold = FoldAnimation,
            FoldedSeconds = FoldedSeconds,
            Opening = new ArcOpening(UprightAhead: 0, UprightBehind: 6, InvertedAhead: 1, InvertedBehind: 5, Weapons: WeaponsAnimation),
        },
        FacingPartId = CenterAxisPartId,
        Flamethrower = new ArcFlamethrower(
            "/Game/Pioneer/Enemies/FireBall/Capabilities/GA_Rollbot_Flamethrower.GA_Rollbot_Flamethrower_C",
            "/Game/Pioneer/Enemies/FireBall/Capabilities/CSM_RollBotFlamethrower.CSM_RollBotFlamethrower_C",
            [
                // It throws one flame, which burns in the pattern's end.
                new FlamePatternStates(null, new TurretStates(
                    Windup: new CapabilityStatePath([10, 32]),
                    Ready: new CapabilityStatePath([10, 19]),
                    Shot: new CapabilityStatePath([10, 34]),
                    Wait: new CapabilityStatePath([10, 26]),
                    PatternEnd: new CapabilityStatePath([10, 1]),
                    Cooldown: new CapabilityStatePath([10, 4]),
                    Idle: new CapabilityStatePath([10, 16]),
                    Interrupted: new CapabilityStatePath([10, 21])))
                {
                    EndInterrupted = new CapabilityStatePath([10, 21]),
                },
            ])
        {
            AimsItsParts = false,
        },
    };

    // The arm on its left (-1) or right (1) side.
    private static ArcPieceBody Arm(int side, Quaternion rotation) => new(new Vector3D(0, side * 32.2, 0), rotation, new Vector3D(0, side * -16.7, 0), 14.9);

    // What sits on one of its parts: armor, ears and scanners.
    private static ArcPieceHold Hold(int parts) => new(parts, 0.5, 0.2, 3.3);
}
