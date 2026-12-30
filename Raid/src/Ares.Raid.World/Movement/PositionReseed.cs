using System.Numerics;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>What a tick was like after which the body continued from the reported position.</summary>
public enum PositionReseedKind
{
    /// <summary>The simulation had the character in the air.</summary>
    Air = 0,

    /// <summary>The height was off on sloping ground.</summary>
    Slope = 1,

    /// <summary>The height was off on level ground, as at a step.</summary>
    Height = 2,

    /// <summary>The player moved the character and the client's went clearly slower: a wall stopped it, or something held it.</summary>
    HeldBack = 3,

    /// <summary>The place was off in any other way.</summary>
    Sideways = 4,
}

/// <summary>A simulated tick after which the body continued from the reported position.</summary>
/// <param name="Frame">Input frame of the tick.</param>
/// <param name="Error">Simulated minus reported position.</param>
/// <param name="Airborne">Whether the simulation had the body in the air.</param>
/// <param name="Input">The movement input of the tick.</param>
/// <param name="Yaw">The control yaw of the tick in radians; the input's axes turn with it.</param>
/// <param name="Speed">Horizontal speed the simulation had, in world units per second.</param>
/// <param name="ReportedSpeed">Horizontal speed the reports show, or null when the one before the tick is missing.</param>
/// <param name="GroundNormal">Normal of the ground under the simulated body, zero without any.</param>
public readonly record struct PositionReseed(uint Frame, Vector3D Error, bool Airborne, MovementInput Input, double Yaw, double Speed, double? ReportedSpeed,
    Vector3 GroundNormal)
{
    // Ground steeper than this counts as a slope, in degrees.
    private const double SlopeFrom = 4;

    // Share of the simulated speed below which the client's character counts as held back.
    private const double HeldBackBelow = 0.75;

    /// <summary>How far the simulation was off.</summary>
    public double Distance =>
        double.IsFinite(Error.X) && double.IsFinite(Error.Y) && double.IsFinite(Error.Z)
            ? Math.Sqrt(Square(Sideways) + Square(Error.Z))
            : 0;

    /// <summary>Steepness of the ground in degrees, zero without any.</summary>
    public double SlopeDegrees =>
        GroundNormal == default || !float.IsFinite(GroundNormal.Z)
            ? 0
            : Math.Acos(Math.Clamp(GroundNormal.Z, -1, 1)) * 180 / Math.PI;

    /// <summary>What the tick was like.</summary>
    public PositionReseedKind Kind => this switch
    {
        { Airborne: true } => PositionReseedKind.Air,
        _ when Math.Abs(Error.Z) > Sideways => SlopeDegrees > SlopeFrom ? PositionReseedKind.Slope : PositionReseedKind.Height,
        { Input: not { Forward: 0, Right: 0 }, ReportedSpeed: { } reported } when reported < Speed * HeldBackBelow => PositionReseedKind.HeldBack,
        _ => PositionReseedKind.Sideways,
    };

    private double Sideways =>
        double.IsFinite(Error.X) && double.IsFinite(Error.Y) ? Math.Sqrt(Square(Error.X) + Square(Error.Y)) : 0;

    private static double Square(double value) => value * value;
}

/// <summary>How many ticks of each kind the body continued from the reported position after.</summary>
/// <param name="Air">Ticks of <see cref="PositionReseedKind.Air"/>.</param>
/// <param name="Slope">Ticks of <see cref="PositionReseedKind.Slope"/>.</param>
/// <param name="Height">Ticks of <see cref="PositionReseedKind.Height"/>.</param>
/// <param name="HeldBack">Ticks of <see cref="PositionReseedKind.HeldBack"/>.</param>
/// <param name="Sideways">Ticks of <see cref="PositionReseedKind.Sideways"/>.</param>
public readonly record struct PositionReseedCounts(int Air, int Slope, int Height, int HeldBack, int Sideways)
{
    /// <summary>All of them.</summary>
    public int Total => Air + Slope + Height + HeldBack + Sideways;

    /// <summary>The counts with some of a kind added, or taken back when negative.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="ticks">How many.</param>
    /// <returns>The new counts.</returns>
    public PositionReseedCounts Add(PositionReseedKind kind, int ticks) => kind switch
    {
        PositionReseedKind.Air => this with { Air = Air + ticks },
        PositionReseedKind.Slope => this with { Slope = Slope + ticks },
        PositionReseedKind.Height => this with { Height = Height + ticks },
        PositionReseedKind.HeldBack => this with { HeldBack = HeldBack + ticks },
        PositionReseedKind.Sideways => this with { Sideways = Sideways + ticks },
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
