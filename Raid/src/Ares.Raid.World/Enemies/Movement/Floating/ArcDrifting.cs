using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.World.Enemies.Movement.Floating;

/// <summary>
/// One ARC that floats: its body (<see cref="ArcFloatBody"/>), moved on in steps of the same length, and what clients are told
/// of it. Dead, it falls to the ground. What it does next is up to the kind of ARC.
/// </summary>
internal abstract class ArcDrifting : ArcGround
{
    private const double StepSeconds = 1.0 / 30;

    // Most steps one advance makes up for.
    private const int MaxSteps = 15;

    // How fast it is set toppling as it falls, in radians per second.
    private const double ToppleSpin = 0.12;

    private readonly ArcPieceBody? _wreckBody;
    private readonly CollisionWorld? _collision;
    private double? _clock;
    private ArcFallingPiece? _fall;

    /// <summary>An ARC that floats at a place.</summary>
    /// <param name="profile">How it moves.</param>
    /// <param name="wreckBody">How its body falls once it is dead, or null when it stays.</param>
    /// <param name="location">Its middle, in world centimetres.</param>
    /// <param name="yaw">Where it faces, in radians.</param>
    /// <param name="collision">The map's collision, or null.</param>
    /// <param name="seed">Seed of its choices.</param>
    protected ArcDrifting(ArcFloatingProfile profile, ArcPieceBody? wreckBody, Vector3D location, double yaw, CollisionWorld? collision, int seed)
    {
        (_wreckBody, _collision, Random) = (wreckBody, collision, new Random(seed));
        Floater = new ArcFloatBody(profile, collision, Double3.From(location), yaw, seed);
    }

    /// <summary>Its body.</summary>
    public ArcFloatBody Floater { get; }

    /// <summary>What it wants one of its abilities to do next.</summary>
    public abstract ArcFloatWish Wish { get; }

    /// <summary>Whether it has the abilities it asks for; without, it lands and takes off by itself.</summary>
    public bool HasAbilities { get; init; } = true;

    /// <summary>What draws its choices.</summary>
    protected Random Random { get; }

    /// <summary>The force levels of its thrusters, two bits each.</summary>
    protected abstract ulong Forces { get; }

    /// <inheritdoc/>
    public override ArcPose Pose
    {
        get
        {
            Rotator turn = ArcHoverMath.ToRotator(_fall?.Turned ?? Floater.Turn);
            return new ArcPose(_fall?.Location ?? Floater.At.ToVector3D(), _fall is null ? Floater.Velocity.ToVector3D() : default, turn.Yaw * Math.PI / 180, turn.Pitch * Math.PI / 180,
                true, turn.Roll * Math.PI / 180, _fall is null ? Floater.Spin.ToVector3D() : default, Dead ? 0 : Forces);
        }
    }

    /// <inheritdoc/>
    public override IArcPushable? Body => null;

    /// <inheritdoc/>
    public override bool AtRest => Dead && (_wreckBody is null || _fall is { AtRest: true });

    /// <summary>It is seen from far away and goes on by itself, so it never sleeps before it lies still.</summary>
    public override bool Settled => Dead;

    /// <inheritdoc/>
    public override bool NeverSettles => !Dead;

    /// <inheritdoc/>
    public override bool FiresOnTheMove => true;

    /// <inheritdoc/>
    public override void Advance(double now, ArcPerception perception, bool holdsStill)
    {
        if (Dead)
        {
            _ = _fall?.Advance(now);
            _clock = now;
            return;
        }

        double clock = Math.Max(_clock ?? now, now - (MaxSteps * StepSeconds));
        for (; clock + StepSeconds <= now + 1e-9; clock += StepSeconds)
        {
            Step(clock + StepSeconds, StepSeconds, perception, holdsStill);
            if (!HasAbilities)
            {
                Serve();
            }
        }

        _clock = clock;
    }

    /// <summary>It takes off now.</summary>
    public abstract void TakeOff();

    /// <inheritdoc/>
    public override void Wake(double now) => _clock = now;

    /// <inheritdoc/>
    public override bool DropFrom(IReadOnlyList<int> gone, double now) => Dead && _fall?.DropFrom(gone, now) == true;

    /// <inheritdoc/>
    public override void Die(double now)
    {
        ArcPose pose = Pose;
        base.Die(now);
        if (_wreckBody is null)
        {
            return;
        }

        double way = Random.NextDouble() * Math.Tau;
        (Double3 thrown, double spin) = Thrown();
        _fall ??= new ArcFallingPiece(_wreckBody, pose, thrown, new Double3(Math.Cos(way), Math.Sin(way), 0) * (ToppleSpin + spin), _collision, now);
    }

    /// <summary>It is too heavy for a bullet to move.</summary>
    /// <param name="direction">The way the bullet flew.</param>
    /// <param name="magnitude">The bullet's force class.</param>
    /// <returns>False.</returns>
    public override bool Hit(Vector3D direction, ForceMagnitude magnitude) => false;

    /// <inheritdoc/>
    public override PendulumQuaternion Rotation(PendulumQuaternionField field)
    {
        Quaternion turn = _fall?.Turned ?? Floater.Turn;
        return PendulumRotations.FromComponents(turn.X, turn.Y, turn.Z, turn.W, field);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<PendulumValue> Transform(ArcPose pose, int index) =>
        new ArcFloatTransform(Rotation(ArcFloatTransform.RotationField), pose.Velocity, pose.AngularVelocity, pose.Location, (ushort)(pose.ThrusterForces ?? 0), Floater.Landing).Values();

    /// <summary>Decides what it does and moves it on by a step.</summary>
    /// <param name="now">Raid clock at the end of the step, in seconds.</param>
    /// <param name="seconds">How long the step is, in seconds.</param>
    /// <param name="perception">What it perceives.</param>
    /// <param name="holdsStill">Whether what it does keeps it where it is.</param>
    protected abstract void Step(double now, double seconds, ArcPerception perception, bool holdsStill);

    /// <summary>Does what it wants of its abilities without them.</summary>
    protected abstract void Serve();

    /// <summary>What throws its wreck from where it dies.</summary>
    /// <returns>Its velocity on top of the one it had, in centimetres per second, and how much faster it topples, in radians per second.</returns>
    protected virtual (Double3 Velocity, double Spin) Thrown() => default;
}
