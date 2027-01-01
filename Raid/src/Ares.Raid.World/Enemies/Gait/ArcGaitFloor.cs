using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Enemies.Gait;

/// <summary>
/// The ground a giant thinks it is above: a plane through its feet, those that land next, the ground below its middle and the
/// highest ground ahead. It follows them slowly, so a single foot on a stone hardly moves the body.
/// </summary>
/// <param name="gait">How it walks.</param>
/// <param name="collision">The map's collision, or null for level ground.</param>
internal sealed class ArcGaitFloor(ArcGait gait, CollisionWorld? collision)
{
    // What a foot counts that lands next, and what the ground counts that was looked for.
    private const double LandingShare = 1.3;
    private const double GroundShare = 2;

    // Something the body touches from below counts this much for its height.
    private const double TouchShare = 0.1;

    // Moving less than this, it does not look ahead.
    private const double LeastWay = 0.1;

    // Where it looks for high ground, as shares of the way ahead and of the room to its sides.
    private static readonly (double Ahead, double Aside)[] s_looks = [(0, 0), (0, 1), (0, -1), (0.5, 0), (1, 0)];

    // Ground steeper than this is none it walks on.
    private static readonly double s_walkable = Math.Cos(Math.PI / 4);

    private readonly ArcGaitGround _ground = gait.Ground;
    private readonly double _reach = gait.Heights.Reach * 2;

    // The ground below its middle and the highest ahead, as it was a step ago.
    private Double3? _below;
    private Double3? _high;
    // The plane.
    private Double3 _middle;
    private Double3 _normal = ArcHoverMath.Up;

    /// <summary>The way up from the plane (unit).</summary>
    public Double3 Normal { get; private set; } = ArcHoverMath.Up;

    /// <summary>How high its middle is above the plane, in centimetres.</summary>
    public double Height { get; private set; }

    /// <summary>Whether nothing is below it.</summary>
    public bool Airborne { get; private set; } = true;

    /// <summary>The height of level ground without a map.</summary>
    public double Bottom { get; set; }

    /// <summary>Forgets the ground, as when it is put somewhere else.</summary>
    public void Clear() => (_below, _high, _normal, Normal, Airborne) = (null, null, ArcHoverMath.Up, ArcHoverMath.Up, true);

    /// <summary>Follows the ground for a step.</summary>
    /// <param name="body">Its middle.</param>
    /// <param name="ahead">The way it goes, or faces while it stands (unit).</param>
    /// <param name="landing">The feet that land next.</param>
    /// <param name="standing">Its standing feet.</param>
    /// <param name="touched">The highest place its body touches, or null.</param>
    public void Follow(Double3 body, Double3 ahead, ReadOnlySpan<ArcGaitContact> landing, ReadOnlySpan<ArcGaitContact> standing, double? touched)
    {
        if (_below is null && _high is null)
        {
            _below = Ground(body + (_normal * _reach), -_normal, 2 * _reach);
        }

        Points points = new(body, ahead, _ground);
        points.Add(_high);
        points.Add(_below);
        points.Add(landing, LandingShare);
        points.Add(standing, 1);
        if (points.Count >= 3)
        {
            (Double3 middle, Double3 normal) = points.Plane();
            (double place, double slope) = Airborne ? (1, 1) : (_ground.PlaceShare, _ground.SlopeShare);
            _middle += (middle - _middle) * place;
            _normal = ArcHoverMath.SafeNormal(_normal + ((normal - _normal) * slope));
            (Normal, Airborne) = (_normal, false);

            // Halfway between the plane right below it and square to its slope.
            Double3 below = body - (ArcHoverMath.Up * (Double3.Dot(body - _middle, Normal) / Math.Max(Normal.Z, 0.01)));
            Double3 square = body - (Normal * Double3.Dot(body - _middle, Normal));
            Height = (((below + square) * 0.5) - body).Length();
        }
        else if ((_high ?? _below) is { } ground)
        {
            (Normal, Height) = (ArcHoverMath.Up, (ground - body).Length());
        }
        else
        {
            (Normal, Height, Airborne) = (ArcHoverMath.Up, _reach, true);
        }

        if (touched is { } highest && body.Z - highest < Height)
        {
            Height = ArcHoverMath.Lerp(Height, body.Z - highest, TouchShare);
        }
    }

