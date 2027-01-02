using System.Numerics;
using Ares.Raid.World.Collision;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Quaternion = Ares.Structs.Core.Geometry.Quaternion;

namespace Ares.Raid.World.Enemies.Movement.Floating;

/// <summary>
/// The legs of an ARC that lands: once it knows where it will stand, each leg is swung out from its hip until it reaches the
/// ground, at the angle it likes best that does.
/// </summary>
/// <param name="landing">The ARC's legs.</param>
/// <param name="collision">The map's collision, or null for none.</param>
internal sealed class ArcLandingLegs(ArcLandingClass landing, CollisionWorld? collision)
{
    // How much shorter than it can be a leg may be to reach the ground, in centimetres.
    private const double Dent = 10.1;

    // How far the leg is drawn out before it ever reached for the ground, as a share.
    private const double AtRestExtension = 0.5;

    // The angles beside the best one a leg tries, in degrees; the second ones for a leg on the side it leans to.
    private static readonly double[] s_offsets = [0, 5, -5, 10, -10, -15, -25, -35, 15];
    private static readonly double[] s_leaningOffsets = [10, 20, 0, 30, 35, 40, -11, -22];

    private readonly bool[] _broken = new bool[landing.Legs.Count];

    /// <summary>Where each leg is told to go.</summary>
    public IReadOnlyList<ArcLandingLeg> Targets { get; private set; } =
        [.. landing.Legs.Select(_ => new ArcLandingLeg(landing.LegShape.LandedDegrees / landing.LegShape.AngleRange, AtRestExtension))];

    /// <summary>How many of the upper and lower parts of its legs it has.</summary>
    public int Parts { get; private set; } = landing.Legs.Count * 2;

    /// <summary>Notes which legs are gone.</summary>
    /// <param name="attached">Whether a part is still on the ARC.</param>
    public void Look(Func<int, bool> attached)
    {
        Parts = 0;
        for (int leg = 0; leg < _broken.Length; leg++)
        {
            int parts = (attached(landing.Legs[leg].Upper) ? 1 : 0) + (attached(landing.Legs[leg].Lower) ? 1 : 0);
            _broken[leg] = parts < 2;
            Parts += parts;
        }
    }

    /// <summary>Leans the way it will stand toward the legs that are gone.</summary>
    /// <param name="stand">How it would stand on all of them.</param>
    /// <param name="degrees">How far it leans.</param>
    /// <returns>How it stands.</returns>
    public Quaternion Lean(Quaternion stand, double degrees)
    {
        Double3 toward = ArcHoverMath.Rotate(stand, Gone());
        Double3 axis = ArcHoverMath.SafeNormal(Double3.Cross(ArcHoverMath.Up, toward));
        if (axis.LengthSquared() == 0)
        {
            return stand;
        }

        double half = degrees * Math.PI / 360;
        return ArcHoverMath.Normalize(ArcHoverMath.Multiply(new Quaternion(axis.X * Math.Sin(half), axis.Y * Math.Sin(half), 0, Math.Cos(half)), stand));
    }

    /// <summary>Has every leg reach for the ground from where the ARC will stand.</summary>
    /// <param name="at">Its middle there, in world centimetres.</param>
    /// <param name="stand">How it will be turned.</param>
    public void Reach(Double3 at, Quaternion stand)
    {
        Double3 gone = Gone();
        Targets = [.. landing.Legs.Select((leg, index) => Target(leg, at, stand, s => Double3.Dot(s, gone) > 0.5) ?? Targets[index])];
    }

    // Which way the legs that are gone are from the body's middle; zero with all of them, or when they are on opposite sides.
    private Double3 Gone()
    {
        Double3 sum = default;
        for (int leg = 0; leg < _broken.Length; leg++)
        {
            sum += _broken[leg] ? Outward(landing.Legs[leg]) : default;
        }

        return sum.LengthSquared() > 0.01 ? sum.Normalized() : default;
    }

    private ArcLandingLeg? Target(ArcLandingLegParts leg, Double3 at, Quaternion stand, Func<Double3, bool> leansTo)
    {
        ArcLandingLegShape shape = landing.LegShape;
        Double3 outward = Outward(leg);
        Double3 hip = at + ArcHoverMath.Rotate(stand, (outward * shape.HipRadius) + (ArcHoverMath.Up * shape.HipHeight));
        foreach (double offset in leansTo(outward) ? s_leaningOffsets : s_offsets)
        {
            double angle = shape.LandedDegrees + offset;
            double swung = (angle - shape.FoldedDegrees) * Math.PI / 180;
            Double3 way = ArcHoverMath.Rotate(stand, (outward * Math.Sin(swung)) - (ArcHoverMath.Up * Math.Cos(swung)));
            CollisionHit? found = collision?.Raycast(hip.ToVector3D(), new Vector3((float)way.X, (float)way.Y, (float)way.Z), shape.MaxLength + shape.FootTravel,
                GameCollisionChannels.Minion, CollisionComplexity.Simple);
            if (found is not { } hit || hit.Distance < shape.MinLength - Dent)
            {
                continue;
            }

            double range = shape.MaxLength - shape.MinLength + shape.FootTravel;
            return new ArcLandingLeg(Math.Clamp(angle / shape.AngleRange, 0, 1), Math.Clamp((hit.Distance - shape.MinLength) / range, 0, 1));
        }

        return null;
    }

    private static Double3 Outward(ArcLandingLegParts leg)
    {
        double yaw = leg.Yaw * Math.PI / 180;
        return new Double3(Math.Cos(yaw), Math.Sin(yaw), 0);
    }
}
