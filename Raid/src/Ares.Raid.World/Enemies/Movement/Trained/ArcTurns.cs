using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>Turns as vectors: along the axis, as long as the angle in radians.</summary>
internal static class ArcTurns
{
    private const double Tiny = 1e-9;

    /// <summary>The turn of a rotation, the shorter way around.</summary>
    /// <param name="rotation">The rotation (unit).</param>
    /// <returns>The turn.</returns>
    public static Double3 Of(Quaternion rotation)
    {
        double sign = rotation.W < 0 ? -1 : 1;
        Double3 axis = new Double3(rotation.X, rotation.Y, rotation.Z) * sign;
        double sine = axis.Length();
        return axis * (sine < Tiny ? 2 : 2 * Math.Atan2(sine, rotation.W * sign) / sine);
    }

    /// <summary>The rotation of a turn.</summary>
    /// <param name="turn">The turn.</param>
    /// <returns>The rotation.</returns>
    public static Quaternion Rotation(Double3 turn)
    {
        double angle = turn.Length();
        if (angle < Tiny)
        {
            return ArcHoverMath.Normalize(new Quaternion(turn.X / 2, turn.Y / 2, turn.Z / 2, 1));
        }

        Double3 axis = turn * (Math.Sin(angle / 2) / angle);
        return new Quaternion(axis.X, axis.Y, axis.Z, Math.Cos(angle / 2));
    }

    /// <summary>The shortest turn from one unit vector to another.</summary>
    /// <param name="from">The one.</param>
    /// <param name="to">The other.</param>
    /// <returns>The turn.</returns>
    public static Double3 Between(Double3 from, Double3 to)
    {
        Double3 axis = Double3.Cross(from, to);
        double sine = axis.Length();
        return sine < 1e-12 ? default : axis * (Math.Atan2(sine, Double3.Dot(from, to)) / sine);
    }
}
