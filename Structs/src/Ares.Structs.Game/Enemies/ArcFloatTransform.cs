using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Game.Enemies;

/// <summary>Where an ARC that floats and lands is between the two.</summary>
public enum ArcLandingState : byte
{
    /// <summary>It floats.</summary>
    InAir = 0,

    /// <summary>It sinks to the place it lands on.</summary>
    Descending = 1,

    /// <summary>It is over that place and settles on its legs.</summary>
    NearlyLanded = 2,

    /// <summary>It stands on its legs.</summary>
    Landed = 3,

    /// <summary>It rises from where it stood.</summary>
    TakingOff = 4,
}

/// <summary>
/// The transform variable of an ARC that floats and lands, in its blackboard's <see cref="ArcBlackboard.TransformSlot"/>. It
/// holds what a flying ARC's does (<see cref="ArcTransform"/>, whose field numbers and ranges it shares) and its landing.
/// </summary>
/// <param name="Rotation">The body's world rotation (build it with <see cref="PendulumRotations"/> and <see cref="RotationField"/>).</param>
/// <param name="Velocity">Its velocity, in centimetres per second; each axis is held to what its field can say.</param>
/// <param name="AngularVelocity">Its angular velocity about the world axes, in radians per second; each axis is held to what its field can say.</param>
/// <param name="Location">Its world location, in centimetres.</param>
/// <param name="ThrusterForces">The force levels of its thrusters, as <see cref="ArcTransform.ThrusterForcesField"/> holds them.</param>
/// <param name="Landing">Where it is between floating and standing.</param>
public sealed record ArcFloatTransform(
    PendulumQuaternion Rotation,
    Vector3D Velocity,
    Vector3D AngularVelocity,
    Vector3D Location,
    ushort ThrusterForces,
    ArcLandingState Landing)
{
    /// <summary>Descriptor of the variable.</summary>
    public const int DescriptorId = 34;

    /// <summary>Field of <see cref="Landing"/>.</summary>
    public const int LandingField = 11;

    private static readonly IReadOnlyList<PendulumField> s_fields = PendulumRegistry.Descriptors[DescriptorId].Fields;

    /// <summary>The rotation field, for <see cref="PendulumRotations"/>.</summary>
    public static PendulumQuaternionField RotationField => (PendulumQuaternionField)s_fields[ArcTransform.RotationField];

    /// <summary>The variable's values that differ from its defaults.</summary>
    /// <returns>The values.</returns>
    public IReadOnlyList<PendulumValue> Values()
    {
        List<PendulumValue> values = ArcMotionFields.Values(s_fields, Rotation, Velocity, AngularVelocity, Location);
        ArcMotionFields.Add(s_fields, values, ArcTransform.ThrusterForcesField, ThrusterForces);
        ArcMotionFields.Add(s_fields, values, LandingField, (ulong)Landing);
        return values;
    }

    /// <summary>Reads a transform from the variable's value bytes.</summary>
    /// <param name="value">The value bytes (the descriptor's size).</param>
    /// <returns>The transform.</returns>
    public static ArcFloatTransform Read(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new ArcFloatTransform(
            PendulumCodec.Quaternion(RotationField, value),
            ArcMotionFields.Velocity(s_fields, value, ArcTransform.VelocityXField),
            ArcMotionFields.AngularVelocity(s_fields, value),
            ArcMotionFields.Location(s_fields, value),
            (ushort)PendulumCodec.Integer(s_fields[ArcTransform.ThrusterForcesField], value),
            (ArcLandingState)PendulumCodec.Integer(s_fields[LandingField], value));
    }
}
