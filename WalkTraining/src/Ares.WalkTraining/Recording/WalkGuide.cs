using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.WalkTraining.Places;

namespace Ares.WalkTraining.Recording;

/// <summary>Leads an ARC along the way of a place, as a raid does.</summary>
internal sealed class WalkGuide
{
    /// <summary>A walk without a network goes toward the place this far ahead on its way, in centimetres, as in a raid.</summary>
    public const double LookAhead = 200;

    // The ground is looked for from this far above a place and so far down, in centimetres: from above the highest stones there are.
    private const double LookFrom = 800;
    private const double LookDown = 1800;

    private readonly WalkSubject _subject;
    private readonly IArcRig _rig;
    private readonly ArcSurroundings _ground;
    private readonly bool _madeUp;
    private readonly ArcWay _way = new();

    /// <summary>Puts an ARC at the start of a way.</summary>
    /// <param name="subject">The ARC.</param>
    /// <param name="rig">Its body.</param>
    /// <param name="ground">What it walks on.</param>
    /// <param name="place">The place with the way.</param>
    /// <param name="along">How far before the start of the way it is put, in centimetres.</param>
    /// <param name="aside">How far beside it.</param>
    /// <param name="turned">How far it is turned off the way, in degrees.</param>
    public WalkGuide(WalkSubject subject, IArcRig rig, ArcSurroundings ground, WalkPlace place, double along, double aside, double turned)
    {
        (_subject, _rig, _ground, _madeUp) = (subject, rig, ground, place.Blocks.Count > 0);
        (Double3 first, Double3 second) = (Double3.From(place.Way[0]), Double3.From(place.Way[1]));
        Double3 ahead = ArcHoverMath.SafeNormal2D(second - first);
        Double3 start = OnGround(first + (ahead * along) + (Double3.Cross(ArcHoverMath.Up, ahead) * aside));
        rig.Place(start, (Math.Atan2(ahead.Y, ahead.X) * 180 / Math.PI) + turned);
        _way.Begin(start, [.. place.Way.Skip(1)]);
    }

    /// <summary>Whether it got to the end of the way.</summary>
    public bool Arrived => ((_rig.Ground - _way.End) with { Z = 0 }).Length() <= _subject.Profile.StopDistance;

    /// <summary>Where it is to go now.</summary>
    /// <param name="speed">How fast it is to walk, in centimetres per second.</param>
    /// <returns>What it is told, and how far it is off its way.</returns>
    public (ArcStrideOrder Order, double Off) Next(double speed)
    {
        ArcTrainedRig? trained = _rig as ArcTrainedRig;
        (Double3 place, double left, double off) = _way.Follow(_rig.Ground, trained?.LookAhead(speed) ?? LookAhead);
        double pace = trained is null ? _way.Pace(_rig.Ground, _subject.Profile.TurnRate, _subject.Profile.Acceleration, speed) : speed;

        // The way over a map's ground is at its height already, but one over made-up stones and steps is not.
        return (new ArcStrideOrder(_madeUp ? OnGround(place) : place, pace, left, null), off);
    }

    // The ground at a place, or the place itself where there is none.
    private Double3 OnGround(Double3 place) =>
        _ground.Look(place with { Z = place.Z + LookFrom }, new Double3(0, 0, -1), LookDown, out ArcSighting below) ? place with { Z = place.Z + LookFrom - below.Distance } : place;
}
