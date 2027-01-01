using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Enemies.Gait;

/// <summary>How a move of its own carries the body of a giant, in place of its steps.</summary>
/// <param name="Turn">How it is to be turned.</param>
/// <param name="Velocity">How fast that moves it.</param>
/// <param name="Height">How high it is to be above the ground below it, or above <paramref name="Place"/> where that is lower.</param>
/// <param name="Place">What the move is for, on the ground.</param>
/// <param name="Distance">How far from there it goes, as seen from above.</param>
internal readonly record struct ArcGaitPose(Quaternion Turn, Double3 Velocity, double Height, Double3 Place, double Distance);

/// <content>
/// The stomp of a giant: it turns the leg that stomps to the target and goes as near as that needs, while the foot goes high up
/// and down onto the place. Its other legs step on as they have to.
/// </content>
internal sealed partial class ArcGaitBody
{
    // Ground for the foot is looked for from this far above a place to as far below it, in centimetres.
    private const double StompLook = 250;

    // The lower part of the leg has to fit over the place, from this far above it on, in centimetres. It then leans to the hip by this share of its length.
    private const double StompFree = 50;
    private const double StompLeans = 0.13;

    // A foot that was still on its way comes down this many seconds after the stomp broke off.
    private const double StompReturn = 2;

    // The stomp it is in, until the foot stands like the others again.
    private Stomping? _stomp;

    // The leg that stomped, until its foot stands again after its next step, and whether that has begun.
    private (int Leg, bool Steps)? _back;

    /// <inheritdoc/>
    public bool Stomps(int leg) => _stomp?.Leg == leg || _back?.Leg == leg;

    /// <inheritdoc/>
    public ArcFooting? StompAt(int leg, Double3 place) =>
        _gait.Stomp is not null && _gaits[leg].Sole == 0 && StompGround(place) is { } ground && Fits(leg, ground.Place) ? ground : null;

    /// <inheritdoc/>
    public void Stomp(int leg, ArcFooting ground, double seconds)
    {
        if (_gait.Stomp is not { } move)
        {
            return;
        }

        // The move is for a leg that turns to the right to get to its target.
        (Double3 from, Double3 to) = (_gaits[leg].At - Location, ground.Place - Location);
        bool mirrored = (from.X * to.Y) - (from.Y * to.X) < 0;
        _stomp = new Stomping(leg, _gaits[leg].At, _gaits[leg].Over(ground, Location, Turn), seconds, mirrored) { Moved = At(move.Body.Move, 0) };
        _gaits[leg].Take();
        _back = null;
    }

    /// <inheritdoc/>
    public void Redirect(int leg, ArcFooting ground)
    {
        if (_stomp is { Down: false, Ended: false } stomp && stomp.Leg == leg)
        {
            _stomp = stomp with { To = _gaits[leg].Over(ground, Location, Turn) };
        }
    }

    /// <inheritdoc/>
    public void EndStomp(int leg)
    {
        if (_stomp is not { Ended: false } stomp || stomp.Leg != leg)
        {
            return;
        }

        if (stomp.Down && _gaits[leg].Stay())
        {
            (_stomp, _back) = (null, (leg, false));
            return;
        }

        _stomp = stomp with { Ended = true };
        _gaits[leg].Return(_now, StompReturn);
    }

    private void MoveStomp(double seconds)
    {
        if (_back is { } back)
        {
            bool steps = _gaits[back.Leg].Does == ArcGaitFoot.Steps;
            _back = steps || (!back.Steps && _gaits[back.Leg].Does == ArcGaitFoot.Stands) ? (back.Leg, steps) : null;
        }

        if (_stomp is not { } stomp || _gait.Stomp is not { } move)
        {
            return;
        }

        if (stomp.Ended || _gaits[stomp.Leg].Does == ArcGaitFoot.Gone)
        {
            _stomp = _gaits[stomp.Leg].Does == ArcGaitFoot.Steps ? stomp : null;
            return;
        }

        double through = stomp.Through + (seconds / stomp.Seconds);
        through = Math.Abs(through - 1) < 1e-9 ? 1 : through;
        _stomp = stomp with { Through = through };
        Double3 at = through >= 1 ? stomp.To.End
            : stomp.From + ((stomp.To.End - stomp.From) * FloatCurve.Evaluate(move.Along, through, through)) + (ArcHoverMath.Up * FloatCurve.Evaluate(move.Height, through, 0));
        _gaits[stomp.Leg].Lead(MomentOf(_gaits[stomp.Leg], seconds), at, stomp.To);
    }

