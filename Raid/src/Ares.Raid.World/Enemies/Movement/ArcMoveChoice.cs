using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>How a giant is doing when it chooses its next move.</summary>
/// <param name="LowerLegs">How many of its lower legs are left.</param>
/// <param name="Stuck">Whether it cannot get any nearer to where it goes.</param>
internal readonly record struct ArcMoveState(int LowerLegs, bool Stuck)
{
    /// <summary>Whether it cannot go anywhere, as without any leg to stand on.</summary>
    public bool Stays { get; init; }

    /// <summary>What it chooses a place by.</summary>
    public required ArcPlaceSeeker Seeker { get; init; }
}

/// <summary>
/// Chooses what a giant does (<see cref="ArcMoves"/>). Calm or on alert it goes to a place, stands there for a while and goes to
/// the next. In combat it does the move or attack with the highest score and sees that through, whatever its target does
/// meanwhile, before it chooses again. It only chooses: its body goes to the place, and its abilities attack.
/// </summary>
/// <param name="moves">What it chooses from.</param>
/// <param name="places">Finds the places.</param>
/// <param name="body">Its body.</param>
internal sealed class ArcMoveChoice(ArcMoves moves, ArcTripPlaces places, IArcTreader body)
{
    // It gives up on a place it does not reach within this many times as long as the way takes, and this many seconds more.
    private const double LatestShare = 2;
    private const double LatestSeconds = 5;

    // An attack that has not started after this many seconds cannot.
    private const double StartSeconds = 0.5;

    // Not asked for this many seconds, it was held up.
    private const double HeldSeconds = 0.2;

    // How long it leaves a move alone that it found no place for, in seconds.
    private const double RetrySeconds = 1;

    // With fewer legs it only goes anywhere in combat.
    private const int LeastLegs = 3;

    // What it sensed this long ago it senses without a break, in seconds.
    private const double SenseBreak = 0.5;

    private readonly ArcMove _calm = new("Calm", [], []) { Trip = moves.Calm };
    private readonly ArcMove _alert = new("Alert", [], []) { Trip = moves.Alert };

    // When each move of combat ended last, and until when it is left alone, by the clock of the raid; null for one it has not done yet.
    private readonly double?[] _ended = new double?[moves.Combat.Count];
    private readonly double[] _blocked = new double[moves.Combat.Count];
    private readonly double[] _worth = new double[moves.Combat.Count];

    private readonly int[] _frontLegs = FrontLegs(body);

    // The damage it took lately, and when.
    private readonly Queue<(double At, double Damage)> _hurts = new();
    private readonly double _remembers = moves.Combat.SelectMany(static move => move.Scores.Concat(move.Factors)).Select(static score => score.Seconds).DefaultIfEmpty(0).Max();
    private double _hurtAt = double.NegativeInfinity;

    // The move of combat it looks for a place for, or null.
    private int? _looksFor;

    // The move it is on, which of those of combat it is (or -1), what of it it does and since when.
    private ArcMove? _move;
    private int _index = -1;
    private Step _step;
    private double _since;

    // When it gives up on where it goes, for how long it has faced its target, and whether its attack has started.
    private double _until;
    private double _faced;
    private bool _started;

    // For how long it still stands where it went, and slower than what that counts, in seconds.
    private double _rests;
    private double _restSpeed;

    // When it was asked last, when it looks for something to do again, its alertness and since when, and since when it has sensed someone.
    private double _last;
    private double _lookAt;
    private int _alertness = ArcAiState.Idle;
    private double _alertSince;
    private double? _sensingSince;

    // What of a move it does.
    private enum Step
    {
        Turns,
        Goes,
        Attacks,
    }

    /// <summary>The place it goes to, or null while it goes to none.</summary>
    public Double3? Goal { get; private set; }

    /// <summary>How it goes there.</summary>
    public ArcTrip? Trip => _move?.Trip;

    /// <summary>The name of the move or attack it is on, or null for none.</summary>
    public string? Doing => _move?.Name;

