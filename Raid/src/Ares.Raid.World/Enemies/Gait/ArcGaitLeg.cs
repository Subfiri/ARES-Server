using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Gait;

/// <summary>What the foot of a giant does.</summary>
internal enum ArcGaitFoot
{
    /// <summary>It stands and carries the body.</summary>
    Stands,

    /// <summary>It is on its way to its next place.</summary>
    Steps,

    /// <summary>It hangs, as there is no ground for it.</summary>
    Hangs,

    /// <summary>The ARC moves it itself, as in a stomp.</summary>
    Led,

    /// <summary>The leg is gone.</summary>
    Gone,
}

/// <summary>What a leg of a giant goes by in a step of the body.</summary>
/// <param name="Now">The clock of the body, in seconds.</param>
/// <param name="Seconds">Length of the step.</param>
/// <param name="Body">The middle of the body.</param>
/// <param name="Turn">How the body is turned.</param>
/// <param name="Velocity">How fast it goes along the ground.</param>
/// <param name="Spin">How it turns, in radians per second.</param>
/// <param name="Up">The way up from the ground below it (unit).</param>
/// <param name="Stands">How its legs of this kind stand.</param>
internal readonly record struct ArcGaitLegMoment(double Now, double Seconds, Double3 Body, Quaternion Turn, Double3 Velocity, Double3 Spin, Double3 Up, ArcGaitFooted Stands);

/// <summary>
/// One leg of a giant. Its foot stays where it stands until its turn in the rhythm comes and the body will need it
/// elsewhere, or until its leg does not reach there any more. Then it swings to the ground where the body will be over it halfway through its time there.
/// </summary>
internal sealed partial class ArcGaitLeg
{
    // A foot that stands lifts in the first part of its turn only.
    private const double LiftWindow = 0.5;

    // Past this much of its step, or with less time than this left, a foot keeps the place it goes to.
    private const double KeepAfter = 0.75;
    private const double KeepSeconds = 0.42;

    // The body turns at most this far in a step, in degrees.
    private const double MostTurn = 65;

    // A foot that finds no ground looks again after this many seconds. One that stands does not look for a place within this
    // share of the squared distance it steps at.
    private const double SeekSeconds = 0.15;
    private const double NearShare = 0.25;

    // A leg stretches a little less than all the way.
    private const double Stretched = 0.999;

    // The least a foot is off the ground, and what of its size it is instead.
    private const double LeastFoot = 5;
    private const double FootShare = 0.5;

    private readonly ArcGaitSteps _steps;
    private readonly ArcGaitLimbs _limbs;
    private readonly ArcGaitLimb _limb;
    private readonly CollisionWorld? _collision;
    private readonly ArcGaitLift _lift = new();
    private readonly Double3 _hip;

    // The end of the leg at rest in the body's space, the way out there, level, and the way to the hip above it.
    private Double3 _rest;
    private Double3 _out;
    private Double3 _in;

    // The length of what is below its knee, and the most of the whole leg.
    private double _longest;

    // The place it goes to or stands at, and the one it found last, for where.
    private ArcGaitHold _goal;
    private ArcGaitHold _found;
    private Double3 _wanted;

    // Where its step began, how high it goes at least, when it began and ends if it is out of turn, and whether it steps at its next turn.
    private Double3 _from;
    private double _height;
    private double _liftedAt;
    private double? _plantsAt;
    private double? _next;

    // When it looks for ground again after it found none.
    private double _seeksAt;

    /// <summary>A leg.</summary>
    /// <param name="steps">How its group steps.</param>
    /// <param name="group">Its group.</param>
    /// <param name="later">How much later than the first leg of its group it steps, as a share of the rhythm.</param>
    /// <param name="front">Whether it is one of the two front legs.</param>
    /// <param name="limbs">How the ARC's legs are built.</param>
    /// <param name="limb">How it is built.</param>
    /// <param name="collision">The map's collision, or null for level ground.</param>
    public ArcGaitLeg(ArcGaitSteps steps, int group, double later, bool front, ArcGaitLimbs limbs, ArcGaitLimb limb, CollisionWorld? collision)
    {
        (_steps, Group, Later, Front, _limbs, _limb, _collision) = (steps, group, later, front, limbs, limb, collision);
        _hip = Double3.From(limb.Hip);
        StandOn(0);
    }

