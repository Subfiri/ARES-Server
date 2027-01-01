using System.Numerics;
using Ares.Raid.World.Collision;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>What a part of an ARC touched during a tick.</summary>
/// <param name="Touching">Whether it touched anything.</param>
/// <param name="Push">How hard it was pushed out of it (kg·cm/s).</param>
/// <param name="Place">Where, in the world.</param>
internal record struct ArcTouch(bool Touching, Double3 Push, Double3 Place);

/// <summary>What the parts of the ARC touch, and how it holds them.</summary>
internal sealed partial class ArcJointedBody
{
    // How many surfaces can push it at a time, and how many pushes each has: three corners, and two ways at two grips.
    private const int MostPatches = 64;
    private const int MostCorners = 3;
    private const int MostGrips = 2;
    private const int MostPatchPushes = MostCorners + (2 * MostGrips);

    // The friction of its feet, and by a guess of every other part, on any ground. Each grip holds by it with the whole push of
    // its surface, so a part that lies flat holds twice as well as one on a corner.
    private const float Friction = 0.8f;

    // The friction of the ground by itself, by a guess that it is the same everywhere: a foot that is given less holds this well.
    private const double GroundFriction = 0.7;

    // Surfaces this much farther away than a part gets in a tick are found too, in centimetres.
    private const double Reach = 8;
    private const double MostReach = 200;

    // A corner this little over a surface touches it. One that is higher comes down into the ground and is pushed out the tick
    // after, as the ARC learned it, unless it falls so fast that it would be this deep in it.
    private const double Near = 4;
    private const double MostDepth = 20;

    // Corners this little higher than the lowest one carry the part too, when they are this far from it.
    private const double Level = 2;
    private const double Apart = 2.5;

    // The share of the way to the surface that a corner gets in a tick: out of it when it is inside, and down to it at most when
    // it is over it. And the fastest it is pushed out.
    private const double Lift = 0.8;
    private const double MostLift = 500;

    // The share of what a grip slides that it is pulled back in a sweep.
    private const float GripPull = 0.8f;

    // Surfaces that face the same way: the cosine between them.
    private const double SameWay = 0.999;

    private readonly (int Feeler, Double3 Point, Double3 Normal)[] _planes;
    private readonly Patch[] _patches = new Patch[MostPatches];
    private readonly Double3[] _cornerPlaces = new Double3[MostPatches * MostCorners];
    private readonly ArcTouch[] _touches;
    private Grip[] _grips = new Grip[MostPatches];
    private Grip[] _gripsBefore = new Grip[MostPatches];
    private int _planeCount;
    private int _patchCount;
    private int _gripCount;

    /// <summary>What each body touched during the last tick.</summary>
    public ReadOnlySpan<ArcTouch> Touches => _touches;

    /// <summary>Finds the surfaces around every part that it can reach during a tick.</summary>
    private void FindSurfaces(double seconds)
    {
        _planeCount = 0;
        for (int index = 0; index < _frame.Feelers.Length; index++)
        {
            ArcFeeler feeler = _frame.Feelers[index];
            if (!Has(feeler.Body))
            {
                continue;
            }

            (Double3 from, Double3 to) = (PlaceOf(feeler.Body, feeler.From), PlaceOf(feeler.Body, feeler.To));
            double reach = Math.Min(Reach + (SpeedAt(feeler.Body, (from + to) * 0.5).Length() * seconds * 1.5), MostReach);
            foreach (SurfacePlane surface in _surroundings.Near(from, to, feeler.Radius, reach))
            {
                _planes[_planeCount++] = (index, Double3.From(surface.Point), Double3.From(surface.Normal));
            }
        }
    }

    /// <summary>Finds the corners of the parts that touch the surfaces: up to three that carry a part on each.</summary>
    private void AddContacts(double seconds)
    {
        (_grips, _gripsBefore) = (_gripsBefore, _grips);
        int before = _gripCount;
        (_patchCount, _gripCount) = (0, 0);
        for (int index = 0; index < _planeCount && _patchCount < MostPatches; index++)
        {
            (int feeler, Double3 point, Double3 normal) = _planes[index];
            (int body, _, _, _, Double3[] corners) = _frame.Feelers[feeler];
            Double3 down = ArcHoverMath.RotateInverse(_turns[body], normal);
            (int first, double low) = Lowest(corners, down);
            double height = low + Double3.Dot(_places[body] - point, normal);
            double falls = -Double3.Dot(SpeedAt(body, PlaceOf(body, corners[first])), normal) * seconds;
            if (height > Near && falls < height + MostDepth)
            {
                continue;
            }

            int from = _pushCount;
            int place = _patchCount * MostCorners;
            AddCorner(body, corners[first], point, normal, place, seconds);
            int second = Farthest(corners, down, low + Level, corners[first], default);
            if (second >= 0)
            {
                AddCorner(body, corners[second], point, normal, place + 1, seconds);
                int third = Farthest(corners, down, low + Level, corners[first], (corners[second] - corners[first]).Normalized());
                if (third >= 0)
                {
                    AddCorner(body, corners[third], point, normal, place + 2, seconds);
                }
            }

            int count = _pushCount - from;
            AddGrips(feeler, normal, _cornerPlaces.AsSpan(place, count), point, _gripsBefore.AsSpan(0, before), seconds);
            _patches[_patchCount] = new Patch(body, _patchCount, from, count, _pushCount - from - count, FrictionOf(body));
            _patchCount++;
        }
    }

