using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.WalkTraining.Places;
using Ares.WalkTraining.Recording;

namespace Ares.WalkTraining.Learning;

/// <summary>How a try goes on after a decision.</summary>
internal enum WalkPupilState
{
    /// <summary>It goes on.</summary>
    Goes = 0,

    /// <summary>It fell, which ends the try.</summary>
    Fell = 1,

    /// <summary>The time is over, or the way.</summary>
    Done = 2,

    /// <summary>A new try began: what it sees has nothing to do with what it decided before.</summary>
    Began = 3,
}

/// <summary>
/// An ARC that learns to walk. It is the very body a raid would move, with the same senses, but somebody else decides for it.
/// Each step takes one decision and goes on until the next one is due.
/// </summary>
internal sealed class WalkPupil
{
    private const double StepSeconds = ArcWalking.StepSeconds;

    // It fell once it lies for so long, in seconds.
    private const double FallenSeconds = 0.3;

    // A foot that was off the ground for less than this only trembled.
    private const double LeastAirSeconds = 0.1;

    // It starts up to this far beside the way, in centimetres, and turned this far off it, in degrees.
    private const double StartAside = 60;
    private const double StartTurned = 30;

    // What it turns to on the spot is this far away, in centimetres.
    private const double FaceDistance = 2000;

    // It gets a harder ground after it came this share of what it was told to, and an easier one after less than that.
    private const double Passed = 0.8;
    private const double Failed = 0.5;

    // It gets along while it has this share of the speed it was told.
    private const double Along = 0.25;

    private readonly WalkSubject _subject;
    private readonly ArcTrainedGaits _gaits;
    private readonly WalkGroundPool _pool;
    private readonly Random _random;
    private readonly ArcWalkScratch _scratch = new();
    private readonly float[] _seen;
    private readonly float[] _felt;
    private readonly Double3[] _feet;
    private readonly double _load;
    private ArcTrainedRig _rig = null!;
    private WalkGuide _guide = null!;
    private WalkPupilState _state = WalkPupilState.Done;
    private bool _due;
    private double _time;
    private double _orderEnds;
    private double _pushAt;
    private double _speed;
    private Double3? _face;
    private double _lay;
    private double _walked;
    private double _toWalk;
    private double _stuck;
    private int _tried;
    private readonly Double3[] _left = new Double3[4];
    private readonly double[] _air = new double[4];
    private readonly double[] _strides = new double[4];

    /// <summary>Makes an ARC that learns.</summary>
    /// <param name="subject">The ARC.</param>
    /// <param name="gaits">How it senses and how strong it is; its network is not asked.</param>
    /// <param name="pool">Where it walks.</param>
    /// <param name="exercise">What it is told to do.</param>
    /// <param name="seed">Seed of everything random.</param>
    public WalkPupil(WalkSubject subject, ArcTrainedGaits gaits, WalkGroundPool pool, WalkExercise exercise, int seed)
    {
        (_subject, _gaits, _pool, _random, Exercise) = (subject, gaits, pool, new Random(seed), exercise);
        _load = subject.Frame.Masses.Sum(static mass => mass.Mass) * ArcJointedBody.Gravity;
        _feet = new Double3[subject.Frame.Limbs.Length];
        ArcWalkNetwork network = gaits.Choose(ArcTrainedGait.Walk, maimed: false).Network;
        (_seen, _felt) = (new float[network.Points * ArcTrainedWalk.PointValues], new float[network.Features]);
    }

    /// <summary>What it is told to do from the next try on.</summary>
    public WalkExercise Exercise { get; set; }

    /// <summary>The kind of hard ground it learns on, besides level ground; -1 for none. It keeps to one, so that it soon meets one as hard as it can get over.</summary>
    public int Ground { get; private set; } = -1;

    /// <summary>How hard that ground is for it, from 0 on: harder once it gets along, easier when it does not.</summary>
    public int Level { get; private set; }

    /// <summary>The kind of ground it is on now; -1 for level ground.</summary>
    public int Kind { get; private set; } = -1;

    /// <summary>What it sees now, as its network will read it.</summary>
    public ReadOnlySpan<float> Seen => _seen;

    /// <summary>What it feels now.</summary>
    public ReadOnlySpan<float> Felt => _felt;

