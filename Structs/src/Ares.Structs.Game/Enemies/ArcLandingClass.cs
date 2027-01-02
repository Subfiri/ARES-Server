namespace Ares.Structs.Game.Enemies;

/// <summary>One landing leg of an ARC's body.</summary>
/// <param name="Upper">Its upper part, which hangs from the hip.</param>
/// <param name="Lower">Its lower part; the leg works as long as it has both.</param>
/// <param name="Yaw">Which way from the body's middle its hip is, in degrees.</param>
public sealed record ArcLandingLegParts(int Upper, int Lower, double Yaw);

/// <summary>How the landing legs of an ARC are built: each hangs from a hip at the edge of its body, folded in below it, and swings out as it lands.</summary>
/// <param name="HipRadius">How far the hips are from the body's vertical axis, in centimetres.</param>
/// <param name="HipHeight">How high they are above the body's middle, in centimetres.</param>
/// <param name="FoldedDegrees">How far inward from straight down a folded leg points, in degrees.</param>
/// <param name="AngleRange">How far out a leg swings from there at most, in degrees.</param>
/// <param name="LandedDegrees">How far out it swings to stand on flat ground, in degrees.</param>
/// <param name="MinLength">How long a leg is that is pulled in, in centimetres.</param>
/// <param name="MaxLength">How long it is drawn out, in centimetres, without its foot's <paramref name="FootTravel"/>.</param>
/// <param name="FootTravel">How much longer its foot can make it, in centimetres.</param>
public sealed record ArcLandingLegShape(double HipRadius, double HipHeight, double FoldedDegrees, double AngleRange, double LandedDegrees, double MinLength, double MaxLength, double FootTravel);

/// <summary>What an ARC that floats and lands has for it: where its blackboard holds its legs, its turning parts and its hull, and what it does.</summary>
/// <param name="GearSlot">Slot of its landing legs (<see cref="ArcLandingGear"/>).</param>
/// <param name="SpinsSlot">Slot of the parts that turn without end (<see cref="ArcSpins"/>).</param>
/// <param name="HullSlot">Slot of the heat of its hull (<see cref="ArcHullHeat"/>).</param>
/// <param name="Spinning">
/// The parts that turn without end, in the order of <see cref="ArcSpins.Spins"/>, each with its cycles per second. The first slows
/// down as it is damaged, the others do not; one that is destroyed stops.
/// </param>
/// <param name="Legs">Its legs, in the order of <see cref="ArcLandingGear.Legs"/>.</param>
/// <param name="LegShape">How a leg of its is built.</param>
/// <param name="ThrusterPartId">The thruster it floats on.</param>
public sealed record ArcLandingClass(
    int GearSlot,
    int SpinsSlot,
    int HullSlot,
    IReadOnlyList<(int PartId, double CyclesPerSecond)> Spinning,
    IReadOnlyList<ArcLandingLegParts> Legs,
    ArcLandingLegShape LegShape,
    int ThrusterPartId)
{
    /// <summary>The mines it lays before it lands.</summary>
    public required ArcAbility Mines { get; init; }

    /// <summary>The pod it throws, which bursts into seekers that leave lightning.</summary>
    public required ArcAbility Strike { get; init; }

    /// <summary>The shock it lets out while it stands.</summary>
    public required ArcAbility Thump { get; init; }

    /// <summary>Its take-off.</summary>
    public required ArcAbility Takeoff { get; init; }

    /// <summary>Its take-off when it is attacked.</summary>
    public required ArcAbility EmergencyTakeoff { get; init; }

    /// <summary>Its call to the ARCs around it.</summary>
    public required ArcAbility Alert { get; init; }
}
