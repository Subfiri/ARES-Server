using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement;

/// <content>How it holds its body over its feet.</content>
internal sealed partial class ArcStride
{
    // How far from under its middle its farthest foot stands.
    private readonly double _feetRadius;

    // How far its body is rolled to its right off the plane its feet stand on, in degrees; in the air and dead that dies down.
    private double _roll;

    private bool Legless => Array.TrueForAll(_feet, static foot => foot.Lost);

    /// <summary>Where a part of a leg is and how it is turned.</summary>
    /// <param name="partId">The part.</param>
    /// <returns>Where it starts and its turn; null for a part that is no upper or lower part of a leg.</returns>
    public (Double3 Place, Quaternion Turn)? LegPart(int partId)
    {
        for (int leg = 0; leg < _legs.Length; leg++)
        {
            (ArcLeg shape, ArcLegPose pose) = (_legs[leg], _poses[leg]);
            if (partId == shape.UpperPartId)
            {
                return (pose.Hip, pose.Upper);
            }

            if (partId == shape.LowerPartId)
            {
                return (pose.Knee, pose.Lower);
            }
        }

        return null;
    }

    // How high its body is to be above the plane its feet stand on: on fewer legs it is lower, without any it lies, and the slower its feet have to go, the taller it stands.
    private double Rides()
    {
        if (Legless)
        {
            return _profile.Belly;
        }

        double feet = _level.Length() + (Math.Abs(_yawRate) * Math.PI / 180 * _feetRadius);
        double calm = Math.Clamp(1 - (feet / _profile.Strides[0].Speed), 0, 1);
        return (_profile.Height + (_profile.Rise * calm)) * (Limp?.Height ?? 1);
    }

    // The normal of the plane its feet stand on.
    private Double3 Up() => ArcHoverMath.SafeNormal(ArcHoverMath.Up - (Forward(_yaw) * _ahead) - (Forward(_yaw + 90) * _right));

    // Where the body is above that plane, with the bob and the sway of its stride; in a turn it leans to the outside.
    private (Double3 Location, Quaternion Turn) Body(ArcStrideStep step)
    {
        (double sine, double cosine) = Math.SinCos(2 * Math.PI * _stride);
        Double3 location = Ground + (Up() * (_height + (step.Bob * ((2 * cosine * cosine) - 1)))) + (ArcHoverMath.Up * _lifted);
        _roll = (step.Sway * sine) - (_profile.Lean * _yawRate);
        return (location, Rolled());
    }

    // How it is turned: as its feet stand, and rolled to the side.
    private Quaternion Rolled()
    {
        Double3 forward = Forward(_yaw);
        return ArcHoverMath.FromZx(ArcHoverMath.RotateAngleAxis(Up(), -_roll, forward), forward);
    }
}