    /// <summary>Goes on to the next decision.</summary>
    /// <param name="actions">What was decided.</param>
    /// <param name="report">Gets what happened meanwhile, on average.</param>
    /// <returns>How the try goes on.</returns>
    public WalkPupilState Step(ReadOnlySpan<float> actions, ref WalkPupilReport report)
    {
        bool begins = _state is WalkPupilState.Fell or WalkPupilState.Done;
        if (begins)
        {
            Begin();
        }
        else
        {
            actions.CopyTo(_rig.Walker.Actions);
        }

        report = default;
        Array.Clear(_strides);
        int steps = 0;
        for (_due = false; !_due; steps++)
        {
            Move(ref report);
        }

        report.Share(steps);
        for (int limb = 0; limb < _strides.Length; limb++)
        {
            report[WalkPupilNumber.FirstStride + limb] = (float)_strides[limb];
        }

        double height = _rig.Location.Z - _rig.Poses.Min(static pose => pose.Foot.Z);
        report[WalkPupilNumber.Height] = (float)((_rig.Location.Z - Footing()) / _subject.Profile.Height);
        bool lies = WalkRecorder.Lies(_subject, _rig.Turn, height) || height < _subject.Profile.Height * Exercise.Lowest || _rig.Tilt > Exercise.Steepest;
        _lay = lies ? _lay + (steps * StepSeconds) : 0;
        bool over = _time >= Exercise.Seconds || _guide.Arrived;
        bool stuck = Exercise.Patience > 0 && _stuck >= Exercise.Patience;
        _state = begins ? WalkPupilState.Began : _lay >= FallenSeconds || stuck ? WalkPupilState.Fell : over ? WalkPupilState.Done : WalkPupilState.Goes;
        if (_state is WalkPupilState.Fell or WalkPupilState.Done)
        {
            Grade();
        }

        return _state;
    }

    // How high the feet that carry it stand on average, or the lowest foot while none does: on rough ground one of them may be far below the others.
    private double Footing()
    {
        (double sum, int count) = (0, 0);
        for (int limb = 0; limb < _feet.Length; limb++)
        {
            if (_rig.Walker.Body.Touches[ArcWalkerFrame.LowerOf(limb)].Touching)
            {
                (sum, count) = (sum + _rig.Walker.Body.FootOf(limb).Z, count + 1);
            }
        }

        return count > 0 ? sum / count : _rig.Poses.Min(static pose => pose.Foot.Z);
    }

    // Goes up a level after a try that got along, and down after one that did not.
    private void Grade()
    {
        if (Kind < 0 || _tried != Level)
        {
            return;
        }

        if (_state == WalkPupilState.Done && (_guide.Arrived || _walked >= Passed * _toWalk))
        {
            Level = Math.Min(WalkGrounds.Levels - 1, Level + (_random.NextDouble() < Exercise.Climbs ? 1 : 0));
        }
        else if (_state == WalkPupilState.Fell || _walked < Failed * _toWalk)
        {
            Level = Math.Max(0, Level - 1);
        }
    }

    private void Begin()
    {
        if (Ground < 0 || Exercise.Grounds.GetValueOrDefault(WalkGroundPool.Kinds[Ground]) <= 0)
        {
            Ground = WalkGroundPool.Pick(Exercise.Grounds, _random);
            Level = Ground >= 0 && Exercise.Levels.GetValueOrDefault(WalkGroundPool.Kinds[Ground]) is { IsDefaultOrEmpty: false } levels
                ? Math.Clamp(levels[_random.Next(levels.Length)], 0, WalkGrounds.Levels - 1)
                : 0;
        }

        Kind = WalkGroundPool.IsOpen(Exercise.Grounds, _random) ? -1 : Ground;
        _tried = Level > 0 && _random.NextDouble() < Exercise.Easier ? _random.Next(Level) : Level;
        (WalkPlace place, CollisionWorld? world) = Kind < 0 ? (WalkGrounds.Open(Exercise.Bends, _random), null) : _pool.Get(Kind, _tried, _random);
        _rig = new ArcTrainedRig(_subject.Profile, _gaits, _scratch, world, null, _random.Next())
        {
            Walker =
            {
                Learns = (points, features) =>
                {
                    points.CopyTo(_seen);
                    features.CopyTo(_felt);
                    _due = true;
                },
            },
        };
        _guide = new WalkGuide(_subject, _rig, new ArcSurroundings(world, 0), place, Around(StartAside), Around(StartAside), Around(StartTurned));
        (_time, _orderEnds, _lay, _walked, _toWalk, _stuck) = (0, 0, 0, 0, 0, 0);
        _pushAt = After(Exercise.PushSeconds);
        KeepFeet();
        _feet.CopyTo(_left, 0);
        Array.Clear(_air);
    }

    private void Order()
    {
        _orderEnds = After(Exercise.OrderSeconds);
        double what = _random.NextDouble();
        (_speed, _face) = (0, null);
        if (what < Exercise.Turning)
        {
            _face = _rig.Location + (AnyWay() * FaceDistance);
        }
        else if (what >= Exercise.Turning + Exercise.Standing)
        {
            _speed = Exercise.Slowest + ((Exercise.Fastest - Exercise.Slowest) * _random.NextDouble());
        }
    }

