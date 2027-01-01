using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Gait;

/// <summary>How a giant moves at the start of a step, and what it is told to do in it.</summary>
/// <param name="Seconds">Length of the step.</param>
/// <param name="Place">Its middle, in world centimetres.</param>
/// <param name="Turn">How it is turned.</param>
/// <param name="Velocity">Its velocity, in centimetres per second.</param>
/// <param name="Spin">How it turns, in radians per second.</param>
/// <param name="Goal">Where it goes, or its own place to stand.</param>
/// <param name="Left">How far its way there is, in centimetres.</param>
/// <param name="Bend">How sharply its way turns, from 0 to 1.</param>
/// <param name="Speed">The speed it is told to go at.</param>
/// <param name="Facing">The way it is told to face (unit).</param>
internal readonly record struct ArcGaitMoment(double Seconds, Double3 Place, Quaternion Turn, Double3 Velocity, Double3 Spin, Double3 Goal, double Left, double Bend, double Speed, Double3 Facing);

/// <summary>What carries a giant in a step.</summary>
/// <param name="Up">The way up from the ground below it (unit).</param>
/// <param name="Height">How comfortable it is at its height.</param>
/// <param name="Balance">How well its feet carry it.</param>
internal readonly record struct ArcGaitStand(Double3 Up, ArcGaitHeight Height, ArcGaitBalance Balance);

/// <summary>
/// The forces that move the body of a giant, each for a mass of one: one holds it at its height, one gives it its speed, one
/// moves it along with its steps and one pushes it off what it touches. They are weaker the fewer feet it stands on.
/// </summary>
/// <param name="gait">How it walks.</param>
internal sealed class ArcGaitForces(ArcGait gait)
{
    // What it brakes with, in centimetres per second squared.
    private const double Braking = 1000;

    // Faster than this many times its speed it only brakes, and slower than this it speeds up.
    private const double TooFast = 1.1;
    private const double FastEnough = 0.9999;

    // The height a move wants it at is reached in this many seconds.
    private const double HeightSeconds = 0.5;

    private readonly ArcGaitSuspension _suspension = gait.Suspension;
    private readonly ArcGaitMomentum _momentum = gait.Momentum;
    private readonly ArcGaitAnimation _animation = gait.Animation;
    private readonly ArcGaitAvoidance _avoidance = gait.Avoidance;

    // What of its velocity comes from moving along with its steps, and how hard it pushes itself off.
    private Double3 _own;
    private double _push;

    /// <summary>The velocity it wants.</summary>
    public Double3 Wanted { get; private set; }

    /// <summary>Forgets how it moved.</summary>
    public void Clear() => (_own, _push, Wanted) = (default, 0, default);

    /// <summary>The force that holds it up.</summary>
    /// <param name="moment">How it moves.</param>
    /// <param name="stand">What carries it.</param>
    /// <returns>The acceleration.</returns>
    public Double3 Hold(in ArcGaitMoment moment, in ArcGaitStand stand)
    {
        const double Gravity = -ArcHoverTuning.GravityZ;
        ArcGaitHeight height = stand.Height;
        Double3 steady = moment.Velocity - _own;
        double lift = -(stand.Up * Double3.Dot(steady, stand.Up)).Z * _suspension.Stillness * height.Comfort;
        lift += Gravity * (height.High ? 0
            : height.Comfort >= 1 ? 1
            : ArcHoverMath.Lerp(height.Low ? _suspension.MostUp : -_suspension.MostDown, 1, height.Comfort));
        double favourite = ArcHoverMath.Lerp(height.Least, height.Most, _suspension.Favourite) - height.Height;
        lift += favourite / _suspension.FavouriteSeconds * _suspension.FavouriteStrength * height.Comfort;
        lift = Math.Clamp(lift, -_suspension.MostDown * Gravity, _suspension.MostUp * Gravity);
        double rise = moment.Velocity.Z;
        if (lift > 0 && rise > 0 && favourite > 0)
        {
            lift *= ArcHoverMath.Lerp(1, Math.Clamp(1 - (rise * rise / (2 * Gravity * favourite)), 0, 1), _suspension.Braking);
        }

        double fastest = _suspension.RiseSpeed + ((moment.Velocity with { Z = 0 }).Length() * _suspension.RiseShare);
        return rise > fastest && lift > 0 ? default : ArcHoverMath.Up * (lift * stand.Balance.Support);
    }

