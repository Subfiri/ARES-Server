using System.Globalization;
using Ares.Common.Game;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Players;

/// <summary>A step between two input frames that no motion of the character explains.</summary>
/// <param name="Frame">Input frame that reports the place after it.</param>
/// <param name="From">The place before it.</param>
/// <param name="To">The place after it.</param>
/// <param name="Before">The simulated character before it, or null when that tick was not simulated.</param>
/// <param name="After">The simulated character after it, or null when that tick was not simulated.</param>
internal readonly record struct ReportedJump(uint Frame, Vector3D From, Vector3D To, CharacterState? Before, CharacterState? After);

/// <summary>
/// Counts what a player's clients report of their character's place that its motion does not explain: seconds in which it got
/// farther than <see cref="MoveLimit"/> allows, and single steps too long for a frame, along, up, or down without falling. It
/// only counts: the character stands where the client says all the same.
/// </summary>
internal sealed class ReportedMoves
{
    // Input frames in a second.
    private const uint Second = 30;

    // Frames a client that hangs may report the same place before it makes all their steps at once. A character that stood still
    // for longer was not on its way.
    private const int MostHeldFrames = 5;

    // Jumps described; further ones are only counted.
    private const int MostDescribed = 5;

    // The newest frame that moved in each way (MoveKind), 0 before the first.
    private readonly uint[] _lastMoved = new uint[Enum.GetValues<MoveKind>().Length];

    // Seconds over the limit of each way.
    private readonly int[] _seconds = new int[Enum.GetValues<MoveKind>().Length];
    private uint _frame;
    private uint _from;
    private uint _countedAt;
    private MoveKind _kind;
    private (double Along, double Up, uint Frame, MoveKind Kind)? _worst;
    private int _described;
    private List<string> _toLog = [];
    private double _toleranceMultiplier = RaidSettings.DefaultMovementToleranceMultiplier;
    private Vector3D? _pendingCorrection;

    /// <summary>How movement anomalies are handled. Defaults to <see cref="ValidationMode.LogOnly"/>.</summary>
    public ValidationMode Mode { get; set; } = ValidationMode.LogOnly;

    /// <summary>Multiplier on <see cref="MoveLimit"/> bounds (at least 1.0) for latency and jitter leeway.</summary>
    public double ToleranceMultiplier
    {
        set => _toleranceMultiplier = Math.Max(1.0, value);
    }

    /// <summary>Single-frame or sustained-speed anomalies that triggered server pullback in <see cref="ValidationMode.Enforce"/> mode.</summary>
    public int Corrections { get; private set; }

    /// <summary>Last position accepted as within movement limits, used for pullbacks in <see cref="ValidationMode.Enforce"/> mode.</summary>
    private Vector3D? LastAcceptedPosition { get; set; }

    /// <summary>For operators, the seconds over the limit by the way the character moved, and the farthest one; null without any.</summary>
    public string? OverLimit => _worst is { } worst
        ? string.Create(CultureInfo.InvariantCulture,
            $"{_seconds[(int)MoveKind.OnFoot]} on foot, {_seconds[(int)MoveKind.Slide]} sliding, {_seconds[(int)MoveKind.Ride]} riding; farthest {worst.Along:F0} cm along, {worst.Up:F0} up at frame {worst.Frame} ({worst.Kind})")
        : null;

    /// <summary>Single steps that no motion explains.</summary>
    public int Jumps { get; private set; }

    /// <summary>
    /// A client starts to report, or the raid itself moves the character: what was reported before says nothing about the places
    /// from this frame on, nor do those of the first second.
    /// </summary>
    /// <param name="frame">The input frame.</param>
    public void StartAgain(uint frame)
    {
        (_frame, _from, _countedAt, _kind) = (frame, frame, frame, MoveKind.OnFoot);
        _pendingCorrection = null;
        Array.Clear(_lastMoved);
    }

    /// <summary>Returns and clears a pending pullback destination raised in <see cref="ValidationMode.Enforce"/> mode.</summary>
    /// <returns>The safe position to pull the player back to, or null when no correction is pending.</returns>
    public Vector3D? TakeCorrection()
    {
        if (_pendingCorrection is not { } target)
        {
            return null;
        }

        _pendingCorrection = null;
        Corrections++;
        return target;
    }

