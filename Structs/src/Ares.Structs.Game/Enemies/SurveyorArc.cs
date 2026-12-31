using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What the Surveyor is: a big armored ball that rolls from place to place, opens one of its three sides there to scan, and
/// rams whoever disturbs it.
/// </summary>
public static class SurveyorArc
{
    /// <summary>The frame part, which holds the Surveyor's life and is searched on its wreck like its armor.</summary>
    public const int FramePartId = 13;

    /// <summary>The axis the ball rolls around, whose <see cref="ArcPartFacing"/> tells where the Surveyor faces.</summary>
    public const int CenterAxisPartId = 14;

    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>), by the indexes below.</summary>
    public const int AnimationsSlot = 6;

    /// <summary>Slot of its transform (<see cref="ArcGroundTransform"/>).</summary>
    public const int TransformSlot = 7;

    /// <summary>The animation that opens the side whose top is the ball's own; played backward, it closes it, like the next two.</summary>
    public const int FirstSideAnimation = 0;

    /// <summary>The animation that opens the side a third of a turn from the first.</summary>
    public const int SecondSideAnimation = 1;

    /// <summary>The animation that opens the side a third of a turn from the first the other way.</summary>
    public const int ThirdSideAnimation = 2;

    /// <summary>The animation of a Surveyor that has noticed something. It stays played when the Surveyor calms down.</summary>
    public const int AlertedAnimation = 4;

    /// <summary>How many animations it has.</summary>
    public const int AnimationCount = 8;

    // The first part of its outer armor and of the armor below it: three parts on its left, then three on its right.
    private const int FirstOuterArmor = 1;
    private const int FirstInnerArmor = 7;

    // Both layers of its armor, each part of which is searched on its own, on the wreck or where it fell.
    private static readonly int[] s_armorParts = [.. Enumerable.Range(FirstOuterArmor, 12)];

    // Sine and cosine of half a third of a turn.
    private const double Sin60 = 0.866025;
    private const double Cos60 = 0.5;

    /// <summary>
    /// The Surveyor. It has more parts than the damage table of a small ARC holds, so its table is the larger one and its
    /// parts fill a second part set. It has no <see cref="ArcBlackboard.CombatRecordSlot"/> (-1), like the Pop.
    /// </summary>
    public static ArcClass Class { get; } = new(
        "surveyor",
        new ArchetypeClass(
            "/Game/Pioneer/Enemies/RollBot/Rollbot_Normal_Version/C_RollBot_01_Blockout_Normal.C_RollBot_01_Blockout_Normal_C",
            "/Game/Pioneer/Enemies/RollBot/Rollbot_Normal_Version/C_RollBot_01_Blockout_Normal.Default__C_RollBot_01_Blockout_Normal_C"),
        "DA_EnemyType_RollBot",
        new ArcBlackboard(14, 20, TransformSlot, 4, -1, 0, 2, 1, 0,
        [
            new PendulumVariable(0, 0, 16, ArcDamageTable.LargeDescriptorId, []),
            new PendulumVariable(1, 16, 5, ArcTurretAim.DescriptorId, []),
            new PendulumVariable(2, 21, 4, ArcDebrisList.DescriptorId, []),
            new PendulumVariable(3, 25, 1, 31, []),
            new PendulumVariable(4, 26, 1, ArcAiState.DescriptorId, []),
            new PendulumVariable(5, 27, 1, 25, []),
            new PendulumVariable(AnimationsSlot, 28, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(AnimationCount).Values()),
            new PendulumVariable(TransformSlot, 29, 1, ArcGroundTransform.DescriptorId, []),
        ]),
        ArcAttributeSets.TwoPartSets,
        50000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal))
    {
        TurretAimKind = 0,
        GroundAgent = GroundAgents.Small,
        SearchedPart = (Arcs.FramePartKind, FramePartId),
        OtherSearchedParts = s_armorParts,
        OtherSearchedKinds = s_armorParts.ToDictionary(part => part, _ => "Armor"),
        Pieces = [.. Armor(FirstOuterArmor, new Vector3D(0.2, 30.2, -42.5), 32), .. Armor(FirstInnerArmor, new Vector3D(0.2, 28.8, -40.6), 30)],
        Animations = new ArcAnimationSet(AnimationsSlot, AnimationCount, [new ArcAlertnessAnimation(AlertedAnimation, ArcAiState.Alert, ArcAiState.Idle)])
        {
            Sides =
            [
                new ArcSide(new Vector3D(0, 0, 1), FirstSideAnimation),
                new ArcSide(new Vector3D(Sin60, 0, -Cos60), SecondSideAnimation),
                new ArcSide(new Vector3D(-Sin60, 0, -Cos60), ThirdSideAnimation),
            ],
        },
        FacingPartId = CenterAxisPartId,
        Ram = new ArcAbility(0, new AbilityStates(
            WindUp: new CapabilityStatePath([20, 13]),
            Ready: new CapabilityStatePath([20, 5]),
            Active: new CapabilityStatePath([20, 6]),
            Success: new CapabilityStatePath([20, 23]),
            Failure: new CapabilityStatePath([20, 28]),
            Ending: new CapabilityStatePath([20, 27]),
            EndingFailed: new CapabilityStatePath([20, 34]),
            WindDown: new CapabilityStatePath([20, 4]),
            WindDownFailed: new CapabilityStatePath([20, 21]),
            Idle: new CapabilityStatePath([20, 36]))),
    };

    // One layer of its armor, whose six parts all sit in the middle of the ball and are turned around its axis by a third of a
    // turn each. It stays on the wreck unless it was broken off before.
    private static IEnumerable<ArcPiece> Armor(int first, Vector3D rightCenter, double radius)
    {
        Quaternion[] turned = [new(0, -Sin60, 0, Cos60), Quaternion.Identity, new(0, Sin60, 0, Cos60)];
        Vector3D[] centers = [rightCenter with { Y = -rightCenter.Y }, rightCenter];
        return centers.SelectMany(_ => turned, (center, turn) => new ArcPieceBody(default, turn, center, radius))
            .Select((body, index) => new ArcPiece(first + index, body) { WithWreck = false });
    }
}
