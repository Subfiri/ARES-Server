using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>
/// What an ARC that learned to walk feels and sees, as its networks read it. It keeps what they ask about the past: where
/// its parts were a step ago, what they touched since the last decision, the points it saw last and how long it has been
/// stuck.
/// </summary>
internal sealed class ArcWalkSenses
{
    private const int GoalValues = 4;
    private const int TouchValues = 7;
    private const double Degrees = 180 / Math.PI;

    // The units a network measures a touch and a speed in.
    private const double TouchPush = 100000;
    private const double TouchSpeed = 2000;
    private const double HalfTurn = 180;

    // The way over the ground is found with three looks down around the body, this many body lengths far.
    private const double GroundLooks = 5;

    private static readonly Double3[] s_aroundGround =
    [
        new Double3(1, 0, -1).Normalized(),
        new Double3(-Math.Sqrt(0.5), Math.Sqrt(0.5), -1).Normalized(),
        new Double3(-Math.Sqrt(0.5), -Math.Sqrt(0.5), -1).Normalized(),
    ];

    private readonly ArcJointedBody _body;
    private readonly ArcSurroundings _surroundings;
    private readonly Random _random;

    // The legs' lower parts, then their upper parts: the order the networks know.
    private readonly int[] _parts;
    private readonly Double3[] _places;
    private readonly Quaternion[] _turns;
    private readonly Double3[] _feet;
    private readonly ArcTouch[] _touches;
    private readonly (Double3 Place, Double3 Normal)[] _seen;
    private readonly double[] _goals;
    private int _room;
    private int _firstSeen;
    private int _seenCount;
    private double _stuck;
    private bool _isStuck;
    private Double3 _stuckAt;
    private double _speedSum;
    private int _speedCount;
    private double _turnStuck;
    private bool _isTurnStuck;
    private double _stuckYaw;
    private double _turnSum;
    private int _turnCount;

    /// <summary>Makes the senses of an ARC.</summary>
    /// <param name="body">Its body.</param>
    /// <param name="surroundings">What is around it.</param>
    /// <param name="walks">The ways it can walk.</param>
    /// <param name="random">Where it looks.</param>
    public ArcWalkSenses(ArcJointedBody body, ArcSurroundings surroundings, IReadOnlyList<ArcTrainedWalk> walks, Random random)
    {
        _body = body;
        _surroundings = surroundings;
        _random = random;
        int limbs = body.Limbs.Length;
        _parts = [.. Enumerable.Range(0, limbs).Select(ArcWalkerFrame.LowerOf), .. Enumerable.Range(0, limbs).Select(ArcWalkerFrame.UpperOf)];
        _places = new Double3[body.Places.Length];
        _turns = new Quaternion[body.Places.Length];
        _feet = new Double3[limbs];
        _touches = new ArcTouch[body.Places.Length];
        _seen = new (Double3, Double3)[walks.Max(walk => walk.Sight.Points)];
        _goals = new double[GoalValues * walks.Max(walk => walk.Senses.OfType<ArcGoalSense>().Select(goal => goal.Frames).DefaultIfEmpty(1).Max())];
        Remember();
    }

    /// <summary>How many values the senses of a way of walking give for a body.</summary>
    /// <param name="walk">The way of walking.</param>
    /// <param name="limbs">How many legs the ARC has.</param>
    /// <returns>The count; it differs from what the network reads when the network is for another body.</returns>
    public static int Count(ArcTrainedWalk walk, int limbs) => walk.Senses.Sum(sense => sense switch
    {
        ArcMotionSense motion => 9 + (limbs * 28) + (motion.Touches ? 1 + (2 * limbs) : 0),
        ArcTouchSense => 9 + (TouchValues * (1 + (2 * limbs))),
        ArcPaceSense pace => 1 + (pace.Way ? 3 : 0) + (pace.Facing ? 3 : 0),
        ArcBehaviorSense behavior => behavior.Behaviors.Length,
        ArcGoalSense goal => GoalValues * ((goal.Place ? goal.Frames : 0) + (goal.Focus ? 1 : 0)),
        ArcActionSense => walk.Actions,
        _ => 1,
    });