    /// <summary>Its group.</summary>
    public int Group { get; }

    /// <summary>How much later than the first leg of its group it steps, as a share of the rhythm.</summary>
    public double Later { get; }

    /// <summary>Whether it is one of the two front legs.</summary>
    public bool Front { get; }

    /// <summary>Which end it stands on: its foot (0), or the next one up that is left; null once it is gone.</summary>
    public int? Sole { get; private set; }

    /// <summary>What its foot does.</summary>
    public ArcGaitFoot Does { get; private set; }

    /// <summary>Where its end is, in world centimetres.</summary>
    public Double3 At { get; private set; }

    /// <summary>Whether the lower part is gone, so that the upper one stands on its own end.</summary>
    public bool Stump { get; private set; }

    /// <summary>Where its end is at rest, in the body's space.</summary>
    public Double3 Rest => _rest;

    /// <summary>The ground it stands on or goes to.</summary>
    public ArcFooting Ground => new(_goal.Place) { Normal = _goal.Normal, Surface = _goal.Surface };

    /// <summary>Where its sole is.</summary>
    public Double3 Bottom => At - (_goal.End - _goal.Place);

    /// <summary>The length of what is below its knee.</summary>
    public double Shin { get; private set; }

    /// <summary>Whether it carries the body.</summary>
    public bool Carries => Does == ArcGaitFoot.Stands || Led;

    /// <summary>Whether it carries the body, or will in this step.</summary>
    public bool Counts => Carries || (Does == ArcGaitFoot.Steps && _goal.Found);

    /// <summary>What it does for the body.</summary>
    public ArcGaitContact Contact => new(_goal.Place, _goal.Normal, Capacity);

    /// <summary>When the step out of turn it is on began and ends, by the clock of the body, or null for any other.</summary>
    public (double From, double To)? OutOfTurn => _plantsAt is { } plants ? (_liftedAt, plants) : null;

    // Whether the ARC put it down itself where it was to go.
    private bool Led => Does == ArcGaitFoot.Led && (At - _goal.End).LengthSquared() < 1;

    private ArcGaitCapacity Capacity => Sole is { } sole ? _limbs.Soles[sole].Capacity : ArcGaitCapacity.Default;

    /// <summary>Puts it on the ground below where it belongs.</summary>
    /// <param name="moment">How the body stands.</param>
    public void Place(in ArcGaitLegMoment moment)
    {
        if (Sole is null)
        {
            return;
        }

        _lift.Clear();
        (_plantsAt, _next, _height) = (null, null, 0);
        _wanted = Belongs(moment, 0);
        _goal = _found = Find(moment, _wanted, 0);
        (At, Does) = (_goal.End, _goal.Found ? ArcGaitFoot.Stands : ArcGaitFoot.Hangs);
    }

    /// <summary>Has it step at its next turn, even if it stands well.</summary>
    /// <param name="height">How high its foot goes at least, in centimetres.</param>
    public void StepNext(double height) => _next = height;

