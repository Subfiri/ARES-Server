using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>
/// One rolling ARC: what drives its ball (<see cref="ArcRollerPilot"/>) by what it perceives. Idle it roams; alert it
/// searches where it last knew its target; in combat it goes after the target. Dead, its ball rolls out.
/// </summary>
internal sealed class ArcRolling : ArcGround, IArcCharger
{
    // How near to a place a straight way has to get, in centimetres; twice as far up or down.
    private const double StraightTolerance = 150;

    private readonly ArcRollingProfile _profile;
    private readonly ArcRollerPilot _pilot;

    // Where its head looked when it spawned, in degrees.
    private readonly double _spawnYaw;

    /// <summary>A rolling ARC at a place.</summary>
    /// <param name="profile">How it moves.</param>
    /// <param name="location">The ball's centre, in world centimetres.</param>
    /// <param name="yaw">Its heading, in radians.</param>
    /// <param name="collision">The map's collision, or null.</param>
    /// <param name="paths">Finds ways over the map's ground, or null.</param>
    /// <param name="seed">Seed of its movement.</param>
    /// <param name="clock">Raid clock now, or null before the first tick.</param>
    /// <param name="sides">The sides of its ball it comes to rest on, or none to rest however it lies.</param>
    public ArcRolling(ArcRollingProfile profile, Vector3D location, double yaw, CollisionWorld? collision, IGroundPaths? paths, int seed, double? clock,
        IReadOnlyList<ArcSide> sides)
    {
        (_profile, _spawnYaw) = (profile, double.RadiansToDegrees(yaw));
        _pilot = new ArcRollerPilot(profile, location, yaw, collision, paths, seed, clock);
        Ball.RestsOn = [.. sides.Select(side => Double3.From(side.Up))];
    }

    /// <summary>Its ball.</summary>
    public ArcRoller Ball => _pilot.Body;

    /// <summary>Descriptor of its transform variable: <see cref="ArcHeadTransform"/>'s for one that also tells there where its head looks.</summary>
    public int TransformDescriptorId { get; init; } = ArcGroundTransform.DescriptorId;

    /// <inheritdoc/>
    public ArcCharge? Charge { get; set; }

    /// <summary>The room it wants between itself and its target in combat; null to go after it.</summary>
    public ArcRoom? KeepsAway { get; set; }

    /// <summary>Whether it does not want to roll anywhere: it stands, brakes to stand, or leaps.</summary>
    public bool Holds => _pilot.Holds;

    /// <summary>Whether it is on its way to a place away from its target.</summary>
    public bool Withdraws => _pilot.Withdraws;

    /// <summary>Whether it last found no way to a place away from its target.</summary>
    public bool Cornered => _pilot.Cornered;

    Double3 IArcCharger.Middle => Ball.Center;

    Double3 IArcCharger.Velocity => Double3.From(Ball.Velocity);

    bool IArcCharger.Moves => true;

    /// <inheritdoc/>
    public double ChaseSpeed => _profile.Chase.Speed;

    /// <inheritdoc/>
    public override ArcPose Pose => Ball.Pose;

    /// <inheritdoc/>
    public override IArcPushable Body => Ball;

    /// <inheritdoc/>
    public override bool AtRest => Ball.Asleep;

    /// <inheritdoc/>
    public override bool Lost => Ball.Lost;

    /// <inheritdoc/>
    public override bool Settled => Ball.Rests;

    /// <inheritdoc/>
    public override Quaternion? Attitude => Ball.Rotation;

    /// <summary>Where its head faces: the ball's rotation turns with every metre it rolls.</summary>
    public override Rotator? Facing => Ball.Head;