    /// <summary>Forgets how it has been doing on its way, for another way of walking.</summary>
    public void Change()
    {
        Array.Clear(_goals);
        (_isStuck, _stuck, _speedSum, _speedCount) = (false, 0, 0, 0);
        (_isTurnStuck, _turnStuck, _turnSum, _turnCount) = (false, 0, 0, 0);
    }

    /// <summary>Forgets what it saw and touched, when it is somewhere else at once.</summary>
    public void Forget()
    {
        Change();
        Array.Clear(_touches);
        (_firstSeen, _seenCount) = (0, 0);
        Remember();
    }

    /// <summary>Keeps where everything is. Call it right before the body moves.</summary>
    public void Remember()
    {
        _body.Places.CopyTo(_places);
        _body.Turns.CopyTo(_turns);
        for (int limb = 0; limb < _feet.Length; limb++)
        {
            _feet[limb] = _body.FootOf(limb);
        }
    }

    /// <summary>Feels what the body did and looks around. Call it after the body moved.</summary>
    /// <param name="walk">The way it walks.</param>
    /// <param name="goal">What it is told.</param>
    /// <param name="seconds">How long the body moved.</param>
    public void Feel(ArcTrainedWalk walk, in ArcWalkGoal goal, double seconds)
    {
        for (int body = 0; body < _touches.Length; body++)
        {
            if (_body.Touches[body].Touching)
            {
                _touches[body] = _body.Touches[body];
            }
        }

        LookAround(walk.Sight);
        foreach (ArcWalkSense sense in walk.Senses)
        {
            switch (sense)
            {
                case ArcStuckSense stuck:
                    FeelStuck(stuck, goal, seconds);
                    break;
                case ArcTurnStuckSense turning:
                    FeelTurnStuck(turning, goal, seconds);
                    break;
            }
        }
    }

    private void LookAround(ArcWalkSight sight)
    {
        if (sight.Points != _room)
        {
            // This way of walking remembers another number of points.
            (_room, _firstSeen, _seenCount) = (sight.Points, 0, 0);
        }

        Double3 up = ArcHoverMath.Rotate(_body.Turn, ArcHoverMath.Up);
        Double3 lead = (_body.Velocity - (up * Double3.Dot(_body.Velocity, up))) * sight.Lead;
        for (int look = 0; look < sight.RaysPerStep; look++)
        {
            ArcWalkCone cone = sight.Cones[_random.Next(sight.Cones.Length)];
            double around = Between(cone.LeastAround, cone.MostAround);
            double down = Between(cone.LeastDown, cone.MostDown);
            (double sine, double cosine) = Math.SinCos(down);
            Double3 way = new(sine * Math.Cos(around), sine * Math.Sin(around), cosine);
            way = ArcHoverMath.Rotate(_body.Turn, ArcHoverMath.Rotate(ArcHoverMath.FromRotator(cone.Turn), way));
            Double3 from = _body.Place + ArcHoverMath.Rotate(_body.Turn, Double3.From(cone.Offset)) + lead;
            if (!_surroundings.Look(from, way, sight.Reach, out ArcSighting seen))
            {
                continue;
            }

            (Double3, Double3) point = (from + (way * seen.Distance), seen.Normal);
            if (_seenCount < sight.Points)
            {
                _seen[_seenCount++] = point;
            }
            else
            {
                _seen[_firstSeen] = point;
                _firstSeen = (_firstSeen + 1) % sight.Points;
            }
        }

        return;

        double Between(double least, double most) => (least + ((most - least) * _random.NextDouble())) / Degrees;
    }

    // Stuck is who hardly got nearer to the goal over a second, until it is some way from there.
    private void FeelStuck(ArcStuckSense sense, in ArcWalkGoal goal, double seconds)
    {
        if (goal.Speed <= 0)
        {
            (_isStuck, _stuck, _speedSum, _speedCount) = (false, 0, 0, 0);
            return;
        }

        if (_isStuck)
        {
            _isStuck = (_stuckAt - _body.Place).Length() <= sense.Radius;
            _stuck = _isStuck ? _stuck + seconds : 0;
            return;
        }

        _speedSum += Double3.Dot(Speed(seconds), (goal.Place - _body.Place).Normalized());
        if (++_speedCount * seconds < 1 - (seconds / 2))
        {
            return;
        }

        if (_speedSum / _speedCount < sense.LeastSpeed)
        {
            (_isStuck, _stuckAt) = (true, _body.Place);
        }

        (_speedSum, _speedCount) = (0, 0);
    }

