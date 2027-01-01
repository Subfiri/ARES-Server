using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>A way over the ground from corner to corner, and how far along it an ARC that walks it is.</summary>
internal sealed class ArcWay
{
    // How near an ARC passes a corner and how long a piece of its way after it counts as part of it (centimetres), and the
    // speed below which no corner slows it (centimetres per second).
    private const double CornerRoom = 100;
    private const double CornerLength = 300;
    private const double SlowestTurn = 100;

    private readonly List<Double3> _corners = [];

    // The corner the ARC walks to; it is on the piece that leads there.
    private int _next;

    /// <summary>Whether there is a way.</summary>
    public bool Exists => _corners.Count > 1;

    /// <summary>Where it ends.</summary>
    public Double3 End => _corners[^1];

    /// <summary>Forgets the way.</summary>
    public void Clear() => _corners.Clear();

    /// <summary>Starts on a way.</summary>
    /// <param name="from">Where the ARC is.</param>
    /// <param name="corners">The corners in order.</param>
    public void Begin(Double3 from, IReadOnlyList<Vector3D> corners)
    {
        _corners.Clear();
        _next = 1;
        if (corners.Count == 0)
        {
            return;
        }

        _corners.Add(from);
        Append(corners);
    }

    /// <summary>Goes on after the end of the way.</summary>
    /// <param name="corners">The corners that follow, in order.</param>
    public void Append(IReadOnlyList<Vector3D> corners)
    {
        // The piece it is on stays, the ones it walked are no longer needed.
        if (_next > 1)
        {
            _corners.RemoveRange(0, _next - 1);
            _next = 1;
        }

        foreach (Vector3D corner in corners)
        {
            Double3 place = Double3.From(corner);
            if (_corners.Count < 2 || Level(place - _corners[^1]) > 1)
            {
                _corners.Add(place);
            }
        }
    }

    /// <summary>Moves on along the way with the ARC.</summary>
    /// <param name="at">Where the ARC is.</param>
    /// <param name="ahead">How far ahead of it the place to walk toward is, in centimetres.</param>
    /// <returns>That place, how far it still is to the end of the way, and how far the ARC is off the way.</returns>
    public (Double3 Place, double Left, double Off) Follow(Double3 at, double ahead)
    {
        Double3 on;
        while (true)
        {
            (Double3 from, Double3 to) = (_corners[_next - 1], _corners[_next]);
            Double3 piece = (to - from) with { Z = 0 };
            double squared = piece.LengthSquared();
            double share = squared < 1 ? 1 : Math.Clamp(Double3.Dot(at - from, piece) / squared, 0, 1);
            on = from + ((to - from) * share);
            if (share < 1 || _next == _corners.Count - 1)
            {
                break;
            }

            _next++;
        }

        // Where the way doubles back, the place to walk toward stays at the corner until the ARC is there: past it, it could be
        // the very place where the ARC is, which would then never get on.
        Double3 heading = _corners[_next] - _corners[_next - 1];
        bool back = false;
        (Double3 place, double off, double left) = (on, Level(at - on), 0);
        for (int corner = _next; corner < _corners.Count; corner++)
        {
            Double3 way = _corners[corner] - (corner == _next ? on : _corners[corner - 1]);
            double length = Level(way);
            back |= (way.X * heading.X) + (way.Y * heading.Y) < 0;
            if (left < ahead && !back)
            {
                place += way * (left + length > ahead ? (ahead - left) / length : 1);
            }

            left += length;
        }

        return (place, left, off);
    }

    /// <summary>
    /// How fast an ARC may go now so that it can brake for every corner ahead: it turns no faster than it can, and still keeps
    /// near its way. Follows <see cref="Follow"/>, which tells where on its way it is.
    /// </summary>
    /// <param name="at">Where it is.</param>
    /// <param name="turnRate">How fast it turns, in degrees per second.</param>
    /// <param name="braking">How fast it slows down, in centimetres per second squared.</param>
    /// <param name="fastest">Its speed without corners, in centimetres per second.</param>
    /// <returns>The speed, at most <paramref name="fastest"/>.</returns>
    public double Pace(Double3 at, double turnRate, double braking, double fastest)
    {
        double far = Level(_corners[_next] - at);
        for (int corner = _next; corner < _corners.Count - 1 && far < fastest * fastest / (2 * braking); corner++)
        {
            // The curve that turns by this much and passes the corner this near.
            double half = Math.Sqrt(Math.Clamp((1 + Turn(corner)) / 2, 0, 1));
            double radius = CornerRoom * half / Math.Max(1 - half, 1e-6);
            double slow = Math.Max(SlowestTurn, radius * turnRate * Math.PI / 180);
            fastest = Math.Min(fastest, Math.Sqrt((slow * slow) + (2 * braking * far)));
            far += Level(_corners[corner + 1] - _corners[corner]);
        }

        return fastest;
    }

    /// <summary>How sharply the way turns soon. Follows <see cref="Follow"/>, which tells where on its way the ARC is.</summary>
    /// <param name="at">Where the ARC is.</param>
    /// <param name="ahead">How far ahead the way is compared with here, in centimetres.</param>
    /// <returns>0 when it leads the same way there, 1 when it leads aside or back.</returns>
    public double Bend(Double3 at, double ahead)
    {
        int there = _next;
        for (double far = Level(_corners[_next] - at); far < ahead && there < _corners.Count - 1; far += Level(_corners[there] - _corners[there - 1]))
        {
            there++;
        }

        (Double3 here, Double3 then) = (_corners[_next] - _corners[_next - 1], _corners[there] - _corners[there - 1]);
        double lengths = Level(here) * Level(then);
        return there == _next || lengths < 1 ? 0 : 1 - Math.Clamp(((here.X * then.X) + (here.Y * then.Y)) / lengths, 0, 1);
    }

    // The cosine of the most a way turns at a corner and soon after it: several small corners in a row are one large one.
    private double Turn(int corner)
    {
        Double3 before = _corners[corner] - _corners[corner - 1];
        (double least, double far) = (1, 0);
        for (int next = corner + 1; next < _corners.Count && far < CornerLength; next++)
        {
            Double3 after = _corners[next] - _corners[next - 1];
            double lengths = Level(before) * Level(after);
            least = lengths < 1 ? least : Math.Min(least, ((before.X * after.X) + (before.Y * after.Y)) / lengths);
            far += Level(after);
        }

        return least;
    }

    private static double Level(Double3 way) => Math.Sqrt((way.X * way.X) + (way.Y * way.Y));
}