    /// <summary>Looks at the ground for the next step.</summary>
    /// <param name="body">Its middle.</param>
    /// <param name="velocity">Its velocity.</param>
    /// <param name="ahead">The way it goes, or default while it stands.</param>
    /// <param name="facing">Where it faces, level.</param>
    /// <param name="seconds">Length of a step.</param>
    public void Look(Double3 body, Double3 velocity, Double3 ahead, Double3 facing, double seconds)
    {
        if (collision is null)
        {
            (_below, _high) = (body with { Z = Bottom }, body with { Z = Bottom });
            return;
        }

        bool goes = ahead.Length() > LeastWay;
        Double3 way = goes ? ahead : facing;
        Double3 aside = new(-way.Y, way.X, 0);
        Double3? high = null;
        foreach ((double far, double side) in s_looks)
        {
            Double3 from = body + (way * (goes ? far * (_ground.Ahead + _ground.AroundAhead) : 0)) + (aside * (side * _ground.Around)) + (ArcHoverMath.Up * _ground.Above);
            if (collision.Raycast(from.ToVector3D(), (-ArcHoverMath.Up).ToVector3(), _ground.Above + _reach, GameCollisionChannels.Minion, CollisionComplexity.Simple) is { Distance: > 0 } found
                && found.Normal.Z >= s_walkable && (high is null || found.Point.Z > high.Value.Z))
            {
                high = Double3.From(found.Point);
            }
        }

        Double3 start = body + ((velocity - (_normal * Double3.Dot(velocity, _normal))) * (2 * seconds));
        _high = high;
        _below = collision.SweepSphere(start.ToVector3D(), (start - (_normal * _reach)).ToVector3D(), _ground.Radius, GameCollisionChannels.Minion, CollisionComplexity.Simple) is { StartPenetrating: false } hit
            ? Double3.From(hit.Point)
            : Ground(start, -_normal, _reach);
    }

    private Double3? Ground(Double3 start, Double3 way, double far)
    {
        if (collision is null)
        {
            return start with { Z = Bottom };
        }

        return collision.Raycast(start.ToVector3D(), way.ToVector3(), far, GameCollisionChannels.Minion, CollisionComplexity.Simple) is { Distance: > 0 } hit ? Double3.From(hit.Point) : null;
    }

    /// <summary>The places the plane goes through, and what each counts.</summary>
    private ref struct Points(Double3 body, Double3 ahead, ArcGaitGround ground)
    {
        private readonly Double3 _ahead = ahead with { Z = 0 };
        private Places _places;
        private Shares _shares;

        public int Count { get; private set; }

        public void Add(Double3? place)
        {
            if (place is { } found)
            {
                Add(found, GroundShare);
            }
        }

        public void Add(ReadOnlySpan<ArcGaitContact> feet, double share)
        {
            foreach (ArcGaitContact foot in feet)
            {
                double level = Map(foot.Normal.Z, ground.SteepCosine, 0, 1, ground.WallShare);
                double front = Map(Double3.Dot(_ahead, ArcHoverMath.SafeNormal2D(foot.Place - body)), 1, -1, ground.FrontShare, ground.BackShare);
                Add(foot.Place, share * level * front);
            }
        }

        public readonly (Double3 Middle, Double3 Normal) Plane()
        {
            (Double3 middle, Double3 normal, double sum) = (default, default, 0);
            for (int point = 0; point < Count; point++)
            {
                (Double3 place, double share) = (_places[point], _shares[point]);
                Double3 up = ArcHoverMath.SafeNormal(Double3.Cross(_places[(point + 1) % Count] - place, _places[(point + 2) % Count] - place));
                middle += place * share;
                normal += (up.Z < 0 ? -up : up) * share;
                sum += share;
            }

            Double3 square = ArcHoverMath.SafeNormal(normal);
            return (middle * (1 / sum), square.LengthSquared() > 0 ? square : ArcHoverMath.Up);
        }

        private void Add(Double3 place, double share)
        {
            if (Count >= Places.Most)
            {
                return;
            }

            (_places[Count], _shares[Count]) = (place, share);
            Count++;
        }

        private static double Map(double value, double from, double to, double first, double last) =>
            ArcHoverMath.Lerp(first, last, Math.Clamp((value - from) / (to - from), 0, 1));
    }

    [System.Runtime.CompilerServices.InlineArray(Most)]
    private struct Places
    {
        public const int Most = 16;

        private Double3 _first;
    }

    [System.Runtime.CompilerServices.InlineArray(Places.Most)]
    private struct Shares
    {
        private double _first;
    }
}