    private void Move(ref WalkPupilReport report)
    {
        if (_time >= _orderEnds)
        {
            Order();
        }

        if (Exercise.Push > 0 && _time >= _pushAt)
        {
            _rig.Push(AnyWay() * (Exercise.Push * _random.NextDouble()));
            _pushAt = After(Exercise.PushSeconds);
        }

        (ArcStrideOrder order, double off) = _speed > 0 ? _guide.Next(_speed) : (ArcStrideOrder.Stand(_face), 0);
        Double3 before = _rig.Location;
        _rig.Step(StepSeconds, order);
        _time += StepSeconds;
        Measure(ref report, order.Place ?? _face, (_rig.Location - before) * (1 / StepSeconds), off);
        KeepFeet();
    }

    private void Measure(ref WalkPupilReport report, Double3? place, Double3 velocity, double off)
    {
        ArcJointedBody body = _rig.Walker.Body;
        Double3 way = place is { } there ? ArcHoverMath.SafeNormal2D(there - _rig.Location) : default;
        double along = _speed > 0 ? Double3.Dot(velocity, way) : (velocity with { Z = 0 }).Length();
        report[WalkPupilNumber.Wanted] += (float)_speed;
        report[WalkPupilNumber.Along] += (float)along;
        report[WalkPupilNumber.Aside] += (float)(_speed > 0 ? Double3.Dot(velocity, Double3.Cross(ArcHoverMath.Up, way)) : 0);
        report[WalkPupilNumber.Rise] += (float)velocity.Z;
        report[WalkPupilNumber.Facing] += (float)(way == default ? 1 : Double3.Dot(_rig.Ahead, way));
        report[WalkPupilNumber.Turn] += (float)_rig.Spin.Z;
        report[WalkPupilNumber.Sway] += (float)(_rig.Spin with { Z = 0 }).Length();
        report[WalkPupilNumber.Off] += (float)off;
        _walked += _speed > 0 ? Math.Max(0, along) * StepSeconds : 0;
        _toWalk += _speed * StepSeconds;

        // Grows with the time while it stands, and shrinks again as soon as it gets along.
        _stuck = _speed > 0 ? Math.Max(0, _stuck + (StepSeconds * (1 - Math.Max(0, along / (Along * _speed))))) : _stuck;

        bool scrapes = body.Touches[0].Touching;
        for (int limb = 0; limb < _feet.Length; limb++)
        {
            (double pull, double work) = body.Effort(limb);
            report[WalkPupilNumber.Pull] += (float)(pull / (StepSeconds * _load * _subject.Profile.Height));
            report[WalkPupilNumber.Work] += (float)(Math.Abs(work) / (StepSeconds * _load));
            scrapes |= body.Touches[ArcWalkerFrame.UpperOf(limb)].Touching;
            ArcTouch touch = body.Touches[ArcWalkerFrame.LowerOf(limb)];
            Stride(limb, touch.Touching, way);
            if (!touch.Touching)
            {
                continue;
            }

            double push = touch.Push.Length() / (_load * StepSeconds);
            report[WalkPupilNumber.FirstFoot + limb] += (float)push;
            report[WalkPupilNumber.Landing] += (float)Math.Pow(Math.Max(0, push - 1), 2);
            report[WalkPupilNumber.Slide] += (float)(((body.FootOf(limb) - _feet[limb]) with { Z = 0 }).Length() / StepSeconds);
        }

        report[WalkPupilNumber.Scrape] += scrapes ? 1 : 0;
    }

    // Keeps where each foot left the ground, and how full its stride is once it lands.
    private void Stride(int limb, bool touches, Double3 way)
    {
        Double3 foot = _rig.Walker.Body.FootOf(limb);
        if (!touches)
        {
            _air[limb] += StepSeconds;
            return;
        }

        if (_air[limb] >= LeastAirSeconds && _speed > 0)
        {
            _strides[limb] = Math.Clamp(Double3.Dot(foot - _left[limb], way) / (_speed * Exercise.StrideSeconds), 0, 1);
        }

        (_left[limb], _air[limb]) = (foot, 0);
    }

    private void KeepFeet()
    {
        for (int limb = 0; limb < _feet.Length; limb++)
        {
            _feet[limb] = _rig.Walker.Body.FootOf(limb);
        }
    }

    private Double3 AnyWay()
    {
        (double sine, double cosine) = Math.SinCos(_random.NextDouble() * 2 * Math.PI);
        return new Double3(cosine, sine, 0);
    }

    private double After(double seconds) => _time + (seconds * (0.5 + _random.NextDouble()));

    private double Around(double most) => ((2 * _random.NextDouble()) - 1) * most;
}
