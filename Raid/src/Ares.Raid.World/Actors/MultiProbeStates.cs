using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>
/// State of a raid's MultiProbe extraction points, shared by its connections. A press on a console calls a capsule, which
/// comes down to one of the console's landing spots and stands there with its pods usable. It leaves at the end of its open
/// time, or soon after the first player got in; the use of a pod puts that off for a moment. A while into its flight the
/// players on it are out of the raid and the console can call the next one, while the first still flies away. The game files
/// hold the times, but not the server's rules: the rules marked as guesses here are listed, by their numbers, in
/// docs/content-files/extraction-capsules.md.
/// </summary>
public sealed class MultiProbeStates
{
    /// <summary>Capsules of one console that can exist at once: the one it called and the one flying away.</summary>
    public const int CapsulesPerPoint = 2;

    // Keeps the landing spots apart from the raid's other draws from its seed.
    private const int SpotSalt = 0x3B0D;

    private readonly MultiProbeModel? _model;
    private readonly Func<MultiProbeCapsule, IReadOnlyList<long>> _riders;
    private readonly Random _random;
    private readonly PointCycle[] _points;
    private readonly Dictionary<long, MultiProbeDeparture> _departures = [];
    private readonly Queue<MultiProbeCapsule> _touchedDown = [];
    private int _capsules;

    /// <summary>Sets every console to its start state.</summary>
    /// <param name="model">What the points share, or null on a map without any.</param>
    /// <param name="points">The consoles.</param>
    /// <param name="seed">The raid's seed, from which the landing spots are drawn.</param>
    /// <param name="riders">The players on the outside of a leaving capsule, whom it takes too.</param>
    public MultiProbeStates(MultiProbeModel? model, ImmutableArray<MultiProbePlacement> points, int seed, Func<MultiProbeCapsule, IReadOnlyList<long>> riders)
    {
        _model = model ?? (points.IsEmpty ? null : throw new ArgumentNullException(nameof(model)));
        _riders = riders ?? throw new ArgumentNullException(nameof(riders));
        _random = new Random(seed ^ SpotSalt);
        _points = [.. points.Select(placement => new PointCycle(placement))];
    }

    private enum Step
    {
        Arrive,
        TouchDown,
        Land,
        Warn,
        UsePod,
        Depart,
        Extract,
        Remove,
    }

    /// <summary>Whether a player is downed, which decides how the open door of a pod closes behind them.</summary>
    public Func<long, bool> Downed { get; init; } = _ => false;

    /// <summary>Number of consoles.</summary>
    public int Count => _points.Length;

    /// <summary>Whether every console is shut down with no capsule left to take players: true in a raid without any.</summary>
    public bool Over => Array.TrueForAll(_points, point => point.State.State == ExtractionState.Disabled);

    /// <summary>A console's state.</summary>
    /// <param name="point">Console index.</param>
    /// <returns>The state.</returns>
    public MultiProbeConsoleState Get(int point) => _points[point].State;

    /// <summary>A console's capsule in one of its places.</summary>
    /// <param name="point">Console index.</param>
    /// <param name="place">Place, below <see cref="CapsulesPerPoint"/>.</param>
    /// <returns>The capsule, or null when there is none.</returns>
    public MultiProbeCapsule? Capsule(int point, int place) => _points[point].Capsules[place];

    /// <summary>A capsule by its number.</summary>
    /// <param name="number">Its number.</param>
    /// <returns>The capsule, or null once it is gone.</returns>
    public MultiProbeCapsule? Find(int number) => _points.SelectMany(point => point.Capsules).FirstOrDefault(capsule => capsule?.Number == number);

    /// <summary>A capsule at each spot where one can land, in the way while its pods are usable.</summary>
    public IEnumerable<Arrival> Arrivals =>
        from point in _points
        from spot in point.Placement.LandingSpots
        select new Arrival(MultiProbeClasses.CapsulePackage, spot.Location, spot.Rotation,
            () => Array.Exists(point.Capsules, capsule => capsule is { Usable: true } && capsule.Spot == spot));