    /// <summary>Moves it on by a step of the body.</summary>
    /// <param name="moment">How the body moves.</param>
    /// <param name="usual">Where its turn in the rhythm is.</param>
    public void Step(in ArcGaitLegMoment moment, ArcGaitTiming usual)
    {
        if (Does is ArcGaitFoot.Gone or ArcGaitFoot.Led)
        {
            return;
        }

        ArcGaitTiming timing = Timing(moment, usual);
        Seek(moment, timing);
        if (Does == ArcGaitFoot.Steps && _plantsAt is null && timing.Down && _from == At)
        {
            // It found ground again, and it is not its turn.
            Hurry(moment.Now, usual);
            timing = Timing(moment, usual);
        }

        if (Does == ArcGaitFoot.Stands)
        {
            return;
        }

        Follow(moment, timing);

        double most = _steps.Speed * Capacity.Speed * moment.Seconds;
        Double3 to = Does == ArcGaitFoot.Hangs ? _wanted : timing.Down ? _goal.End : Path(moment, timing.Progress);
        At = Reachable(moment, Toward(At, to, most));
        if (Does == ArcGaitFoot.Steps && timing.Down && (_goal.End - At).Length() <= Math.Max(most, 1) && !Overstretched(moment, _goal.End))
        {
            (At, Does) = (_goal.End, ArcGaitFoot.Stands);
        }
    }

    /// <summary>Lifts its foot for the ARC to move itself (<see cref="Lead"/>).</summary>
    public void Take()
    {
        Does = ArcGaitFoot.Led;
        _plantsAt = null;
    }

    /// <summary>Puts the foot the ARC moves itself somewhere, as far as its leg goes.</summary>
    /// <param name="moment">How the body moves.</param>
    /// <param name="end">Where its end is to be.</param>
    /// <param name="ground">The ground it goes to.</param>
    public void Lead(in ArcGaitLegMoment moment, Double3 end, ArcGaitHold ground) => (At, _goal) = (Reachable(moment, end), ground);

    /// <summary>Has a foot the ARC moved itself stay where it is, to step on from there.</summary>
    /// <returns>Whether it stands there.</returns>
    public bool Stay()
    {
        if (!Led)
        {
            return false;
        }

        (Does, _found, _wanted) = (ArcGaitFoot.Stands, _goal, _goal.Place);
        return true;
    }

    /// <summary>Has a foot the ARC moved itself go back to where the body needs it.</summary>
    /// <param name="now">The clock of the body, in seconds.</param>
    /// <param name="seconds">How long it takes.</param>
    public void Return(double now, double seconds)
    {
        (Does, _from, _height, _liftedAt, _plantsAt) = (ArcGaitFoot.Steps, At, 0, now, now + seconds);
        _goal = _goal with { Found = false };
        _lift.Clear();
    }

    /// <summary>Lets the foot of a dead one sink to the ground, as far as its leg goes.</summary>
    /// <param name="moment">How the body lies.</param>
    /// <param name="most">How far it goes at most.</param>
    public void Sink(in ArcGaitLegMoment moment, double most)
    {
        if (Sole is null)
        {
            return;
        }

        if (Does != ArcGaitFoot.Stands && !_goal.Found)
        {
            _goal = Find(moment, At, 0);
        }

        // Straight down first: what it goes to need not be below it.
        Double3 to = At with { Z = Math.Min(At.Z, _goal.End.Z) };
        (At, Does) = (Reachable(moment, Toward(At, to, most)), ArcGaitFoot.Stands);
    }

    /// <summary>Stands it on what is left of it.</summary>
    /// <param name="attached">Whether a part is still on the ARC, by its number.</param>
    /// <returns>Whether it changed.</returns>
    public bool Break(Func<int, bool> attached)
    {
        int? left = null;
        for (int sole = Sole ?? _limb.Footings.Count; left is null && sole < _limb.Footings.Count; sole++)
        {
            left = _limb.Footings[sole].Needs.All(attached) ? sole : null;
        }

        if (left == Sole)
        {
            return false;
        }

        if (left is not { } next)
        {
            (Sole, Does, _plantsAt) = (null, ArcGaitFoot.Gone, null);
            return true;
        }

        Stump = !attached(_limb.LowerPartId);
        StandOn(next);
        (Does, _next, _plantsAt) = (ArcGaitFoot.Hangs, null, null);
        _found = _goal = _goal with { Found = false };
        return true;
    }