    private float FrictionOf(int body) => ArcWalkerFrame.IsLower(body) && _chains[ArcWalkerFrame.LimbOf(body)].Grip is { } grip ? (float)Math.Max(grip, GroundFriction) : Friction;

    private static (int Corner, double At) Lowest(Double3[] corners, Double3 down)
    {
        (int lowest, double low) = (0, double.MaxValue);
        for (int corner = 0; corner < corners.Length; corner++)
        {
            double at = Double3.Dot(corners[corner], down);
            if (at < low)
            {
                (lowest, low) = (corner, at);
            }
        }

        return (lowest, low);
    }

    // The low corner farthest from another one, or from a line through it; -1 when none is far enough.
    private static int Farthest(Double3[] corners, Double3 down, double most, Double3 from, Double3 along)
    {
        (int farthest, double far) = (-1, Apart * Apart);
        for (int corner = 0; corner < corners.Length; corner++)
        {
            if (Double3.Dot(corners[corner], down) >= most)
            {
                continue;
            }

            Double3 away = corners[corner] - from;
            away -= along * Double3.Dot(away, along);
            if (away.LengthSquared() > far)
            {
                (farthest, far) = (corner, away.LengthSquared());
            }
        }

        return farthest;
    }

    // A corner over the ground may come down to it, one in the ground is pushed out.
    private void AddCorner(int body, Double3 corner, Double3 point, Double3 normal, int index, double seconds)
    {
        Double3 place = PlaceOf(body, corner);
        _cornerPlaces[index] = place;
        double gap = Double3.Dot(place - point, normal);
        ref ArcPush push = ref AddGround(body, normal, place);
        push.Wanted = (float)(push.Brake * Math.Min(-gap * Lift / seconds, MostLift));
        push.Settled = Math.Min(push.Wanted, 0);
        push.Least = 0;
    }

    private ref ArcPush AddGround(int body, Double3 way, Double3 place)
    {
        Double3 arm = Double3.Cross(place - _middles[body], way);
        ref ArcPush push = ref Add(body, body, way, default, arm);
        push.Brake = 1 / EaseOf(push, _ease[body]);
        push.Kept = 1;
        return ref push;
    }

    /// <summary>
    /// Holds a part that touches the ground at up to two places. It is held where it first touched, so that it does not creep,
    /// until it slides or rolls on.
    /// </summary>
    private void AddGrips(int feeler, Double3 normal, ReadOnlySpan<Double3> corners, Double3 point, ReadOnlySpan<Grip> before, double seconds)
    {
        int body = _frame.Feelers[feeler].Body;
        Grip grip = Find(feeler, normal, before);
        if (grip.Count == MostGrips && 4 * (grip.First.Own - grip.Second.Own).LengthSquared() < Spread(corners))
        {
            grip.Count = 0;
        }

        foreach (Double3 corner in corners)
        {
            if (grip.Count == MostGrips || Double3.Dot(corner - point, normal) >= Near)
            {
                continue;
            }

            Anchor anchor = new(ArcHoverMath.RotateInverse(_turns[body], corner - _places[body]), corner);
            if (grip.Count == 0)
            {
                (grip.First, grip.Count) = (anchor, 1);
            }
            else if ((corner - PlaceOf(body, grip.First.Own)).LengthSquared() > Apart * Apart)
            {
                (grip.Second, grip.Count) = (anchor, MostGrips);
            }
        }

        (grip.Feeler, grip.Normal, grip.OwnNormal) = (feeler, normal, grip.IsOld ? grip.OwnNormal : ArcHoverMath.RotateInverse(_turns[body], normal));
        (grip.IsOld, grip.Slides) = (true, false);
        _grips[_gripCount++] = grip;
        if (grip.Count == 0)
        {
            return;
        }

        Double3 speed = Double3.From(_motions[body].Along);
        Double3 side = speed - (normal * Double3.Dot(speed, normal));
        side = side.LengthSquared() > 1e-4 ? side.Normalized() : Double3.Cross(Math.Abs(normal.X) < 0.7 ? new Double3(1, 0, 0) : new Double3(0, 1, 0), normal).Normalized();
        Double3 front = Double3.Cross(normal, side);
        AddGrip(body, grip.First, side, front, seconds);
        if (grip.Count == MostGrips)
        {
            AddGrip(body, grip.Second, side, front, seconds);
        }
    }