    private void FeelTurnStuck(ArcTurnStuckSense sense, in ArcWalkGoal goal, double seconds)
    {
        Double3 way = ArcHoverMath.RotateInverse(_body.Turn, goal.Focus - _body.Place).Normalized();
        if (!goal.Turning || Math.Acos(Math.Clamp(way.X, -1, 1)) * Degrees < sense.Facing)
        {
            (_isTurnStuck, _turnStuck, _turnSum, _turnCount) = (false, 0, 0, 0);
            return;
        }

        double yaw = Yaw(_body.Turn);
        if (_isTurnStuck)
        {
            _isTurnStuck = Math.Abs(Math.IEEERemainder(_stuckYaw - yaw, 360)) <= sense.Angle;
            _turnStuck = _isTurnStuck ? _turnStuck + seconds : 0;
            return;
        }

        _turnSum += Math.Abs(Math.IEEERemainder(yaw - Yaw(_turns[0]), 360)) / seconds;
        if (++_turnCount * seconds < 1 - (seconds / 2))
        {
            return;
        }

        if (_turnSum / _turnCount < sense.LeastSpeed)
        {
            (_isTurnStuck, _stuckYaw) = (true, yaw);
        }

        (_turnSum, _turnCount) = (0, 0);
    }

    private static double Yaw(Quaternion turn)
    {
        Double3 ahead = ArcHoverMath.Rotate(turn, new Double3(1, 0, 0));
        return Math.Atan2(ahead.Y, ahead.X) * Degrees;
    }

    /// <summary>Writes down everything for a decision.</summary>
    /// <param name="walk">The way it walks.</param>
    /// <param name="goal">What it is told.</param>
    /// <param name="actions">What it decided last.</param>
    /// <param name="seconds">How long the body moved since <see cref="Remember"/>.</param>
    /// <param name="features">Gets what it feels.</param>
    /// <param name="points">Gets what it sees.</param>
    public void Write(ArcTrainedWalk walk, in ArcWalkGoal goal, ReadOnlySpan<float> actions, double seconds, Span<float> features, Span<float> points)
    {
        Writer to = new(features);
        foreach (ArcWalkSense sense in walk.Senses)
        {
            switch (sense)
            {
                case ArcMotionSense motion:
                    WriteMotion(motion, walk.BodyLength, seconds, ref to);
                    break;
                case ArcTouchSense:
                    WriteTouches(walk.BodyLength, seconds, ref to);
                    break;
                case ArcPaceSense pace:
                    WritePace(pace, goal, walk.BodyLength, ref to);
                    break;
                case ArcBehaviorSense behavior:
                    foreach (string name in behavior.Behaviors)
                    {
                        to.Add(name == (goal.Turning ? ArcBehaviorSense.Turning : ArcBehaviorSense.Standing) ? 1 : 0);
                    }

                    break;
                case ArcStuckSense stuck:
                    to.Add(Math.Min(_stuck / stuck.Seconds, 1));
                    break;
                case ArcTurnStuckSense stuck:
                    to.Add(Math.Min(_turnStuck / stuck.Seconds, 1));
                    break;
                case ArcTurnPaceSense pace:
                    Double3 way = goal.Focus - _body.Place;
                    double off = Math.IEEERemainder((Math.Atan2(way.Y, way.X) * Degrees) - Yaw(_body.Turn), 360);
                    to.Add(Math.Abs(off) < pace.Facing ? 0 : Math.Sign(off) * goal.TurnSpeed / pace.MostSpeed);
                    break;
                case ArcGoalSense goals:
                    WriteGoals(goals, goal, walk.BodyLength, ref to);
                    break;
                case ArcActionSense:
                    to.Add(actions);
                    break;
                default:
                    to.Add(1);
                    break;
            }
        }

        WritePoints(walk, points);
        Array.Clear(_touches);
    }