    // Takes over the end of the leg it stands on.
    private void StandOn(int sole)
    {
        Sole = sole;
        ArcGaitFooting footing = _limb.Footings[sole];
        _rest = Double3.From(footing.Place);
        (_out, _in) = (ArcHoverMath.SafeNormal2D(_rest), (_hip - _rest) with { Z = 0 });
        Measure();
    }

    private void Measure()
    {
        ArcGaitFooting footing = _limb.Footings[Sole ?? 0];
        Double3 knee = Double3.From(_limb.Knee);
        double height = footing.Offset.Z >= LeastFoot ? footing.Offset.Z : _limbs.Soles[Sole ?? 0].Radius * FootShare;
        Shin = Stump ? height : (_rest - knee).Length();
        _longest = ((knee - _hip).Length() + Shin) * _limbs.Extension;
    }

    // Its turn in the rhythm, or the step out of turn it is on. It starts one when its leg does not reach its foot any more.
    private ArcGaitTiming Timing(in ArcGaitLegMoment moment, ArcGaitTiming usual)
    {
        if (_plantsAt is { } plants && moment.Now > plants && Does != ArcGaitFoot.Steps)
        {
            _plantsAt = null;
        }

        if (_plantsAt is null && Does == ArcGaitFoot.Stands && (usual.Down || usual.Progress >= LiftWindow) && Overstretched(moment, At))
        {
            Hurry(moment.Now, usual);
        }

        return _plantsAt is { } planted ? usual.Instead(moment.Now, _liftedAt, planted) : usual;
    }

    private void Hurry(double now, ArcGaitTiming usual) => (_liftedAt, _plantsAt) = (now, usual.Landing(now));

    // Looks for the ground its foot goes to, when it may.
    private void Seek(in ArcGaitLegMoment moment, ArcGaitTiming timing)
    {
        bool stands = Does == ArcGaitFoot.Stands;
        if (stands && (timing.Down || timing.Progress >= LiftWindow))
        {
            return;
        }

        Double3 wanted = Belongs(moment, timing.UntilMiddle);
        bool forced = stands && (_plantsAt is not null || _next is not null);
        double care = stands ? _steps.CareSquared * moment.Stands.Care * moment.Stands.Care : _steps.AdjustCareSquared;
        care *= Capacity.Stickiness * Capacity.Stickiness;

        // A place this near to the last one would not be taken anyway.
        bool lost = !stands && (!_goal.Found || (timing.Down && Overstretched(moment, _goal.End)));
        if (lost ? moment.Now < _seeksAt : !forced && LevelSquared(wanted - _wanted) < care * (stands ? NearShare : 1))
        {
            return;
        }

        _seeksAt = moment.Now + SeekSeconds;
        ArcGaitHold found = Find(moment, wanted, timing.UntilPlant);
        if (!forced && !lost && !Takes(timing, found, care))
        {
            return;
        }

        (_found, _wanted) = (found, wanted);
        if (Does != ArcGaitFoot.Steps)
        {
            (_from, _height, _next) = (At, _next ?? 0, null);
        }

        bool smooth = !stands && _goal.Found;
        Does = found.Found ? ArcGaitFoot.Steps : ArcGaitFoot.Hangs;
        _goal = smooth ? _goal : found;
        Clear(moment, timing.Progress);
    }

    // The place it goes to moves over to a new one it found. Once it has to come down it goes straight there, or it would stand in the air.
    private void Follow(in ArcGaitLegMoment moment, ArcGaitTiming timing)
    {
        if (Does == ArcGaitFoot.Steps && _found.Found && _goal.End != _found.End)
        {
            _goal = timing.Down ? _found : _found with { End = Toward(_goal.End, _found.End, _steps.AdjustSpeed * moment.Seconds) };
        }
    }