    /// <summary>What it has its abilities do.</summary>
    public ArcAttackChoice Attack => new(
        _move is { Attack: { } attack } && _step != Step.Turns && !_started ? attack.CapabilityId : null,
        _move is { KeepsShieldDown: true });

    /// <summary>What it asks of the raid; without, it has no attacks.</summary>
    public IArcMoveFacts? Facts { get; set; }

    /// <summary>It took damage.</summary>
    /// <param name="now">The raid clock, in seconds.</param>
    /// <param name="damage">How much.</param>
    public void Hurt(double now, double damage)
    {
        _hurtAt = now;
        if (_remembers > 0)
        {
            _hurts.Enqueue((now, damage));
        }
    }

    /// <summary>Takes note of whether its attack has started, also while that keeps it from anything else.</summary>
    public void Watch() =>
        _started |= _step != Step.Turns && _move?.Attack is { } attack && Facts?.StateOf(attack.CapabilityId) is ArcAttackState.Runs or ArcAttackState.Cools;

    /// <summary>It gives up what it is on.</summary>
    /// <param name="clock">The raid clock, in seconds.</param>
    public void Drop(double clock)
    {
        if (_index >= 0)
        {
            _ended[_index] = clock;
        }

        (_move, _index, Goal) = (null, -1, null);
        StopLooking();
    }

    /// <summary>Chooses what it does now.</summary>
    /// <param name="clock">The raid clock, in seconds.</param>
    /// <param name="perception">What it knows of its target.</param>
    /// <param name="state">How it is doing.</param>
    /// <returns>Whether it goes to <see cref="Goal"/>; otherwise it stands, turned to its target.</returns>
    public bool Next(double clock, in ArcPerception perception, in ArcMoveState state)
    {
        Watch();
        double passed = Math.Max(0, clock - _last);
        _last = clock;
        if (passed > HeldSeconds)
        {
            // Something else held it up meanwhile.
            (_until, _since, passed) = (_until + passed, _since + passed, 0);
            StopLooking();
        }

        _sensingSince = perception.TargetVisible || clock - perception.LastStimulusTime < SenseBreak ? _sensingSince ?? clock : null;
        if (perception.Alertness != _alertness)
        {
            Drop(clock);
            (_alertness, _alertSince, _rests, _lookAt) = (perception.Alertness, clock, 0, clock);
        }

        if (_move is { } move)
        {
            if (Continue(clock, passed, move, state))
            {
                return _step == Step.Goes;
            }

            (_rests, _restSpeed) = (move.Trip?.Rest ?? 0, move.Trip?.RestSpeed ?? 0);
            Drop(clock);
        }

        if (_rests > 0)
        {
            _rests -= Speed <= _restSpeed ? passed : 0;
            return false;
        }

        if (clock < _lookAt)
        {
            return false;
        }

        switch (_alertness == ArcAiState.Combat ? Choose(clock, perception, state) : Wander(clock, state))
        {
            case null:
                return false;
            case false:
                _lookAt = clock + RetrySeconds;
                return false;
            default:
                return _step == Step.Goes;
        }
    }

    private double Speed => double.Hypot(body.Velocity.X, body.Velocity.Y);

    private void StopLooking()
    {
        _looksFor = null;
        places.Stop();
    }

    private bool? Wander(double clock, in ArcMoveState state) => state.Stays || state.LowerLegs < LeastLegs ? false : Begin(clock, _alertness == ArcAiState.Idle ? _calm : _alert, -1, state);

    // Goes on with a move; false once it is over.
    private bool Continue(double clock, double passed, ArcMove move, in ArcMoveState state)
    {
        if (_step == Step.Turns)
        {
            ArcMoveTurn turn = move.Turn!;
            _faced = Faces(state.Seeker, turn.Within) ? _faced + passed : 0;
            if (_faced < turn.Hold)
            {
                if (clock - _since < turn.Timeout)
                {
                    return true;
                }

                if (!turn.Anyway)
                {
                    return false;
                }
            }

            if (move is { Trip: null, Attack: null })
            {
                return false;
            }

            (_step, _until, _since) = (move.Trip is null ? Step.Attacks : Step.Goes, _until + clock - _since, clock);
        }

        if (_step != Step.Goes)
        {
            return Attacks(clock, move.Attack!);
        }

        if (Goal is { } goal && Level(goal - state.Seeker.Ground) > move.Trip!.Arrives && !state.Stuck && clock < _until)
        {
            return true;
        }

        if (!_started || move.Attack is not { } begun)
        {
            return false;
        }

        // The attack it began on its way goes on where it stands now.
        (_step, Goal) = (Step.Attacks, null);
        return Attacks(clock, begun);
    }