    private Double3 Speed(double seconds) => (_body.Place - _places[0]) * (1 / seconds);

    private Quaternion TurnOfParent(int body) => ArcWalkerFrame.IsLower(body) ? _body.Turns[body - 1] : _body.Turn;

    private void WriteMotion(ArcMotionSense sense, double length, double seconds, ref Writer to)
    {
        Double3 ahead = new(1, 0, 0);
        double rate = 1 / (seconds * Math.PI);
        int limbs = _body.Limbs.Length;
        to.Add(ArcHoverMath.Rotate(_body.Turn, ArcHoverMath.Up));
        to.Add(ArcHoverMath.RotateInverse(_body.Turn, Speed(seconds)) * (1 / sense.BodySpeed));
        to.Add(ArcTurns.Between(ArcHoverMath.Rotate(_turns[0], ahead), ArcHoverMath.Rotate(_body.Turn, ahead)) * rate);

        // What belongs to a part that broke off is written as missing.
        Double3 missing = new(sense.Missing, sense.Missing, sense.Missing);
        for (int limb = 0; limb < limbs; limb++)
        {
            to.Add(_body.Limbs[limb].HasLower ? ArcHoverMath.RotateInverse(_body.Turn, _body.FootOf(limb) - _body.Place) * (1 / length) : missing);
        }

        foreach (int part in _parts)
        {
            Quaternion turn = ArcHoverMath.Multiply(ArcHoverMath.Inverse(TurnOfParent(part)), _body.Turns[part]);
            to.Add(_body.Has(part) ? ArcHoverMath.Rotate(turn, ahead) : missing);
            to.Add(_body.Has(part) ? ArcHoverMath.Rotate(turn, ArcHoverMath.Up) : missing);
        }

        foreach (int part in _parts)
        {
            Quaternion parent = TurnOfParent(part);
            to.Add(_body.Has(part)
                ? ArcTurns.Between(ArcHoverMath.RotateInverse(parent, ArcHoverMath.Rotate(_turns[part], ahead)), ArcHoverMath.RotateInverse(parent, ArcHoverMath.Rotate(_body.Turns[part], ahead))) * rate
                : missing);
        }

        double speed = 1 / (seconds * sense.PartSpeed);
        for (int limb = 0; limb < limbs; limb++)
        {
            int lower = ArcWalkerFrame.LowerOf(limb);
            to.Add(_body.Limbs[limb].HasLower ? Moved(_body.Places[lower], _places[lower]) * speed : missing);
        }

        for (int limb = 0; limb < limbs; limb++)
        {
            to.Add(_body.Limbs[limb].HasLower ? Moved(_body.FootOf(limb), _feet[limb]) * speed : missing);
        }

        if (sense.Touches)
        {
            to.Add(_touches[0].Touching ? 1 : 0);
            foreach (int part in _parts)
            {
                to.Add(!_body.Has(part) ? sense.Missing : _touches[part].Touching ? 1 : 0);
            }
        }

        for (int limb = 0; limb < limbs; limb++)
        {
            bool found = _surroundings.Look(_body.FootOf(limb), new Double3(0, 0, -1), length, out ArcSighting ground);
            to.Add(_body.Limbs[limb].HasLower ? Math.Min((found ? ground.Distance : length) / sense.FootHeight, 1) : sense.Missing);
        }

        return;

        Double3 Moved(Double3 now, Double3 before) =>
            ArcHoverMath.RotateInverse(_body.Turn, now - _body.Place) - ArcHoverMath.RotateInverse(_turns[0], before - _places[0]);
    }

    private void WriteTouches(double length, double seconds, ref Writer to)
    {
        to.Add(ArcHoverMath.RotateInverse(_body.Turn, Speed(seconds)) * (1 / TouchSpeed));
        to.Add(ArcHoverMath.RotateInverse(_body.Turn, ArcHoverMath.Up));
        to.Add(_body.Spin * (Degrees / HalfTurn));
        WriteTouch(0, length, ref to);
        foreach (int part in _parts)
        {
            WriteTouch(part, length, ref to);
        }
    }