    // What held the part in the tick before, if it still does: a new grip otherwise.
    private Grip Find(int feeler, Double3 normal, ReadOnlySpan<Grip> before)
    {
        int body = _frame.Feelers[feeler].Body;
        foreach (ref readonly Grip grip in before)
        {
            if (grip is { Slides: false, Count: > 0 } && grip.Feeler == feeler && Double3.Dot(grip.Normal, normal) > SameWay
                && Double3.Dot(ArcHoverMath.Rotate(_turns[body], grip.OwnNormal), normal) > SameWay
                && IsNear(grip.First) && (grip.Count < MostGrips || IsNear(grip.Second)))
            {
                return grip;
            }
        }

        return default;

        bool IsNear(Anchor anchor) => Math.Abs(Double3.Dot(PlaceOf(body, anchor.Own) - anchor.Place, normal)) < Apart;
    }

    private static double Spread(ReadOnlySpan<Double3> corners)
    {
        (Double3 least, Double3 most) = (corners[0], corners[0]);
        foreach (Double3 corner in corners)
        {
            (least, most) = (Double3.Min(least, corner), Double3.Max(most, corner));
        }

        return (most - least).LengthSquared();
    }

    private void AddGrip(int body, Anchor anchor, Double3 side, Double3 front, double seconds)
    {
        Double3 place = PlaceOf(body, anchor.Own);
        foreach (Double3 way in (ReadOnlySpan<Double3>)[side, front])
        {
            ref ArcPush push = ref AddGround(body, way, place);
            push.Brake *= GripPull;
            push.Wanted = (float)(push.Brake * Double3.Dot(anchor.Place - place, way) / seconds);
        }
    }

    private void Solve(in Patch patch, bool settle, bool friction)
    {
        ref ArcMotion motion = ref _motions[patch.Body];
        (Vector3 along, Vector3 around) = (motion.Along, motion.Around);
        float ease = _ease[patch.Body];
        float all = 0;
        foreach (ref ArcPush push in _pushes.AsSpan(patch.From, patch.Corners))
        {
            float speed = Vector3.Dot(push.Way, along) + Vector3.Dot(push.SecondArm, around);
            float strength = Math.Max(push.Strength + push.Wanted - (push.Brake * speed), 0);
            float more = strength - push.Strength;
            push.Strength = strength;
            all += strength;
            along += push.Way * (more * ease);
            around += push.SecondTurn * more;
            if (settle)
            {
                push.Wanted = push.Settled;
            }
        }

        if (friction && patch.Grips > 0)
        {
            float most = patch.Hold * all;
            bool slides = false;
            foreach (ref ArcPush push in _pushes.AsSpan(patch.From + patch.Corners, patch.Grips))
            {
                float speed = Vector3.Dot(push.Way, along) + Vector3.Dot(push.SecondArm, around);
                float wanted = push.Strength + push.Wanted - (push.Brake * speed);
                float strength = Math.Min(Math.Max(wanted, -most), most);
                slides |= Math.Abs(wanted) > most;
                float more = strength - push.Strength;
                push.Strength = strength;
                along += push.Way * (more * ease);
                around += push.SecondTurn * more;
                if (settle)
                {
                    push.Wanted = 0;
                }
            }

            _grips[patch.Index].Slides = slides;
        }

        (motion.Along, motion.Around) = (along, around);
    }

    // Places are summed by strength.
    private void KeepTouches()
    {
        foreach (ref readonly Patch patch in _patches.AsSpan(0, _patchCount))
        {
            for (int corner = 0; corner < patch.Corners; corner++)
            {
                ref readonly ArcPush push = ref _pushes[patch.From + corner];
                if (push.Strength <= 0)
                {
                    continue;
                }

                ref ArcTouch touch = ref _touches[patch.Body];
                Double3 place = _cornerPlaces[(patch.Index * MostCorners) + corner];
                double before = touch.Push.Length();
                touch.Push += Double3.From(push.Way) * push.Strength;
                touch.Place = touch.Touching ? touch.Place + ((place - touch.Place) * (push.Strength / (before + push.Strength))) : place;
                touch.Touching = true;
            }
        }
    }

    /// <summary>The pushes of a surface on a part: those of its corners, then those of its grips.</summary>
    private readonly record struct Patch(int Body, int Index, int From, int Corners, int Grips, float Hold);

    /// <summary>A place where the ground holds a part, in the part's space and in the world.</summary>
    private readonly record struct Anchor(Double3 Own, Double3 Place);

    /// <summary>How the ground holds a part, from tick to tick.</summary>
    private struct Grip
    {
        public int Feeler;
        public Double3 Normal;
        public Double3 OwnNormal;
        public Anchor First;
        public Anchor Second;
        public int Count;
        public bool IsOld;
        public bool Slides;
    }
}