    /// <summary>
    /// Compares the places the client reported up to its newest frame with what the character's simulation did meanwhile. Call it
    /// until it returns null.
    /// </summary>
    /// <param name="input">The client's input.</param>
    /// <param name="movement">The character's simulation, up to the frame before the newest.</param>
    /// <returns>The next single step that no motion explains, or null when there is no further one.</returns>
    public ReportedJump? Follow(InputHistory input, PlayerMovement movement)
    {
        // The place a frame reports is the one after the tick of the frame before. After a pause of the client, whose frames go
        // on with the present, there is nothing left to compare with.
        uint newest = movement.Frame + 1;
        if (Mode == ValidationMode.Off)
        {
            _frame = newest;
            _pendingCorrection = null;
            return null;
        }

        if (_frame == 0 || newest > _frame + (2 * Second))
        {
            StartAgain(newest);
        }

        while (_frame < newest)
        {
            _frame++;
            _kind = MoveLimit.KindOf(movement.State(_frame - 1), _kind);
            _lastMoved[(int)_kind] = _frame;
            if (_frame < _from + Second || input.Position(_frame) is not { } place)
            {
                continue;
            }

            MoveKind fastest = Fastest();
            MoveLimit limit = Scaled(MoveLimit.Of(fastest));
            bool overSecond = CountSecond(input, place, fastest, limit);
            if (Jumped(input, movement, place, limit) is { } jump)
            {
                Jumps++;
                if (Mode == ValidationMode.Enforce)
                {
                    _pendingCorrection ??= LastAcceptedPosition ?? jump.From;
                }

                return jump;
            }

            if (overSecond)
            {
                if (Mode == ValidationMode.Enforce)
                {
                    _pendingCorrection ??= LastAcceptedPosition ?? input.Position(_frame - Second);
                }

                continue;
            }

            LastAcceptedPosition = place;
        }

        return null;
    }

    private MoveLimit Scaled(MoveLimit limit) => new(limit.Along * _toleranceMultiplier, limit.Up * _toleranceMultiplier);

    /// <summary>Whether a jump still gets a line in the log: only the first few of a player in a raid do.</summary>
    public bool DescribesMore => _described < MostDescribed;

    /// <summary>Adds a jump to those the log takes.</summary>
    /// <param name="jump">Its description.</param>
    public void Describe(string jump)
    {
        _described++;
        _toLog.Add(jump);
    }

    /// <summary>The jumps described since the last call.</summary>
    /// <returns>Their descriptions.</returns>
    public IReadOnlyList<string> TakeDescribed()
    {
        if (_toLog.Count == 0)
        {
            return [];
        }

        List<string> taken = _toLog;
        _toLog = [];
        return taken;
    }

    // The fastest way the character moved in the last second, which it may still have the speed of.
    private MoveKind Fastest()
    {
        MoveKind fastest = MoveKind.Ride;
        while (fastest > MoveKind.OnFoot && (_lastMoved[(int)fastest] == 0 || _frame - _lastMoved[(int)fastest] > Second))
        {
            fastest--;
        }

        return fastest;
    }

    private bool CountSecond(InputHistory input, Vector3D place, MoveKind kind, MoveLimit limit)
    {
        if (input.Position(_frame - Second) is not { } before)
        {
            return false;
        }

        (double along, double up) = (Along(before, place), place.Z - before.Z);
        if (along <= limit.Along && up <= limit.Up)
        {
            return false;
        }

        // How far past the limit, so that a ride does not hide what happened on foot.
        double share = Math.Max(along / limit.Along, up / limit.Up);
        if (_worst is not { } worst || share > Math.Max(worst.Along / Scaled(MoveLimit.Of(worst.Kind)).Along, worst.Up / Scaled(MoveLimit.Of(worst.Kind)).Up))
        {
            _worst = (along, up, _frame, kind);
        }

        // Every second counts once, however many frames see it.
        if (_frame < _countedAt + Second)
        {
            return true;
        }

        _seconds[(int)kind]++;
        _countedAt = _frame;
        return true;
    }

    // The step to this frame's place from the last one known, when the character cannot have moved here from there.
    private ReportedJump? Jumped(InputHistory input, PlayerMovement movement, Vector3D place, MoveLimit limit)
    {
        // Frames in between may be lost.
        uint last = _frame - 1;
        while (input.Position(last) is null)
        {
            if (last <= _frame - Second)
            {
                return null;
            }

            last--;
        }

        Vector3D before = input.Position(last)!.Value;
        CharacterState? left = movement.State(last - 1);
        double along = Along(before, place);
        double up = place.Z - before.Z;
        // Down is a fall, which has no limit, unless the character stood on something.
        double down = left is { Body.Airborne: false } ? -up : 0;
        double height = Math.Max(up, down);
        if ((along <= limit.AlongStep && height <= limit.UpStep) || CatchesUpWithPush(movement.State(_frame - 1), place))
        {
            return null;
        }

        int held = 0;
        while (held <= MostHeldFrames && input.Position(last - (uint)held - 1) == before)
        {
            held++;
        }

        double seconds = (_frame - last + (held <= MostHeldFrames ? held : 0)) / (double)Second;
        return (along > limit.AlongStep && along > limit.Along * seconds) || (height > limit.UpStep && height > limit.Up * seconds)
            ? new ReportedJump(_frame, before, place, left, movement.State(_frame - 1))
            : null;
    }

    // A client learns late of a push and then makes its steps at once, to about where the raid has the character by then.
    private static bool CatchesUpWithPush(CharacterState? after, Vector3D place) => after is { Knockback: { Running: true, Followed: false } } pushed
        && Along(pushed.Position, place) <= MoveLimit.LeastJump && Math.Abs(pushed.Position.Z - place.Z) <= MoveLimit.LeastJump;

    private static double Along(Vector3D from, Vector3D to) => Math.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)));
}
