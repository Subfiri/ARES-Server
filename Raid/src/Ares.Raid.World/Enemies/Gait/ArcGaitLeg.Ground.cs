using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Enemies.Gait;

/// <summary>Where the foot of a giant can stand.</summary>
/// <param name="Place">The place on the ground, in world centimetres.</param>
/// <param name="Normal">The way up from it (unit).</param>
/// <param name="End">Where the end of the leg is then.</param>
/// <param name="Found">Whether there is ground.</param>
/// <param name="Surface">What the ground is made of.</param>
internal readonly record struct ArcGaitHold(Double3 Place, Double3 Normal, Double3 End, bool Found, PhysicalSurfaceType Surface);

/// <content>How it finds the ground its foot goes to: along the way the leg comes down, and then outward and under its hip.</content>
internal sealed partial class ArcGaitLeg
{
    // How much of the leg's length its foot is looked for above and below where it belongs.
    private const double AboveShare = 0.67;
    private const double BelowShare = 0.9;

    // The body may go this much farther than the leg reaches down while its foot is on its way.
    private const double MoveShare = 1.2;
    private const double MoveReach = 0.98;

    // How much shorter the way down is where the foot would come down close to its hip.
    private const double CloseShare = 0.5;

    // A body tilted from the first to the second of these (cosines) tilts its legs' way down along, if they point down this much.
    private const double TiltFrom = 0.766044;
    private const double TiltTo = 0.422618;
    private const double DownFrom = 0.1;

    // The steepest ground a foot stands square to, in degrees.
    private const double Steepest = 45;

    private static readonly double s_steepest = Math.Cos(Steepest * Math.PI / 180);

    // The ground for a foot that belongs somewhere, when the body gets there in a while.
    private ArcGaitHold Find(in ArcGaitLegMoment moment, Double3 wanted, double seconds)
    {
        Double3 hip = Hip(moment);
        Double3 place = Allowed(moment, wanted);
        Double3 outward = ArcHoverMath.SafeNormal2D(ArcHoverMath.Rotate(moment.Turn, _out));
        if (_collision is null)
        {
            return Hold(place with { Z = Bed }, ArcHoverMath.Up, outward, true, default);
        }

        double radius = _limbs.Soles[Sole ?? 0].Radius;
        double length = Stump ? _longest * 2 : _longest;
        double budget = Math.Clamp(moment.Velocity.Length() * seconds, 0, Math.Max(0, (length * BelowShare * MoveShare) - (_longest * MoveReach)));
        Double3 up = Upright(moment);

        (Double3 above, double high) = Outside((Bent(place, hip, up, _steps.BendIn), length * AboveShare * _steps.ApproachLength), place, hip, moment, budget);
        CollisionHit? hit = Sweep(place + (above * high), -above, high, radius);
        Double3 last = place;
        if (hit is null)
        {
            Double3 leave = -Bent(place, hip, up, _steps.BendOut);
            double low = Within(place, hip, leave, budget, length * BelowShare);
            hit = Sweep(place, leave, low, radius);
            last = place + (leave * low);
        }

        if (hit is null)
        {
            // Under its hip at last.
            Double3 under = hip - (up * (_longest + budget));
            Double3 way = under - last;
            if (Double3.Dot(way, up) < 0)
            {
                hit = Sweep(last, way.Normalized(), way.Length(), radius);
                last = under;
            }
        }

        if (hit is not { } ground)
        {
            return Hold(last, moment.Up, outward, false, default);
        }

        Double3 normal = Double3.From(ground.Normal);
        Double3 at = Double3.From(ground.Point);
        if (Double3.Dot(normal, moment.Up) >= s_steepest)
        {
            return Hold(at, normal, outward, true, ground.Surface);
        }

        Double3 middle = at + (normal * radius);
        normal = ArcHoverMath.RotateAngleAxis(moment.Up, Steepest, ArcHoverMath.SafeNormal(Double3.Cross(moment.Up, normal)));
        return Hold(middle - (normal * radius), normal, outward, true, ground.Surface);
    }

    /// <summary>The height of level ground without a map.</summary>
    public double Bed { get; set; }

    /// <summary>How its foot stands on some ground.</summary>
    /// <param name="ground">The ground.</param>
    /// <param name="body">The middle of the body.</param>
    /// <param name="turn">How the body is turned.</param>
    /// <returns>It.</returns>
    public ArcGaitHold Over(ArcFooting ground, Double3 body, Quaternion turn) =>
        Hold(ground.Place, ground.Normal, ArcHoverMath.SafeNormal2D(ground.Place - body - ArcHoverMath.Rotate(turn, _hip)), true, ground.Surface);

    // The end of the leg over a place on the ground.
    private ArcGaitHold Hold(Double3 place, Double3 normal, Double3 outward, bool found, PhysicalSurfaceType surface) =>
        new(place, normal, place + ArcHoverMath.Rotate(ArcHoverMath.FromZx(normal, outward), Double3.From(_limb.Footings[Sole ?? 0].Offset)), found, surface);