    // How the stomp carries the body now, and how far it did; null without one.
    private ArcGaitPose? Posed(double seconds)
    {
        if (_stomp is not { Ended: false } stomp || _gait.Stomp is not { } move)
        {
            return null;
        }

        double side = stomp.Mirrored ? -1 : 1;
        Quaternion leg = ArcHoverMath.FromZx(ArcHoverMath.Up, ArcHoverMath.SafeNormal2D(_gaits[stomp.Leg].Rest));
        Quaternion way = ArcHoverMath.FromZx(ArcHoverMath.Up, ArcHoverMath.SafeNormal2D(stomp.To.Place - Location));
        Quaternion turn = ArcHoverMath.Multiply(ArcHoverMath.Inverse(leg), way);
        Double3 angles = At(move.Body.Turn, stomp.Through);
        Double3 moved = At(move.Body.Move, stomp.Through);
        Double3 by = moved - stomp.Moved;
        _stomp = stomp with { Moved = moved };
        return new ArcGaitPose(
            ArcHoverMath.Multiply(turn, ArcHoverMath.FromRotator(new Rotator(angles.Y, angles.Z * side, angles.X * side))),
            ArcHoverMath.Rotate(turn, by with { Y = by.Y * side }) * (1 / seconds),
            moved.Z,
            stomp.To.Place,
            FloatCurve.Evaluate(move.Distance, stomp.Through, 0));
    }

    // Whether the lower part of a leg that stomps at a place has nothing in its way.
    private bool Fits(int leg, Double3 place)
    {
        double shin = _gaits[leg].Shin;
        Double3 above = place + (ArcHoverMath.Up * shin);
        Double3 knee = above + (ArcHoverMath.SafeNormal2D(_poses[leg].Hip - above) * (shin * StompLeans));
        Double3 from = place + (ArcHoverMath.Up * StompFree);
        Double3 way = knee - from;
        return _collision?.Raycast(from.ToVector3D(), way.Normalized().ToVector3(), way.Length(), GameCollisionChannels.Minion, CollisionComplexity.Simple) is null;
    }

    private ArcFooting? StompGround(Double3 place) => _collision is null ? new ArcFooting(place with { Z = _floor.Bottom })
        : _collision.Raycast((place + (ArcHoverMath.Up * StompLook)).ToVector3D(), (-ArcHoverMath.Up).ToVector3(), 2 * StompLook, GameCollisionChannels.Minion, CollisionComplexity.Simple)
            is { Distance: > 0 } hit ? new ArcFooting(Double3.From(hit.Point)) { Normal = Double3.From(hit.Normal), Surface = hit.Surface }
        : null;

    private static Double3 At(ArcGaitCurves curves, double time) =>
        new(FloatCurve.Evaluate(curves.X, time, 0), FloatCurve.Evaluate(curves.Y, time, 0), FloatCurve.Evaluate(curves.Z, time, 0));

    /// <summary>A stomp.</summary>
    /// <param name="Leg">The leg.</param>
    /// <param name="From">Where its end was.</param>
    /// <param name="To">Where it comes down.</param>
    /// <param name="Seconds">How long it takes to get there.</param>
    /// <param name="Mirrored">Whether it turns to the left to get to its target.</param>
    private readonly record struct Stomping(int Leg, Double3 From, ArcGaitHold To, double Seconds, bool Mirrored)
    {
        // How long it goes on, as a share of the time the foot takes to come down.
        public double Through { get; init; }

        // How far its body moved for it.
        public Double3 Moved { get; init; }

        // Whether it is over and the foot only goes back.
        public bool Ended { get; init; }

        // Whether the foot is there.
        public bool Down => Through >= 1 && !Ended;
    }
}