    /// <summary>Whether a place is near a capsule that stands on the ground.</summary>
    /// <param name="place">The place.</param>
    /// <param name="reach">Largest distance to the capsule's landing spot, in centimetres.</param>
    /// <returns>True near one.</returns>
    public bool Near(Vector3D place, double reach) => Array.Exists(_points, point => Array.Exists(point.Capsules,
        capsule => capsule is { Usable: true } && (Double3.From(capsule.Spot.Location) - Double3.From(place)).Length() <= reach));

    /// <summary>The pod a player is in, or gets in or out of.</summary>
    /// <param name="player">User id.</param>
    /// <returns>The capsule and the pod's index, or null.</returns>
    public (MultiProbeCapsule Capsule, int Pod)? PodOf(long player)
    {
        foreach (PointCycle point in _points)
        {
            foreach (MultiProbeCapsule? capsule in point.Capsules)
            {
                for (int pod = 0; pod < (capsule?.Pods.Length ?? 0); pod++)
                {
                    if (capsule!.Pods[pod].Player == player)
                    {
                        return (capsule, pod);
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// How a player's character stands in the seat of a pod: it faces the capsule and tilts with it as it flies off, wherever
    /// the player looks.
    /// </summary>
    /// <param name="player">User id.</param>
    /// <param name="at">Server world time, in seconds.</param>
    /// <returns>The character's world rotation, or null for a player who is in no pod.</returns>
    public Quaternion? Seat(long player, double at)
    {
        if (_model is null || PodOf(player) is not var (capsule, pod) || !capsule.Pods[pod].Occupied)
        {
            return null;
        }

        Quaternion turned = ArcHoverMath.FromRotator(new Rotator(0, _model.SeatYaws[pod], 0));
        if (capsule.State == MultiProbeCapsuleState.Departing)
        {
            turned = ArcHoverMath.Multiply(ArcHoverMath.FromRotator(_model.DepartureTilt.At(at - (capsule.Timestamp - _model.DepartureSeconds))), turned);
        }

        return ArcHoverMath.Multiply(ArcHoverMath.FromRotator(capsule.Spot.Rotation), turned);
    }

    /// <summary>How a player left the raid with a capsule.</summary>
    /// <param name="player">User id.</param>
    /// <returns>The departure, or null while the player has not left with one.</returns>
    public MultiProbeDeparture? Departure(long player) => _departures.TryGetValue(player, out MultiProbeDeparture departure) ? departure : null;

    /// <summary>Whether a player left with a capsule, or is in a pod of one that is leaving.</summary>
    /// <param name="player">User id.</param>
    /// <returns>True for a player on their way out of the raid.</returns>
    public bool Leaving(long player) => _departures.ContainsKey(player)
        || (PodOf(player) is { Capsule.State: MultiProbeCapsuleState.Departing } seat && seat.Capsule.Pods[seat.Pod].Occupied);

    /// <summary>A press on a console, which calls a capsule once it has run; ignored while the console is not closed or already called.</summary>
    /// <param name="point">Console index.</param>
    /// <param name="at">Server world time of the press, in seconds.</param>
    /// <returns>Whether the call started.</returns>
    public bool Call(int point, double at)
    {
        if (!double.IsFinite(at))
        {
            return false;
        }

        Advance(at);
        PointCycle cycle = _points[point];
        if (cycle.State.Summon != CurrentInteractionState.Idle || Array.IndexOf(cycle.Capsules, null) < 0)
        {
            return false;
        }

        cycle.State = cycle.State with { PressedAt = at };
        return true;
    }

    /// <summary>A player starts to get into a pod, closed or open; ignored when it is not free or the player is at a pod already.</summary>
    /// <param name="number">The capsule's number.</param>
    /// <param name="pod">Pod index.</param>
    /// <param name="player">User id.</param>
    /// <param name="at">Server world time of the press, in seconds.</param>
    /// <returns>Whether the player started.</returns>
    public bool Enter(int number, int pod, long player, double at)
    {
        if (!double.IsFinite(at))
        {
            return false;
        }

        Advance(at);
        if (Current(number) is not { } point || PodOf(player) is not null)
        {
            return false;
        }

        MultiProbeCapsule capsule = point.Current!;
        MultiProbePodPhase? phase = capsule.Enter(pod) == CurrentInteractionState.Idle ? MultiProbePodPhase.Aligning
            : capsule.Reenter(pod) == CurrentInteractionState.Idle ? MultiProbePodPhase.Reentering
            : null;
        if (phase is not { } started)
        {
            return false;
        }

        point.SetPod(pod, capsule.Pods[pod] with { Phase = started, Since = at, Player = player });
        return true;
    }

    /// <summary>A player starts to get out of their pod; ignored while they may not.</summary>
    /// <param name="player">User id.</param>
    /// <param name="at">Server world time of the press, in seconds.</param>
    /// <returns>Whether the player started.</returns>
    public bool Abort(long player, double at)
    {
        if (!double.IsFinite(at))
        {
            return false;
        }

        Advance(at);
        if (PodOf(player) is not { } seat || Current(seat.Capsule.Number) is not { } point || seat.Capsule.Abort(seat.Pod) != CurrentInteractionState.Idle)
        {
            return false;
        }

        point.SetPod(seat.Pod, seat.Capsule.Pods[seat.Pod] with { Phase = MultiProbePodPhase.Exiting, Since = at });
        return true;
    }

    /// <summary>A player stops getting into a pod before they are in: it is free again.</summary>
    /// <param name="player">User id.</param>
    /// <param name="at">Server world time, in seconds.</param>
    /// <returns>Whether the player was getting in.</returns>
    public bool StopEntering(long player, double at)
    {
        if (!double.IsFinite(at))
        {
            return false;
        }

        Advance(at);
        if (PodOf(player) is not { } seat || Current(seat.Capsule.Number) is not { } point || seat.Capsule.Pods[seat.Pod] is not { InUse: true, Occupied: false } pod)
        {
            return false;
        }

        point.SetPod(seat.Pod, Freed(pod, at));
        point.UsedAt = at;
        return true;
    }

    /// <summary>
    /// A player is gone from their pod (dead, or out of the raid): the door opens for the others, unless the capsule is
    /// already leaving (guess 9).
    /// </summary>
    /// <param name="player">User id.</param>
    /// <param name="at">Server world time, in seconds.</param>
    public void Vacate(long player, double at)
    {
        if (!double.IsFinite(at) || StopEntering(player, at) || PodOf(player) is not { } seat || Current(seat.Capsule.Number) is not { } point)
        {
            return;
        }

        MultiProbePod pod = seat.Capsule.Pods[seat.Pod];
        point.SetPod(seat.Pod, seat.Capsule.Usable ? Left(at) : pod with { Player = null });
        point.UsedAt = at;
    }

    /// <summary>Leaves a console out of the raid: it is disabled before anyone can call it.</summary>
    /// <param name="point">Console index.</param>
    public void LeaveOut(int point)
    {
        PointCycle cycle = _points[point];
        cycle.ShutDown = true;
        cycle.State = cycle.State with { State = ExtractionState.Disabled };
    }

    /// <summary>
    /// Shuts every console down for the rest of the raid: at once when it is closed and uncalled, otherwise once the capsule
    /// it called took its players. That capsule leaves early enough to have taken them before the raid ends, whoever still
    /// uses its pods. Only the first shutdown counts.
    /// </summary>
    /// <param name="at">Server world time, in seconds.</param>
    /// <param name="raidEnds">Server world time the raid ends, in seconds.</param>
    public void ShutDown(double at, double raidEnds)
    {
        if (!double.IsFinite(at) || !double.IsFinite(raidEnds))
        {
            return;
        }

        Advance(at);
        foreach (PointCycle point in _points)
        {
            if (point.ShutDown)
            {
                continue;
            }

            point.ShutDown = true;
            point.LatestDeparture = Math.Max(at, raidEnds - (_model?.ExtractionDelaySeconds ?? 0));
            point.State = point.State switch
            {
                { State: ExtractionState.Closed, PressedAt: null } state => state with { State = ExtractionState.Disabled, ChangedAt = at },
                { State: ExtractionState.Ready } state => state with { DepartsAt = Math.Min(state.DepartsAt, point.LatestDeparture) },
                _ => point.State,
            };
        }
    }

    /// <summary>Moves the consoles and their capsules on to where the time puts them, each change at its exact time.</summary>
    /// <param name="at">Server world time, in seconds.</param>
    public void Advance(double at)
    {
        if (!double.IsFinite(at))
        {
            return;
        }

        for (int index = 0; index < _points.Length; index++)
        {
            PointCycle point = _points[index];
            while (Next(point) is var (time, step, place) && time <= at)
            {
                Take(index, point, time, step, place);
            }
        }
    }

    /// <summary>Takes the next capsule that touched down, once each. Its pods are usable a moment later.</summary>
    /// <param name="capsule">The capsule.</param>
    /// <returns>False when there is none.</returns>
    public bool TryTakeTouchdown([NotNullWhen(true)] out MultiProbeCapsule? capsule) => _touchedDown.TryDequeue(out capsule);

    // The console that called a capsule, while that one can still take players.
    private PointCycle? Current(int number) => _points.FirstOrDefault(point => point.Current?.Number == number);

    // The next change of a console, with the pod or capsule place it concerns; at no time when it waits for a player. Of two
    // changes at the same time the pod's comes before the departure.
    private (double At, Step Step, int Place) Next(PointCycle point)
    {
        (double At, Step Step, int Place) next = (double.PositiveInfinity, Step.Arrive, 0);
        if (_model is null)
        {
            return next;
        }

        MultiProbeConsoleState state = point.State;
        switch (state.State)
        {
            case ExtractionState.Closed when state.PressedAt is { } pressed:
                Earlier(_model.Summon.EndsAt(pressed), Step.Arrive, 0);
                break;
            case ExtractionState.Arriving:
                Earlier(point.TouchesDownAt, Step.TouchDown, 0);
                Earlier(state.ReadyAt, Step.Land, 0);
                break;
            case ExtractionState.Ready when point.Current is { } capsule:
                for (int pod = 0; pod < capsule.Pods.Length; pod++)
                {
                    Earlier(PodChangesAt(_model, capsule.Pods[pod]), Step.UsePod, pod);
                }

                if (capsule.State == MultiProbeCapsuleState.Arriving)
                {
                    Earlier(Math.Max(state.ReadyAt, state.DepartsAt - _model.WarningSeconds), Step.Warn, 0);
                }

                Earlier(LeavesAt(_model, point, capsule), Step.Depart, 0);
                break;
            case ExtractionState.Closing:
                Earlier(state.ChangedAt + _model.ExtractionDelaySeconds, Step.Extract, 0);
                break;
        }

        for (int place = 0; place < CapsulesPerPoint; place++)
        {
            if (place != point.Place && point.Capsules[place] is { } leaving)
            {
                Earlier(leaving.Timestamp, Step.Remove, place);
            }
        }

        return next;

        void Earlier(double at, Step step, int place)
        {
            if (at < next.At)
            {
                next = (at, step, place);
            }
        }
    }

    private static double PodChangesAt(MultiProbeModel model, MultiProbePod pod) => pod.Phase switch
    {
        MultiProbePodPhase.Aligning => model.Enter.HoldStartsAt(pod.Since),
        MultiProbePodPhase.Holding => model.Enter.EndsAt(pod.Since),
        MultiProbePodPhase.Boarding => pod.Since + model.AbortDelaySeconds,
        MultiProbePodPhase.Exiting => model.Abort.EndsAt(pod.Since),
        MultiProbePodPhase.Opening => pod.Since + model.ReenterDelaySeconds,
        MultiProbePodPhase.Reentering => model.Reenter.EndsAt(pod.Since),
        _ => double.PositiveInfinity,
    };

    // When the capsule leaves: when it is due, or a grace time after the latest use of a pod, but never later than the most
    // the uses may put it off, nor so late that the raid ends first (guesses 4 and 15).
    private static double LeavesAt(MultiProbeModel model, PointCycle point, MultiProbeCapsule capsule)
    {
        double due = point.State.DepartsAt;
        double latest = Math.Min(due + model.MaxGraceSeconds, Math.Max(due, point.LatestDeparture));
        return capsule.Pods.Any(pod => pod.InUse) ? latest : Math.Min(latest, Math.Max(due, point.UsedAt + model.GraceSeconds));
    }

    private void Take(int index, PointCycle point, double at, Step step, int place)
    {
        MultiProbeModel model = _model!;
        switch (step)
        {
            case Step.Arrive:
                Arrive(model, index, point, at);
                break;
            case Step.TouchDown:
                point.TouchesDownAt = double.PositiveInfinity;
                _touchedDown.Enqueue(point.Current!);
                break;
            case Step.Land:
                double departsAt = Math.Max(at, Math.Min(at + model.OpenSeconds, point.LatestDeparture));
                point.State = point.State with { State = ExtractionState.Ready, ChangedAt = at, DepartsAt = departsAt };
                point.Current = point.Current! with { Usable = true };
                break;
            case Step.Warn:
                point.Current = point.Current! with { State = MultiProbeCapsuleState.Warning, Timestamp = at };
                break;
            case Step.UsePod:
                UsePod(model, point, place, at);
                break;
            case Step.Depart:
                Depart(model, point, at);
                break;
            case Step.Extract:
                Extract(index, point, at);
                break;
            case Step.Remove:
                point.Capsules[place] = null;
                break;
        }
    }

    // The call's press has run: the capsule starts to come down to a spot where no other one of this console stands (guesses 1
    // and 2).
    private void Arrive(MultiProbeModel model, int index, PointCycle point, double at)
    {
        ImmutableArray<MultiProbeLandingSpot> spots = point.Placement.LandingSpots;
        int taken = Array.Find(point.Capsules, capsule => capsule is not null) is { } other && spots.Length > 1 ? spots.IndexOf(other.Spot) : -1;
        int pick = _random.Next(taken < 0 ? spots.Length : spots.Length - 1);
        MultiProbeLandingSpot spot = spots[taken >= 0 && pick >= taken ? pick + 1 : pick];
        double readyAt = at + model.ArrivalDelaySeconds + model.ArrivalSeconds;
        MultiProbeCapsule capsule = new(_capsules++, index, spot, MultiProbeCapsuleState.Arriving, readyAt, false,
            [.. Enumerable.Repeat(new MultiProbePod(MultiProbePodPhase.Closed, 0, null, MultiProbeDoorAnimation.None), MultiProbeClasses.Pods)]);
        point.Place = Array.IndexOf(point.Capsules, null);
        point.Current = capsule;
        point.Boarded = false;
        point.UsedAt = double.NegativeInfinity;
        point.TouchesDownAt = readyAt - Math.Max(model.ArrivalSeconds - MultiProbeDefaults.TouchdownSeconds, 0);
        point.State = new MultiProbeConsoleState(ExtractionState.Arriving, at, null, capsule.Number, Compass.Direction(point.Placement.Location, spot.Location), readyAt);
    }

    private void UsePod(MultiProbeModel model, PointCycle point, int index, double at)
    {
        MultiProbePod pod = point.Current!.Pods[index];
        switch (pod.Phase)
        {
            case MultiProbePodPhase.Aligning:
                point.SetPod(index, pod with { Phase = MultiProbePodPhase.Holding });
                break;
            case MultiProbePodPhase.Holding:
                Board(MultiProbeDoorAnimation.EnterCycle);
                break;
            case MultiProbePodPhase.Reentering:
                Board(pod.Player is { } player && Downed(player) ? MultiProbeDoorAnimation.CloseFromOpenDbno : MultiProbeDoorAnimation.CloseFromOpen);
                break;
            case MultiProbePodPhase.Boarding:
                point.SetPod(index, pod with { Phase = MultiProbePodPhase.Inside });
                break;
            case MultiProbePodPhase.Exiting:
                point.SetPod(index, Left(at));
                point.UsedAt = at;
                break;
            case MultiProbePodPhase.Opening:
                point.SetPod(index, pod with { Phase = MultiProbePodPhase.Open });
                break;
        }

        return;

        // The door moves now, not at the press (guess 8), and the first player in brings the departure forward (guess 3).
        void Board(MultiProbeDoorAnimation door)
        {
            point.SetPod(index, pod with { Phase = MultiProbePodPhase.Boarding, Since = at, Door = door });
            point.UsedAt = at;
            if (point.Boarded)
            {
                return;
            }

            point.Boarded = true;
            point.State = point.State with { DepartsAt = Math.Min(point.State.DepartsAt, at + model.EarlyDepartureSeconds) };
        }
    }

    // The capsule starts to leave. Whoever was still getting in stays behind; whoever was getting out stays in (guess 5).
    private static void Depart(MultiProbeModel model, PointCycle point, double at)
    {
        MultiProbeCapsule capsule = point.Current!;
        point.Current = capsule with
        {
            State = MultiProbeCapsuleState.Departing,
            Timestamp = at + model.DepartureSeconds,
            Usable = false,
            Pods = [.. capsule.Pods.Select(pod => pod switch
            {
                { InUse: true, Occupied: false } => Freed(pod, at),
                { Phase: MultiProbePodPhase.Exiting } => pod with { Phase = MultiProbePodPhase.Inside },
                _ => pod,
            })],
        };
        point.State = point.State with { State = ExtractionState.Closing, ChangedAt = at };
    }

    // The players in the pods and on the outside are out of the raid; the capsule flies on without a console, which can call
    // the next one (guess 6).
    private void Extract(int index, PointCycle point, double at)
    {
        MultiProbeCapsule capsule = point.Current!;
        foreach (MultiProbePod pod in capsule.Pods)
        {
            if (pod is { Occupied: true, Player: { } player })
            {
                _departures.TryAdd(player, new MultiProbeDeparture(index, at));
            }
        }

        foreach (long rider in _riders(capsule))
        {
            _departures.TryAdd(rider, new MultiProbeDeparture(index, at));
        }

        point.Place = -1;
        point.State = point.State with { State = point.ShutDown ? ExtractionState.Disabled : ExtractionState.Closed, ChangedAt = at, Capsule = null };
    }

    // A pod whose player stopped getting in: as it was before.
    private static MultiProbePod Freed(MultiProbePod pod, double at) => pod with
    {
        Phase = pod.Phase == MultiProbePodPhase.Reentering ? MultiProbePodPhase.Open : MultiProbePodPhase.Closed,
        Since = at,
        Player = null,
    };

    // A pod whose player is out.
    private static MultiProbePod Left(double at) => new(MultiProbePodPhase.Opening, at, null, MultiProbeDoorAnimation.HoldOpen);

    // One console with the capsules it called.
    private sealed class PointCycle(MultiProbePlacement placement)
    {
        public MultiProbePlacement Placement { get; } = placement;

        public MultiProbeConsoleState State { get; set; } = new(ExtractionState.Closed, 0);

        public MultiProbeCapsule?[] Capsules { get; } = new MultiProbeCapsule?[CapsulesPerPoint];

        // Place of the capsule that can still take players, or -1.
        public int Place { get; set; } = -1;

        // Whether a player was in one of its pods.
        public bool Boarded { get; set; }

        // Server world time of the latest use of a pod.
        public double UsedAt { get; set; } = double.NegativeInfinity;

        // Server world time its capsule touches down; at no time once it has.
        public double TouchesDownAt { get; set; } = double.PositiveInfinity;

        public bool ShutDown { get; set; }

        // Server world time its capsule leaves at the latest, once the console is shut down.
        public double LatestDeparture { get; set; } = double.PositiveInfinity;

        public MultiProbeCapsule? Current
        {
            get => Place < 0 ? null : Capsules[Place];
            set => Capsules[Place] = value;
        }

        public void SetPod(int index, MultiProbePod pod) => Current = Current! with { Pods = Current.Pods.SetItem(index, pod) };
    }
}