    private void WriteTouch(int body, double length, ref Writer to)
    {
        ArcTouch touch = _touches[body];
        to.Add(touch.Touching ? 1 : 0);
        to.Add(touch.Touching ? ArcHoverMath.RotateInverse(_body.Turns[body], touch.Push) * (1 / TouchPush) : default);
        to.Add(touch.Touching ? ArcHoverMath.RotateInverse(_body.Turn, touch.Place - _body.Place) * (1 / length) : default);
    }

    private void WritePace(ArcPaceSense sense, in ArcWalkGoal goal, double length, ref Writer to)
    {
        to.Add(goal.Speed / sense.MostSpeed);
        if (sense is { Way: false, Facing: false })
        {
            return;
        }

        Double3 up = GroundUp(length * GroundLooks);
        if (sense.Way)
        {
            to.Add(Level(goal.Place));
        }

        if (sense.Facing)
        {
            to.Add(Level(goal.Focus));
        }

        return;

        Double3 Level(Double3 place)
        {
            Double3 way = place - _body.Place;
            return ArcHoverMath.RotateInverse(_body.Turn, (way - (up * Double3.Dot(way, up))).Normalized());
        }
    }

    // Which way the ground faces that the ARC stands on.
    private Double3 GroundUp(double reach)
    {
        Span<Double3> places = stackalloc Double3[s_aroundGround.Length];
        for (int look = 0; look < places.Length; look++)
        {
            if (!_surroundings.Look(_body.Place, s_aroundGround[look], reach, out ArcSighting seen))
            {
                return _surroundings.Look(_body.Place, new Double3(0, 0, -1), reach, out ArcSighting below) ? below.Normal : ArcHoverMath.Up;
            }

            places[look] = s_aroundGround[look] * seen.Distance;
        }

        Double3 up = Double3.Cross((places[0] - places[1]).Normalized(), (places[2] - places[1]).Normalized()).Normalized();
        return up.Z > 0 ? up : -up;
    }

    private void WriteGoals(ArcGoalSense sense, in ArcWalkGoal goal, double length, ref Writer to)
    {
        if (sense.Place)
        {
            // The newest place comes first.
            _goals.AsSpan(0, _goals.Length - GoalValues).CopyTo(_goals.AsSpan(GoalValues));
            (Double3 toPlace, double placeDistance) = Seen(goal.Place);
            (_goals[0], _goals[1], _goals[2], _goals[3]) = (toPlace.X, toPlace.Y, toPlace.Z, placeDistance);
            foreach (double value in _goals.AsSpan(0, GoalValues * sense.Frames))
            {
                to.Add(value);
            }
        }

        if (!sense.Focus)
        {
            return;
        }

        (Double3 toFocus, double focusDistance) = Seen(goal.Focus);
        to.Add(toFocus);
        to.Add(focusDistance);
        return;

        (Double3 Way, double Distance) Seen(Double3 place)
        {
            Double3 way = ArcHoverMath.RotateInverse(_body.Turn, place - _body.Place);
            return (way.Normalized(), Math.Min(way.Length() / (length * sense.Lengths), 1));
        }
    }

    private void WritePoints(ArcTrainedWalk walk, Span<float> points)
    {
        points.Clear();
        Writer to = new(points);
        double scale = 1 / (walk.BodyLength * walk.Sight.Lengths);
        for (int index = 0; index < _seenCount; index++)
        {
            (Double3 place, Double3 normal) = _seen[(_firstSeen + index) % walk.Sight.Points];
            Double3 away = ArcHoverMath.RotateInverse(_body.Turn, place - _body.Place) * scale;
            double length = away.Length();
            to.Add(length > 1 ? away * (1 / length) : away);
            to.Add(ArcHoverMath.RotateInverse(_body.Turn, normal));
        }
    }

    /// <summary>Writes values one after the other.</summary>
    private ref struct Writer(Span<float> values)
    {
        private readonly Span<float> _values = values;
        private int _count;

        public void Add(double value) => _values[_count++] = (float)value;

        public void Add(Double3 value)
        {
            Add(value.X);
            Add(value.Y);
            Add(value.Z);
        }

        public void Add(ReadOnlySpan<float> values)
        {
            values.CopyTo(_values[_count..]);
            _count += values.Length;
        }
    }
}