    private bool Attacks(double clock, ArcMoveAttack attack)
    {
        return (Facts?.StateOf(attack.CapabilityId) ?? ArcAttackState.Unusable) switch
        {
            ArcAttackState.Runs => true,
            ArcAttackState.Cools => !attack.UntilCooling,
            ArcAttackState.Ready => !_started && clock - _since < StartSeconds,
            _ => false,
        };
    }

    // Starts on a move, unless there is no place for it or the ARC is there already; null while it looks for one.
    private bool? Begin(double clock, ArcMove move, int index, in ArcMoveState state)
    {
        Double3? goal = null;
        if (move.Trip is { } trip)
        {
            if (!places.Find(trip.Places, state.Seeker, out (Double3 Place, double Way)? place))
            {
                return null;
            }

            if (place is not { } found)
            {
                return false;
            }

            if (Level(found.Place - state.Seeker.Ground) <= trip.Arrives)
            {
                if (index >= 0)
                {
                    _ended[index] = clock;
                }

                return false;
            }

            (goal, _until) = (found.Place, clock + (LatestShare * found.Way / trip.Speed) + LatestSeconds);
        }

        (_move, _index, Goal, _since, _faced, _started) = (move, index, goal, clock, 0, false);
        _step = move.Turn is { } turn && state.LowerLegs >= turn.LeastLegs ? Step.Turns : move.Trip is null ? Step.Attacks : Step.Goes;
        return true;
    }

    // Starts on the move with the highest score, or the next best when that one leads nowhere; null while it looks for where that leads.
    private bool? Choose(double clock, in ArcPerception perception, in ArcMoveState state)
    {
        while (_hurts.TryPeek(out (double At, double Damage) oldest) && clock - oldest.At > _remembers)
        {
            _ = _hurts.Dequeue();
        }

        if (_looksFor is { } looked)
        {
            if (Begin(clock, moves.Combat[looked], looked, state) is not false and var begun)
            {
                _looksFor = begun is null ? looked : null;
                return begun;
            }

            (_looksFor, _blocked[looked]) = (null, clock + RetrySeconds);
        }

        for (int index = 0; index < _worth.Length; index++)
        {
            _worth[index] = clock >= _blocked[index] ? Worth(index, clock, perception, state) : 0;
        }

        while (Best() is { } best)
        {
            if (Begin(clock, moves.Combat[best], best, state) is not false and var begun)
            {
                _looksFor = begun is null ? best : null;
                return begun;
            }

            (_worth[best], _blocked[best]) = (0, clock + RetrySeconds);
        }

        return false;
    }

    // Of moves worth the same, one that only turns to the target comes last.
    private int? Best()
    {
        int? best = null;
        for (int index = 0; index < _worth.Length; index++)
        {
            double worth = _worth[index];
            if (worth > 0 && (best is not { } other || worth > _worth[other] || (worth >= _worth[other] && moves.Combat[other] is { Trip: null, Attack: null })))
            {
                best = index;
            }
        }

        return best;
    }

    private double Worth(int index, double clock, ArcPerception perception, ArcMoveState state)
    {
        ArcMove move = moves.Combat[index];
        if (move.Trip is not null && state.Stays)
        {
            return 0;
        }

        if (move is { Trip: null, Attack: { } attack } && Facts?.StateOf(attack.CapabilityId) != ArcAttackState.Ready)
        {
            return 0;
        }

        // That an attack can be used is a score of its own.
        double worth = move.Scores.Select(score => Score(score, index, clock, perception, state)).Append(move.Attack is null ? double.PositiveInfinity : 1).Min();
        worth = move.Factors.Aggregate(worth, (product, factor) => product * Score(factor, index, clock, perception, state));
        return double.IsFinite(worth) ? worth : 0;
    }

