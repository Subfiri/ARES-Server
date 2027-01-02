using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// What the Turbine is: a tower that floats slowly above the ground on one big thruster and lands on four legs, with four cores
/// on the spinner in its body. Its parts come in four sides, each a quarter turn on from the last.
/// </summary>
public static class TurbineArc
{
    /// <summary>The body itself.</summary>
    public const int FramePartId = 0;

    /// <summary>The spinner that carries the cores.</summary>
    public const int SpinnerPartId = 1;

    /// <summary>The fan under its head.</summary>
    public const int FanPartId = 10;

    /// <summary>The head, which fires its pods.</summary>
    public const int HeadPartId = 11;

    /// <summary>The thruster it floats on.</summary>
    public const int ThrusterPartId = 69;

    /// <summary>Slot of its animations (<see cref="ArcAnimations"/>).</summary>
    public const int AnimationsSlot = 7;

    /// <summary>How many animations it has.</summary>
    public const int AnimationCount = 8;

    /// <summary>Slot of the heat of its hull (<see cref="ArcHullHeat"/>).</summary>
    public const int HullSlot = 8;

    /// <summary>Slot of its landing legs (<see cref="ArcLandingGear"/>).</summary>
    public const int LandingGearSlot = 9;

    /// <summary>Slot of the parts that turn without end (<see cref="ArcSpins"/>): its spinner, then its fan.</summary>
    public const int SpinsSlot = 10;

    /// <summary>Capability id of the mines it lays.</summary>
    public const byte MinesCapabilityId = 0;

    /// <summary>Capability id of the pods that burst into seekers.</summary>
    public const byte StrikeCapabilityId = 1;

    /// <summary>Capability id of the shock it lets out while it stands.</summary>
    public const byte ThumpCapabilityId = 2;

    /// <summary>Capability id of its take-off.</summary>
    public const byte TakeoffCapabilityId = 3;

    /// <summary>Capability id of its take-off when it is attacked.</summary>
    public const byte EmergencyTakeoffCapabilityId = 4;

    /// <summary>Capability id of its call to the ARCs around it.</summary>
    public const byte AlertCapabilityId = 5;

    /// <summary>The kind of its plates as searched parts.</summary>
    public const string PlateKind = "Scavenge Armor";

    /// <summary>The kind of its head as a searched part.</summary>
    public const string HeadKind = "Scavengeable Head";

    /// <summary>The kind of its spinner as a searched part.</summary>
    public const string SpinnerKind = "Spinner";

    /// <summary>How many sides it has.</summary>
    public const int Sides = 4;

    // The first part of its first side and how many parts a side has: the sub frame, its plates and flap, and the leg below it.
    private const int FirstSidePart = 17;
    private const int PartsPerSide = 13;
    private const int UpperPlate = 1;
    private const int UpperLeg = 5;
    private const int LegPlate = 6;
    private const int LowerLeg = 9;

    private static readonly int[] s_plates = [.. Enumerable.Range(0, Sides).SelectMany(side => new[] { SidePart(side, UpperPlate), SidePart(side, LegPlate) })];

    /// <summary>The states of its mine layer, whose state machine is the game's plain one.</summary>
    private static readonly AbilityStates s_mineStates = new(
        WindUp: new CapabilityStatePath([3]),
        Ready: new CapabilityStatePath([13]),
        Active: new CapabilityStatePath([25]),
        Success: new CapabilityStatePath([31]),
        Failure: new CapabilityStatePath([14]),
        Ending: new CapabilityStatePath([15]),
        EndingFailed: new CapabilityStatePath([4]),
        WindDown: new CapabilityStatePath([12]),
        WindDownFailed: new CapabilityStatePath([1]),
        Idle: new CapabilityStatePath([29]));

    // The states of the capabilities it uses on the ground, which have the same state machine each.
    private static readonly AbilityStates s_groundStates = AbilityStates.Of(23, windUp: 11, ready: 21, active: 31, success: 9, failure: 13, ending: 15, windDown: 3, end: 0) with
    {
        EndingFailed = new CapabilityStatePath([23, 2]),
        WindDownFailed = new CapabilityStatePath([23, 7]),
    };

    private static readonly AbilityStates s_strikeStates = AbilityStates.Of(42, windUp: 24, ready: 12, active: 8, success: 9, failure: 70, ending: 75, windDown: 61, end: 62) with
    {
        EndingFailed = new CapabilityStatePath([42, 44]),
        WindDownFailed = new CapabilityStatePath([42, 26]),
    };