    // Out of where no foot comes down, such as under the body.
    private Double3 Allowed(in ArcGaitLegMoment moment, Double3 place)
    {
        foreach (ArcGaitSphere sphere in _limbs.KeepOut)
        {
            Double3 middle = moment.Body + ArcHoverMath.Rotate(moment.Turn, Double3.From(sphere.Middle));
            Double3 way = place - middle;
            if (way.LengthSquared() < sphere.Radius * sphere.Radius)
            {
                place = middle + (ArcHoverMath.SafeNormal(way) * sphere.Radius);
            }
        }

        return place;
    }

    // The way up its leg comes down along: up from the ground, or from the body when that is tilted a lot.
    private Double3 Upright(in ArcGaitLegMoment moment)
    {
        Double3 body = ArcHoverMath.Rotate(moment.Turn, ArcHoverMath.Up);
        double tilted = Math.Clamp((Double3.Dot(moment.Up, body) - TiltFrom) / (TiltTo - TiltFrom), 0, 1);
        double points = Double3.Dot(ArcHoverMath.Rotate(moment.Turn, ArcHoverMath.SafeNormal(_rest - _hip)), moment.Up);
        double share = tilted * Math.Clamp((points - DownFrom) / DownFrom, 0, 1);
        return ArcHoverMath.SafeNormal(moment.Up + ((body - moment.Up) * share));
    }

    // The way up from a place, bent toward its hip or away from it.
    private Double3 Bent(Double3 place, Double3 hip, Double3 up, double bend)
    {
        Double3 way = ArcHoverMath.SafeNormal(Level(hip - place, up) + (up * _longest));
        Double3 bent = bend <= 0 ? way - (Level(way, up) * 2) : way;
        return ArcHoverMath.SafeNormal(bent + ((up - bent) * Math.Abs(bend)));
    }

    // The way down to a place, from no nearer to its hip than the lower part of the leg needs.
    private (Double3 Way, double Length) Outside((Double3 Way, double Length) above, Double3 place, Double3 hip, in ArcGaitLegMoment moment, double budget)
    {
        Double3 up = moment.Up;
        Double3 outward = ArcHoverMath.SafeNormal(Level(ArcHoverMath.Rotate(moment.Turn, _out), up));
        Double3 start = place + (above.Way * above.Length) - hip;
        double least = (Shin * _steps.Spread) + budget;
        double off = Double3.Dot(Level(start, up), outward);
        if (off >= least)
        {
            return above;
        }

        Double3 way = hip + (outward * least) + (up * Double3.Dot(start, up)) - place;
        return (ArcHoverMath.SafeNormal(way), above.Length * ArcHoverMath.Lerp(1, CloseShare, Math.Clamp((least - off) / least, 0, 1)));
    }

    // How far the leg goes on past a place before it is stretched.
    private double Within(Double3 place, Double3 hip, Double3 way, double budget, double otherwise)
    {
        double most = _longest + budget;
        Double3 back = hip - place;
        double along = Double3.Dot(back, way);
        double inside = (along * along) - (back.LengthSquared() - (most * most));
        if (inside < 0)
        {
            return otherwise;
        }

        double root = Math.Sqrt(inside);
        return along - root > 0 ? along - root : along + root > 0 ? along + root : most;
    }

    private CollisionHit? Sweep(Double3 from, Double3 way, double length, double radius) =>
        _collision?.SweepSphere(from.ToVector3D(), (from + (way * length)).ToVector3D(), radius, GameCollisionChannels.Minion, CollisionComplexity.Simple) is { StartPenetrating: false } hit ? hit : null;

    // How much higher its foot has to go to clear the ground on its way.
    private void Clear(in ArcGaitLegMoment moment, double progress)
    {
        _lift.Clear();
        double length = (_goal.End - _from).Length();
        int places = Math.Min(Math.Min(_steps.LiftSamples, ArcGaitLift.Most), 1 + (int)Math.Ceiling(length / _steps.LiftSpacing));
        if (_collision is null || !_goal.Found || places < 3 || progress >= KeepAfter)
        {
            return;
        }

        double most = _steps.ExtraLift * _steps.PathScale;
        Double3 sole = _goal.End - _goal.Place;
        Span<(double At, double Height)> needs = stackalloc (double, double)[places];
        for (int place = 0; place < places; place++)
        {
            double at = place / (places - 1.0);
            Double3 foot = Path(moment, at) - sole;
            needs[place] = (at, place == 0 || place == places - 1
                || _collision.Raycast((foot + (moment.Up * most)).ToVector3D(), (-moment.Up).ToVector3(), most + _steps.LiftPadding, GameCollisionChannels.Minion, CollisionComplexity.Simple) is not { Distance: > 0 } hit
                ? 0
                : Math.Clamp(most - hit.Distance + _steps.LiftPadding, 0, most));
        }

        _lift.Lay(needs);
    }

    private static Double3 Level(Double3 vector, Double3 up) => vector - (up * Double3.Dot(vector, up));
}