    /// <summary>The force that gives it its speed.</summary>
    /// <param name="moment">How it moves.</param>
    /// <param name="stand">What carries it.</param>
    /// <returns>The acceleration.</returns>
    public Double3 Drive(in ArcGaitMoment moment, in ArcGaitStand stand)
    {
        double share = Math.Min(stand.Balance.Drive, stand.Height.Near(_momentum.LowShare, 1));
        Double3 velocity = Along(moment.Velocity - _own, stand.Up);
        Double3 way = Along((moment.Goal - moment.Place) with { Z = 0 }, stand.Up);
        double braking = Braking * _momentum.Braking;
        double care = ArcHoverMath.Lerp(_momentum.CurveShare, 1, 1 - moment.Bend) * ArcHoverMath.Lerp(_momentum.UncomfortableShare, 1, stand.Height.Comfort);
        double most = Math.Min(Math.Sqrt(moment.Left * 2 * braking) * care, moment.Speed);
        double speed = velocity.Length();
        Wanted = ArcHoverMath.SafeNormal(way) * most;
        return (speed * speed / (2 * braking) >= moment.Left || speed > most * TooFast ? -velocity
            : speed < most * FastEnough ? (Wanted - velocity) * (1 / _momentum.Seconds)
            : Wanted - velocity) * share;
    }

    /// <summary>The force that moves it along with its steps, or with a move of its own to the height that wants it at.</summary>
    /// <param name="moment">How it moves.</param>
    /// <param name="stand">What carries it.</param>
    /// <param name="rhythm">Its steps.</param>
    /// <param name="pose">How its own move carries it, or null without one.</param>
    /// <returns>The acceleration.</returns>
    public Double3 Bob(in ArcGaitMoment moment, in ArcGaitStand stand, ArcGaitCycle rhythm, ArcGaitPose? pose)
    {
        double support = stand.Balance.Support;
        double share = support * stand.Height.Comfort;
        Double3 velocity = moment.Velocity - _own;
        double speed = Along(velocity + ((Wanted - velocity) * _animation.WantedShare), stand.Up).Length();
        Double3 bob = (pose?.Velocity ?? ArcHoverMath.Rotate(moment.Turn, rhythm.Bob(speed))) * share;
        if (pose is { } move)
        {
            double off = Math.Min(move.Place.Z, moment.Place.Z - stand.Height.Height) + move.Height - moment.Place.Z;
            bob += stand.Up * (((off / Math.Max(moment.Seconds, HeightSeconds)) - Double3.Dot(bob, stand.Up)) * support * _animation.HeightStrength);
        }

        _own = (_own * (_animation.Memory * share)) + bob;
        return bob;
    }

    /// <summary>The force that pushes it off what it touches.</summary>
    /// <param name="velocity">Its velocity.</param>
    /// <param name="support">The share of its weight its feet carry.</param>
    /// <param name="feel">What it touches.</param>
    /// <returns>The acceleration.</returns>
    public Double3 Push(Double3 velocity, double support, ArcGaitFeel feel)
    {
        if (feel.Highest is null)
        {
            _push = 0;
            return default;
        }

        _push = Math.Min(_push + _avoidance.Growth, 1);
        double share = _push * support;
        Double3 away = feel.Away;
        double up = Math.Sign(velocity.Z) == Math.Sign(away.Z) && Math.Abs(velocity.Z) > _avoidance.UpSpeed ? 0 : away.Z * share * _avoidance.Up;
        Double3 aside = away with { Z = 0 };
        Double3 force = Double3.Dot(ArcHoverMath.SafeNormal(aside) * _avoidance.AsideSpeed, velocity) >= 1 ? default : aside * (share * _avoidance.Aside);
        return force with { Z = up };
    }

    private static Double3 Along(Double3 vector, Double3 up) => vector - (up * Double3.Dot(vector, up));
}
