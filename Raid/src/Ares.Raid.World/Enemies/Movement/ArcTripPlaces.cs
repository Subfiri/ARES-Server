using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Navigation;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Assets;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>What a giant that chooses a place goes by.</summary>
/// <param name="Ground">Where it stands on the ground.</param>
/// <param name="Start">Where its ways start.</param>
/// <param name="Ahead">Which way it faces, level (unit).</param>
/// <param name="Home">Where it belongs.</param>
/// <param name="Target">Where it takes its target to be, on the ground, or null while it knows of none.</param>
/// <param name="TargetVelocity">How its target moved when it last saw it, in centimetres per second.</param>
internal readonly record struct ArcPlaceSeeker(Double3 Ground, Double3 Start, Double3 Ahead, Double3 Home, Double3? Target, Double3 TargetVelocity);

/// <summary>
/// Finds the places a giant goes to by its own rules (<see cref="ArcPlaces"/>): it looks at every place on the rings around
/// something, leaves out those that are none, and takes the one with the highest score that it gets to.
/// </summary>
/// <param name="sight">Tells what is in sight.</param>
/// <param name="paths">Finds ways over the map's ground for its size, or null where it goes straight.</param>
/// <param name="random">What it chooses by where any of several places will do.</param>
internal sealed class ArcTripPlaces(SightLines sight, IGroundPaths? paths, Random random)
{
    // Places at most, whatever the rings ask for, and the least they are from each other, in centimetres.
    private const int MostPlaces = 512;
    private const double LeastSpacing = 100;

    // So many of them are put on the ground in one step: all at once would take milliseconds.
    private const int PlacesAStep = 24;

    // How far above or below a place the ground may be, as in the engine, and how far to the side. How far from the ARC its own
    // ground may be, and how near a place on the ground is on it. In centimetres.
    private const double GroundReach = 1024;
    private const double SideReach = 500;
    private const double OwnReach = 300;
    private const double OnGround = 20;

    // A line of sight starts this far above the ground, which would block it otherwise, in centimetres.
    private const double OffGround = 10;

    // Of the best places, this many are looked at for a way there and a clear view.
    private const int Tries = 24;

    // So many of those in one step: each needs a way of its own.
    private const int TriesAStep = 4;

    // A point this far to a side of it tells which way that is, in centimetres.
    private const double Aside = 1000;
    private const double Tiny = 1e-6;

    private readonly List<(Double3 Place, double Score)> _places = [];
    private readonly List<double> _values = [];

    // What it is looking for and what it went by when it began, the places it has yet to put on the ground, and the ground it is on itself.
    private (ArcPlaces Rules, ArcPlaceSeeker Self, int? Piece)? _search;
    private IEnumerator<Double3>? _left;

    // Once the places are sorted, which one it tried first, and how many it tried.
    private int? _next;
    private int _tried;

    /// <summary>Looks for where to go, for a few steps where there are many places. It goes by where everything was in the first one.</summary>
    /// <param name="rules">How it finds the place.</param>
    /// <param name="self">What it goes by.</param>
    /// <param name="found">The place and how long the way there is, in centimetres; null when there is none.</param>
    /// <returns>Whether it is done; otherwise it goes on when it is asked again.</returns>
    public bool Find(ArcPlaces rules, in ArcPlaceSeeker self, out (Double3 Place, double Way)? found)
    {
        found = null;
        if (_search is not { } search || search.Rules != rules)
        {
            int? piece = null;
            if (paths is not null)
            {
                if (paths.Spot(self.Start.ToVector3D(), OwnReach, null) is not { } own)
                {
                    Stop();
                    return true;
                }

                piece = own.Piece;
            }

            Stop();
            _places.Clear();
            search = (rules, self, piece);
            _search = search;
            _left = Points(rules, self).GetEnumerator();
        }

        if (_next is null && _left is { } left && Lay(left, search.Piece))
        {
            _next = Rank(rules, search.Self);
            _tried = 0;
        }

        if (_next is not { } first)
        {
            return false;
        }

        int most = Math.Min(Tries, _places.Count);
        for (int tries = 0; _tried < most && (tries < TriesAStep || paths is null); tries++, _tried++)
        {
            Double3 place = _places[(first + _tried) % _places.Count].Place;
            double way = InSight(rules, search.Self, place) ? Way(search.Self.Start, place) : double.PositiveInfinity;
            if (!double.IsFinite(way))
            {
                continue;
            }

            Stop();
            found = (place, way);
            return true;
        }

        if (_tried < most)
        {
            return false;
        }

        Stop();
        return true;
    }