    /// <summary>
    /// The Turbine. The numbers of its states and the places of its variables follow from how its class is built; no other ARC
    /// has the last three variables.
    /// </summary>
    public static ArcClass Class { get; } = new(
        "turbine",
        new ArchetypeClass("/Game/Pioneer/Enemies/Monolith/Monolith/C_Monolith.C_Monolith_C", "/Game/Pioneer/Enemies/Monolith/Monolith/C_Monolith.Default__C_Monolith_C"),
        "DA_EnemyType_Monolith",
        new ArcBlackboard(14, 20, 6, 4, -1, 0, 2, 1, 4,
        [
            new PendulumVariable(0, 0, 26, ArcDamageTable.VeryLargeDescriptorId, []),
            new PendulumVariable(1, 26, 5, ArcTurretAim.DescriptorId, []),
            new PendulumVariable(2, 31, 4, ArcDebrisList.DescriptorId, []),
            new PendulumVariable(3, 35, 1, 31, []),
            new PendulumVariable(4, 36, 1, ArcAiState.DescriptorId, []),
            new PendulumVariable(5, 37, 1, 25, []),
            new PendulumVariable(6, 38, 1, ArcFloatTransform.DescriptorId, []),
            new PendulumVariable(AnimationsSlot, 39, 1, ArcAnimations.DescriptorId, ArcAnimations.Unplayed(AnimationCount).Values()),
            new PendulumVariable(HullSlot, 40, 1, ArcHullHeat.DescriptorId, []),
            new PendulumVariable(LandingGearSlot, 41, 1, ArcLandingGear.DescriptorId, []),
            new PendulumVariable(SpinsSlot, 42, 1, ArcSpins.DescriptorId, []),
        ]),
        ArcAttributeSets.ThreePartSets,
        100000,
        new Dictionary<string, TurretStates>(StringComparer.Ordinal))
    {
        Landing = new ArcLandingClass(
            LandingGearSlot,
            SpinsSlot,
            HullSlot,
            [(SpinnerPartId, 0.5), (FanPartId, -0.1)],
            [.. Enumerable.Range(0, Sides).Select(side => new ArcLandingLegParts(SidePart(side, UpperLeg), SidePart(side, LowerLeg), (side * 90) - 22.9))],
            new ArcLandingLegShape(HipRadius: 453.5, HipHeight: 344.9, FoldedDegrees: 26.7, AngleRange: 90, LandedDegrees: 50, MinLength: 798.2, MaxLength: 1125, FootTravel: 74),
            ThrusterPartId)
        {
            Mines = new ArcAbility(MinesCapabilityId, s_mineStates),
            Strike = new ArcAbility(StrikeCapabilityId, s_strikeStates),
            Thump = new ArcAbility(ThumpCapabilityId, s_groundStates),
            Takeoff = new ArcAbility(TakeoffCapabilityId, s_groundStates),
            EmergencyTakeoff = new ArcAbility(EmergencyTakeoffCapabilityId, s_groundStates),
            Alert = new ArcAbility(AlertCapabilityId, s_mineStates),
        },
        Animations = new ArcAnimationSet(AnimationsSlot, AnimationCount,
        [
            new ArcAlertnessAnimation(2, ArcAiState.Alert, ArcAiState.Idle, Restarts: true),
            new ArcAlertnessAnimation(3, ArcAiState.Idle, ArcAiState.Alert, Restarts: true),
            new ArcAlertnessAnimation(4, ArcAiState.Combat, ArcAiState.Alert, Restarts: true),
            new ArcAlertnessAnimation(5, ArcAiState.Alert, ArcAiState.Combat, Restarts: true),
            new ArcAlertnessAnimation(6, ArcAiState.Combat, ArcAiState.Idle, Restarts: true),
            new ArcAlertnessAnimation(7, ArcAiState.Idle, ArcAiState.Combat, Restarts: true),
        ])
        {
            Landed = 0,
            OpenCore = 1,
        },
        SearchedPart = (Arcs.FramePartKind, FramePartId),
        OtherSearchedParts = [.. s_plates, HeadPartId, SpinnerPartId],
        OtherSearchedKinds = new Dictionary<int, string>([.. s_plates.Select(part => KeyValuePair.Create(part, PlateKind)), KeyValuePair.Create(HeadPartId, HeadKind), KeyValuePair.Create(SpinnerPartId, SpinnerKind)]),

        // The plates and the spinner fall with it. A sub frame or a leg that is shot off is the clients' to let fall, and so is
        // everything that hangs on it.
        Pieces =
        [
            new ArcPiece(SpinnerPartId, new ArcPieceBody(new Vector3D(-0.3, 0, 90), Quaternion.Identity, default, 150)),
            new ArcPiece(HeadPartId, new ArcPieceBody(new Vector3D(0, 0, 347), Quaternion.Identity, new Vector3D(0, 0, 36.9), 120)) { WithWreck = false },
            .. Enumerable.Range(0, Sides).SelectMany(Side),
        ],
        WreckBody = new ArcPieceBody(default, Quaternion.Identity, new Vector3D(0, 0, -25.2), 380),
    };

    /// <summary>A part of one of its sides.</summary>
    /// <param name="side">The side, from 0.</param>
    /// <param name="part">Which of the side's parts, from 0.</param>
    /// <returns>The part's id.</returns>
    private static int SidePart(int side, int part) => FirstSidePart + (side * PartsPerSide) + part;

    private static ArcPiece[] Side(int side)
    {
        Quaternion turn = Yaw(side * 90);
        return
        [
            new ArcPiece(SidePart(side, 0), null) { WithWreck = false },
            new ArcPiece(SidePart(side, UpperPlate), new ArcPieceBody(Turned(side, new Vector3D(344.7, 142.8, 159)), Product(turn, Yaw(22.5)), new Vector3D(-36.9, -1.9, -2.6), 110)),
            new ArcPiece(SidePart(side, UpperLeg), null) { WithWreck = false },
            new ArcPiece(SidePart(side, LegPlate), new ArcPieceBody(new Vector3D(0, 0, -80.1), Product(turn, Yaw(-22.5)), new Vector3D(366.1, 0, 257.1), 110)),
        ];
    }

    private static Quaternion Yaw(double degrees) => new(0, 0, Math.Sin(degrees * Math.PI / 360), Math.Cos(degrees * Math.PI / 360));

    // Two turns about the vertical axis, one after the other.
    private static Quaternion Product(Quaternion first, Quaternion second) =>
        new(0, 0, (first.W * second.Z) + (first.Z * second.W), (first.W * second.W) - (first.Z * second.Z));

    private static Vector3D Turned(int quarters, Vector3D place) => quarters switch
    {
        0 => place,
        1 => new Vector3D(-place.Y, place.X, place.Z),
        2 => new Vector3D(-place.X, -place.Y, place.Z),
        _ => new Vector3D(place.Y, -place.X, place.Z),
    };
}
