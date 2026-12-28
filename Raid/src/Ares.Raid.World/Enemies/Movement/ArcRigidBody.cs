using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>
/// A free rigid body in world space (centimetres, kilograms, seconds; Z up), stepped in fixed steps. Forces and torques
/// added between steps act over the next <see cref="Step"/>; impulses change its velocities at once. A step integrates
/// semi-implicitly: velocities from the forces and gravity, then damping (each velocity loses its damping times the step
/// of itself, like the engine's body damping), then position and orientation from the new velocities. Its inertia is a
/// diagonal tensor in its own axes, turned into world space with its orientation; gyroscopic torque is left out, as the
/// engine does by default.
/// </summary>
public sealed class ArcRigidBody
{
    private readonly Double3 _inertia;
    private readonly double _linearDamping;
    private readonly double _angularDamping;
    private readonly double _gravityZ;
    private Double3 _position;
    private Double3 _velocity;
    private Double3 _angularVelocity;
    private Quaternion _orientation;
    private Double3 _force;
    private Double3 _torque;

    /// <summary>Creates a body at rest.</summary>
    /// <param name="mass">Mass, in kilograms.</param>
    /// <param name="inertia">Moments of inertia about its own X, Y and Z axes through its centre of mass, in kg·cm².</param>
    /// <param name="linearDamping">Linear damping, per second.</param>
    /// <param name="angularDamping">Angular damping, per second.</param>
    /// <param name="gravityZ">Gravity along world Z, in cm/s² (negative pulls down).</param>
    /// <param name="position">Centre of mass, in world centimetres.</param>
    /// <param name="orientation">Orientation (a unit quaternion).</param>
    public ArcRigidBody(double mass, Vector3D inertia, double linearDamping, double angularDamping, double gravityZ, Vector3D position, Quaternion orientation)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(mass);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(inertia.X);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(inertia.Y);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(inertia.Z);
        ArgumentOutOfRangeException.ThrowIfNegative(linearDamping);
        ArgumentOutOfRangeException.ThrowIfNegative(angularDamping);
        Mass = mass;
        _inertia = Double3.From(inertia);
        _linearDamping = linearDamping;
        _angularDamping = angularDamping;
        _gravityZ = gravityZ;
        _position = Double3.From(position);
        _orientation = ArcHoverMath.Normalize(orientation);
    }

    /// <summary>Mass, in kilograms.</summary>
    public double Mass { get; }

    /// <summary>Centre of mass, in world centimetres.</summary>
    public Vector3D Position
    {
        get => _position.ToVector3D();
        set => _position = Double3.From(value);
    }

    /// <summary>Velocity, in cm/s.</summary>
    public Vector3D Velocity
    {
        get => _velocity.ToVector3D();
        set => _velocity = Double3.From(value);
    }

    /// <summary>Angular velocity in world space, in radians per second.</summary>
    public Vector3D AngularVelocity
    {
        get => _angularVelocity.ToVector3D();
        set => _angularVelocity = Double3.From(value);
    }

    /// <summary>Orientation (a unit quaternion, the engine's <c>FQuat</c>).</summary>
    public Quaternion Orientation
    {
        get => _orientation;
        set => _orientation = ArcHoverMath.Normalize(value);
    }

    /// <summary>Orientation as an engine rotator, in degrees.</summary>
    public Rotator Rotation => ArcHoverMath.ToRotator(_orientation);

    /// <summary>Its up (Z) axis in world space.</summary>
    public Vector3D Up => ArcHoverMath.Rotate(_orientation, ArcHoverMath.Up).ToVector3D();

    internal Double3 PositionVector => _position;

    internal Double3 VelocityVector => _velocity;

    internal Double3 AngularVelocityVector => _angularVelocity;

    /// <summary>Applies an impulse at a world location at once (a hit), changing both its velocity and its spin.</summary>
    /// <param name="impulse">Impulse, in kg·cm/s.</param>
    /// <param name="location">Where it acts, in world centimetres.</param>
    public void AddImpulseAtLocation(Vector3D impulse, Vector3D location)
    {
        Double3 value = Double3.From(impulse);
        _velocity += value * (1 / Mass);
        _angularVelocity += ApplyInverseInertia(Double3.Cross(Double3.From(location) - _position, value));
    }

    /// <summary>Advances the body by one step and clears the forces and torques added for it.</summary>
    /// <param name="seconds">Length of the step, in seconds.</param>
    public void Step(double seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seconds);
        _velocity += ((_force * (1 / Mass)) + new Double3(0, 0, _gravityZ)) * seconds;
        _angularVelocity += ApplyInverseInertia(_torque) * seconds;
        _velocity *= Math.Max(0, 1 - (_linearDamping * seconds));
        _angularVelocity *= Math.Max(0, 1 - (_angularDamping * seconds));
        _position += _velocity * seconds;
        Turn(_angularVelocity, seconds);
        _force = default;
        _torque = default;
    }

    /// <summary>Turns it as an angular velocity does in a short time.</summary>
    /// <param name="angularVelocity">The angular velocity in world space, in radians per second.</param>
    /// <param name="seconds">The time, in seconds.</param>
    internal void Turn(Double3 angularVelocity, double seconds)
    {
        Quaternion spin = ArcHoverMath.Multiply(new Quaternion(angularVelocity.X, angularVelocity.Y, angularVelocity.Z, 0), _orientation);
        double half = seconds / 2;
        _orientation = ArcHoverMath.Normalize(new Quaternion(
            _orientation.X + (spin.X * half),
            _orientation.Y + (spin.Y * half),
            _orientation.Z + (spin.Z * half),
            _orientation.W + (spin.W * half)));
    }

    /// <summary>Adds a force at a world location for the next step (a force and the torque about its centre of mass).</summary>
    internal void AddForceAtLocation(Double3 force, Double3 location)
    {
        _force += force;
        _torque += Double3.Cross(location - _position, force);
    }

    /// <summary>Multiplies a world-space vector by its world-space inertia tensor.</summary>
    internal Double3 ApplyInertia(Double3 value)
    {
        Double3 local = ArcHoverMath.RotateInverse(_orientation, value);
        return ArcHoverMath.Rotate(_orientation, new Double3(local.X * _inertia.X, local.Y * _inertia.Y, local.Z * _inertia.Z));
    }

    /// <summary>Multiplies a world-space vector by its world-space inverse inertia tensor.</summary>
    internal Double3 ApplyInverseInertia(Double3 value)
    {
        Double3 local = ArcHoverMath.RotateInverse(_orientation, value);
        return ArcHoverMath.Rotate(_orientation, new Double3(local.X / _inertia.X, local.Y / _inertia.Y, local.Z / _inertia.Z));
    }
}