    /// <summary>It no longer looks for what it was looking for.</summary>
    public void Stop()
    {
        _left?.Dispose();
        (_left, _search, _next) = (null, null, null);
    }

    // Puts the next few places on the ground; whether those were the last.
    private bool Lay(IEnumerator<Double3> left, int? piece)
    {
        for (int laid = 0; laid < PlacesAStep || paths is null; laid++)
        {
            if (_places.Count >= MostPlaces || !left.MoveNext())
            {
                return true;
            }

            if (OnOwnGround(left.Current, piece) is { } place)
            {
                _places.Add((place, 0));
            }
        }

        return false;
    }

    // Sorts the places, the best first; which one to try first.
    private int Rank(ArcPlaces rules, in ArcPlaceSeeker self)
    {
        foreach (ArcPlaceTest test in rules.Tests.Where(static test => test.Measure != ArcPlaceMeasure.Sight))
        {
            Score(test, self);
        }

        _places.Sort(static (left, right) => right.Score.CompareTo(left.Score));
        double least = _places.Count > 0 ? _places[0].Score * (1 - rules.AnyOf) : 0;
        return rules.AnyOf > 0 ? random.Next(Math.Max(1, _places.Count(entry => entry.Score >= least))) : 0;
    }

    private static IEnumerable<Double3> Points(ArcPlaces rules, ArcPlaceSeeker self) => rules.Rings.SelectMany(ring => Points(ring, self));

    // The places of a ring, evenly apart around the way its arc points to.
    private static IEnumerable<Double3> Points(ArcPlaceRing ring, ArcPlaceSeeker self)
    {
        if (At(ring.Around, self, null) is not { } middle || At(ring.Toward, self, null) is not { } toward)
        {
            yield break;
        }

        double along = Math.Clamp(Level(self.Ground - middle) / Math.Max(ring.Span, 1), 0, 1);
        double least = FloatCurve.Evaluate(ring.Least, along, 0);
        double most = Math.Max(least, FloatCurve.Evaluate(ring.Most, along, 0));
        double arc = Math.Min(360, FloatCurve.Evaluate(ring.Arc, along, 360)) * Math.PI / 180;
        double spacing = Math.Max(LeastSpacing, FloatCurve.Evaluate(ring.Spacing, along, 0));
        int rings = (int)Math.Round((most - least) / spacing) + 1;
        Double3 way = toward - middle;
        double heading = Level(way) > 1 ? Math.Atan2(way.Y, way.X) : 0;
        bool whole = arc > (2 * Math.PI) - Tiny;
        for (int circle = 0; circle < rings; circle++)
        {
            double far = rings == 1 ? most : ArcHoverMath.Lerp(least, most, (double)circle / (rings - 1));
            int turns = Math.Max(1, (int)Math.Round(far * arc / spacing) + (whole ? 0 : 1));
            for (int turn = 0; turn < turns; turn++)
            {
                double share = whole || turns == 1 ? (double)turn / turns : ((double)turn / (turns - 1)) - 0.5;
                (double sine, double cosine) = Math.SinCos(heading + (arc * share));
                yield return middle + new Double3(cosine * far, sine * far, 0);
            }
        }
    }