    // Whether a place it found is worth going to.
    private bool Takes(ArcGaitTiming timing, ArcGaitHold found, double care)
    {
        if (!found.Found)
        {
            return !_goal.Found;
        }

        if ((found.Place - _found.Place).LengthSquared() < care)
        {
            return false;
        }

        if (Does != ArcGaitFoot.Steps)
        {
            return true;
        }

        if (!timing.Down && (timing.Progress > KeepAfter || timing.UntilPlant < KeepSeconds))
        {
            return false;
        }

        return Gets(_goal.Place, found.Place, _steps.AdjustSpeed, timing.UntilPlant) || !Gets(_goal.Place, At, _steps.Speed, timing.UntilPlant);
    }

    private static bool Gets(Double3 from, Double3 to, double speed, double seconds) => (to - from).LengthSquared() < speed * speed * seconds * seconds;

    // Where the foot is on its way, by how far its step is.
    private Double3 Path(in ArcGaitLegMoment moment, double progress)
    {
        double share = Math.Min(1, (_goal.End - _from).Length() / _steps.PathDistance);
        double scale = share * _steps.PathScale;
        double along = ArcHoverMath.Lerp(progress, FloatCurve.Evaluate(_steps.Path.X, progress, progress), FloatCurve.Evaluate(_steps.Towards, share, 1));
        double aside = FloatCurve.Evaluate(_steps.Path.Y, progress, 0) * scale * FloatCurve.Evaluate(_steps.Outwards, share, 1);
        double high = FloatCurve.Evaluate(_steps.Path.Z, progress, 0) * Math.Max(_height, scale * FloatCurve.Evaluate(_steps.Height, share, 1));
        Double3 side = ArcHoverMath.Rotate(moment.Turn, new Double3(0, Math.Sign(_rest.Y), 0));
        return _from + ((_goal.End - _from) * along) + (side * aside) + (moment.Up * (high + _lift.At(progress)));
    }

    // Where its end belongs under the body as it will be in a while.
    private Double3 Belongs(in ArcGaitLegMoment moment, double seconds)
    {
        double speed = moment.Velocity.Length();
        double running = Math.Clamp((speed - _steps.ReachFrom) / (_steps.ReachTo - _steps.ReachFrom), 0, 1);
        Double3 heading = ArcHoverMath.SafeNormal2D(ArcHoverMath.RotateInverse(moment.Turn, moment.Velocity));
        double along = Math.Abs(Double3.Dot(_out, heading));
        double reach = ArcHoverMath.Lerp(ArcHoverMath.Lerp(1, _steps.ReachStanding, running), ArcHoverMath.Lerp(1, _steps.ReachRunning, running), along);
        Double3 end = _rest + (_in * (1 - (reach * _steps.Width * moment.Stands.Width)));

        double turned = moment.Spin.Length() * seconds;
        Double3 place = ArcHoverMath.Rotate(moment.Turn, end);
        if (turned > 0)
        {
            place = ArcHoverMath.RotateAngleAxis(place, Math.Min(turned * 180 / Math.PI, MostTurn), moment.Spin.Normalized());
        }

        return moment.Body + (moment.Velocity * seconds) + place;
    }

    // No farther from its hip than the leg stretches.
    private Double3 Reachable(in ArcGaitLegMoment moment, Double3 end)
    {
        Double3 hip = Hip(moment);
        Double3 way = end - hip;
        double far = way.Length();
        double most = _longest * Stretched;
        return Stump || far <= most ? end : hip + (way * (most / far));
    }

    private bool Overstretched(in ArcGaitLegMoment moment, Double3 end)
    {
        // A stump only points at where it stands, so it reaches a little farther.
        double most = Stump ? _longest / _limbs.Extension : _longest;
        return (end - Hip(moment)).LengthSquared() >= most * most;
    }

    private Double3 Hip(in ArcGaitLegMoment moment) => moment.Body + ArcHoverMath.Rotate(moment.Turn, _hip);

    private static Double3 Toward(Double3 from, Double3 to, double most)
    {
        Double3 way = to - from;
        double far = way.Length();
        return far <= most ? to : from + (way * (most / far));
    }

    private static double LevelSquared(Double3 way) => (way.X * way.X) + (way.Y * way.Y);
}