    /// <inheritdoc/>
    public override void Advance(double now, ArcPerception perception, bool holdsStill)
    {
        if (Dead)
        {
            _pilot.Advance(now, ArcRollerMode.Dormant);
            return;
        }

        if (Charge is { } charge)
        {
            _pilot.Charge(now, charge);
            return;
        }

        Vector3D? target = Centre(perception.TargetLocation ?? perception.LastKnownLocation);
        if (holdsStill)
        {
            _pilot.Advance(now, ArcRollerMode.Stop, target);
            return;
        }

        switch (perception.Alertness)
        {
            case ArcAiState.Combat when target is { } feared && KeepsAway is { } room:
                _pilot.KeepAway(now, feared, room);
                break;
            case ArcAiState.Combat when target is not null && perception.TargetVisible:
                _pilot.Advance(now, ArcRollerMode.Chase, target);
                break;
            case ArcAiState.Idle:
                _pilot.Advance(now, Settles ? ArcRollerMode.Stop : ArcRollerMode.Roam);
                break;
            case ArcAiState.Alert when _profile.Search.WatchesFirst:
                _pilot.Advance(now, ArcRollerMode.Stop, target ?? Centre(perception.Stimulus));
                break;
            default:
                _pilot.Advance(now, ArcRollerMode.Search, target ?? (perception.Investigate ? Centre(perception.Stimulus) : null),
                    perception.Alertness == ArcAiState.Combat);
                break;
        }
    }

    /// <summary>Whether it lies still in a pause of its roaming that lasts at least this much longer.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="seconds">How much longer, in seconds.</param>
    /// <returns>True while it does.</returns>
    public bool PausesFor(double now, double seconds) => _pilot.RestsUntil is { } until && until - now >= seconds;

    /// <summary>How long it keeps a side of its ball open in a pause, in seconds; 0 for one that stays closed.</summary>
    public double OpenSeconds => _profile.Roam.OpenSeconds;

    /// <inheritdoc/>
    public bool Straight(Vector3D place)
    {
        Double3 way = Double3.From(place) - Ball.Center;
        double needed = (way with { Z = 0 }).Length() - StraightTolerance;
        return Level(place)
            && (needed <= 0 || Ball.Ground.Clear(Ball.Center, ArcHoverMath.SafeNormal2D(way), needed, _profile.MaxChaseDrop) >= needed);
    }

    /// <summary>Whether a place on the ground is about as high as it is.</summary>
    /// <param name="place">The place, in world centimetres.</param>
    /// <returns>True when it is not too far above or below.</returns>
    public bool Level(Vector3D place) => Math.Abs(place.Z - Ball.Center.Z + _profile.BodyRadius) <= 2 * StraightTolerance;

    /// <inheritdoc/>
    public override void Wake(double now) => Ball.Wake(now);

    /// <inheritdoc/>
    public override bool DropFrom(IReadOnlyList<int> gone, double now) => Ball.DropFrom(gone);

    /// <inheritdoc/>
    public override bool Hit(Vector3D direction, ForceMagnitude magnitude)
    {
        double impulse = _profile.HitImpulse(magnitude);
        return impulse > 0 && Ball.Hit(direction, impulse);
    }

    /// <summary>How its ball is turned: its whole rolling rotation.</summary>
    /// <param name="field">The field.</param>
    /// <returns>The rotation.</returns>
    public override PendulumQuaternion Rotation(PendulumQuaternionField field)
    {
        Quaternion rotation = Ball.Rotation;
        return PendulumRotations.FromComponents(rotation.X, rotation.Y, rotation.Z, rotation.W, field);
    }

    /// <inheritdoc/>
    public override IReadOnlyList<PendulumValue> Transform(ArcPose pose, int index)
    {
        int mover = index % ArcGroundTransform.MaxSurfaceTrackMoverId;
        return TransformDescriptorId == ArcHeadTransform.DescriptorId
            ? new ArcHeadTransform(Rotation(ArcHeadTransform.RotationField), pose.Velocity, pose.AngularVelocity, pose.Location, Ball.Head,
                ArcHeadTransform.LeftTurnAt(Ball.Head.Yaw, _spawnYaw), mover).Values()
            : new ArcGroundTransform(Rotation(ArcGroundTransform.RotationField), pose.Velocity, pose.AngularVelocity, pose.Location, mover).Values();
    }

    // The middle of a ball standing at a place on the ground.
    private Vector3D? Centre(Vector3D? place) => place is { } at ? at with { Z = at.Z + _profile.BodyRadius } : null;
}