    private double Score(ArcMoveScore score, int move, double clock, ArcPerception perception, ArcMoveState state)
    {
        if (score.Others is { } others)
        {
            return others.Select(other => Score(other, move, clock, perception, state)).Append(0).Max();
        }

        Double3? way = state.Seeker.Target - body.Location;
        double? value = score.Measure switch
        {
            ArcMoveMeasure.Always => 0,
            ArcMoveMeasure.Distance => way?.Length() ?? double.PositiveInfinity,
            ArcMoveMeasure.LevelDistance => way is { } flat ? Level(flat) : double.PositiveInfinity,
            ArcMoveMeasure.FrontFeet => state.Seeker.Target is { } target ? FromFrontFeet(target) : double.PositiveInfinity,
            ArcMoveMeasure.Height => way?.Z ?? double.PositiveInfinity,
            ArcMoveMeasure.UpAngle => way is { } up ? Math.Atan2(up.Z, Level(up)) * 180 / Math.PI : 0,
            ArcMoveMeasure.InCombat => clock - _alertSince,
            ArcMoveMeasure.Sensing => clock - (_sensingSince ?? clock),
            ArcMoveMeasure.Unsensed => perception.TargetVisible ? 0 : clock - perception.LastStimulusTime,
            ArcMoveMeasure.Unseen => perception.TargetVisible ? 0 : clock - (perception.LastSeenTime ?? double.NegativeInfinity),
            ArcMoveMeasure.Untouched => clock - (Facts?.TouchedAt ?? double.NegativeInfinity),

            // Whoever it was: it mostly turns on them.
            ArcMoveMeasure.Unhurt => clock - _hurtAt,
            ArcMoveMeasure.SinceLast => clock - _ended[move],
            ArcMoveMeasure.LowerLegs => state.LowerLegs,
            ArcMoveMeasure.Hurt => Damage(clock - score.Seconds),
            ArcMoveMeasure.Guarded => Facts is { Guarded: true } ? 1 : 0,
            ArcMoveMeasure.ClearShot => perception.TargetVisible || Facts?.ClearTo(perception.Target) == true ? 1 : 0,
            ArcMoveMeasure.Crowd => Facts?.Crowd(perception.Target) ?? 0,
            _ => null,
        };

        // A move it has not done yet is as good as one it did long ago.
        return value is { } known ? FloatCurve.Evaluate(score.Curve, Math.Min(known, float.MaxValue), 0) : score.Measure == ArcMoveMeasure.SinceLast ? 1 : 0;
    }

    private double Damage(double from) => _hurts.Where(hurt => hurt.At >= from).Sum(static hurt => hurt.Damage);

    private double? FromFrontFeet(Double3 target)
    {
        (double sum, int feet) = (0, 0);
        foreach (int leg in _frontLegs)
        {
            if (body.Sole(leg) == 0)
            {
                (sum, feet) = (sum + (body.FootAt(leg) - target).Length(), feet + 1);
            }
        }

        // Without any it is as near as can be, as the average of nothing is 0.
        return feet > 0 ? sum / feet : 0;
    }

    private static bool Faces(in ArcPlaceSeeker self, double within) =>
        self.Target is { } target && Double3.Dot(self.Ahead, ArcHoverMath.SafeNormal2D(target - self.Ground)) >= Math.Cos(within * Math.PI / 180);

    // The foremost leg of each side.
    private static int[] FrontLegs(IArcRig body) =>
        [.. Enumerable.Range(0, body.Legs.Count).GroupBy(leg => body.Legs[leg].Rest.Y > 0).Select(side => side.MaxBy(leg => body.Legs[leg].Rest.X))];

    private static double Level(Double3 way) => double.Hypot(way.X, way.Y);
}