    // Leaves out the places a test says are none, and adds what it finds the others worth.
    private void Score(ArcPlaceTest test, in ArcPlaceSeeker self)
    {
        ArcPlaceSeeker seeker = self;
        if (_places.Count == 0 || Value(test, seeker, _places[0].Place) is null)
        {
            // It is about a target there is none of.
            return;
        }

        _ = _places.RemoveAll(entry => Value(test, seeker, entry.Place) is { } value && (value < test.Least || value > test.Most));
        if (test.Scoring is not { } scoring || _places.Count == 0)
        {
            return;
        }

        _values.Clear();
        (double lowest, double highest) = (0, double.NegativeInfinity);
        foreach ((Double3 place, _) in _places)
        {
            double value = Value(test, self, place) ?? 0;
            _values.Add(value);
            (lowest, highest) = (Math.Min(lowest, value), Math.Max(highest, value));
        }

        (lowest, highest) = (scoring.Least ?? lowest, scoring.Most ?? highest);
        for (int index = 0; index < _places.Count; index++)
        {
            double share = highest - lowest < Tiny ? 1 : Math.Clamp((_values[index] - lowest) / (highest - lowest), 0, 1);
            _places[index] = _places[index] with { Score = _places[index].Score + (scoring.Factor * (scoring.Falls ? 1 - share : share)) };
        }
    }

    // What a test measures at a place, or null when it knows of no target to compare with.
    private static double? Value(ArcPlaceTest test, in ArcPlaceSeeker self, Double3 place)
    {
        if (test.Lines is { } lines)
        {
            return At(lines.From, self, place) is { } from && At(lines.To, self, place) is { } to && At(lines.OtherFrom, self, place) is { } otherFrom && At(lines.OtherTo, self, place) is { } otherTo
                ? Double3.Dot(ArcHoverMath.SafeNormal2D(to - from), ArcHoverMath.SafeNormal2D(otherTo - otherFrom))
                : null;
        }

        return At(test.To, self, place) is { } other ? Level(place - other) : null;
    }

    // Where something is; null for a target it does not know of.
    private static Double3? At(ArcPlacePoint point, in ArcPlaceSeeker self, Double3? place) => point.Of switch
    {
        ArcPlaceOf.Place => place,
        ArcPlaceOf.Self => self.Ground,
        ArcPlaceOf.Ahead => self.Ground + (self.Ahead * Aside),
        ArcPlaceOf.LeftOf => self.Ground + (new Double3(self.Ahead.Y, -self.Ahead.X, 0) * Aside),
        ArcPlaceOf.RightOf => self.Ground + (new Double3(-self.Ahead.Y, self.Ahead.X, 0) * Aside),
        ArcPlaceOf.Home => self.Home,
        ArcPlaceOf.Target => self.Target + ((self.TargetVelocity with { Z = 0 }) * point.Seconds),
        _ => null,
    };

    private bool InSight(ArcPlaces rules, in ArcPlaceSeeker self, Double3 place)
    {
        foreach (ArcPlaceTest test in rules.Tests)
        {
            if (test.Measure == ArcPlaceMeasure.Sight && At(test.To, self, place) is { } aim
                && !(sight.Clearness((place + (ArcHoverMath.Up * (test.Height + OffGround))).ToVector3D(), (aim + (ArcHoverMath.Up * test.AimHeight)).ToVector3D(), 0) > 0))
            {
                return false;
            }
        }

        return true;
    }

    // The ground nearest a point, if the ARC gets there.
    private Double3? OnOwnGround(Double3 point, int? piece) =>
        paths is null ? point
        : paths.Nearest(point.ToVector3D(), GroundReach) is { } near && Level(Double3.From(near) - point) <= SideReach && paths.Spot(near, OnGround, piece) is { } spot ? Double3.From(spot.Place)
        : null;

    // How long the way to a place is; infinite when there is none.
    private double Way(Double3 start, Double3 place)
    {
        if (paths is null)
        {
            return Level(place - start);
        }

        double length = 0;
        Double3 from = start;
        foreach (Double3 to in paths.Find(start.ToVector3D(), place.ToVector3D()).Select(Double3.From))
        {
            (length, from) = (length + Level(to - from), to);
        }

        return length > 0 ? length : double.PositiveInfinity;
    }

    private static double Level(Double3 way) => double.Hypot(way.X, way.Y);
}
