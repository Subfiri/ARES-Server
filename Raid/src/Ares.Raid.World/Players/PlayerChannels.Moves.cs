using System.Globalization;
using Ares.Common.Game;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Players;

/// <summary>
/// What the client reports of its character's place that no motion explains (<see cref="ReportedMoves"/>), for operators. Nothing
/// is refused or corrected by it.
/// </summary>
public sealed partial class PlayerChannels
{
    // Most lines a connection gets about the ground its client says it stands on.
    private const int MostGroundLines = 60;

    private IReadOnlyList<string> _groundLines = [];
    private int _groundChanges;

    // The ground the client last said its character stands on, and since which frame and place; null for the level.
    private (ulong Object, bool Timed)? _standsOn;
    private uint _groundFrame;
    private Vector3D _groundFrom;

    // Whether this connection's reports are followed yet; the player's earlier ones counted their frames differently.
    private bool _movesFollowed;

    /// <summary>
    /// Seconds in which the player's character got farther than its motion allows, and the farthest one, over the player's whole
    /// raid; null without any.
    /// </summary>
    public string? MovesOverLimit => _member.ReportedMoves.OverLimit;

    /// <summary>Single steps of the character between two input frames that are too long for its motion, over the player's whole raid.</summary>
    public int PositionJumps => _member.ReportedMoves.Jumps;

    /// <summary>
    /// The first few of them that were not taken yet: whose, how far, from where, what the character did before and after, and what
    /// was going on around it.
    /// </summary>
    /// <returns>A line for each.</returns>
    public IReadOnlyList<string> TakeDescribedPositionJumps() => _member.ReportedMoves.TakeDescribed();

    /// <summary>
    /// When the client said that its character came to stand on an object that can move, or left it, and that was not taken yet:
    /// whose, which object and pose, where, and how far it went with it.
    /// </summary>
    /// <returns>A line for each.</returns>
    public IReadOnlyList<string> TakeDescribedGround()
    {
        if (_groundLines.Count == 0)
        {
            return [];
        }

        IReadOnlyList<string> taken = _groundLines;
        _groundLines = [];
        return taken;
    }

    // Notes in the newest frame whether the client says something else of the ground than before. The time of the pose goes on
    // with every frame and is no change.
    private void FollowReportedGround(uint frame, double now)
    {
        ReportedGround? ground = _input.Ground(frame);
        (ulong Object, bool Timed)? stands = ground is { } on ? (on.Object, on.PoseTime > 0) : null;
        if (frame <= _groundFrame || stands == _standsOn || _input.Position(frame) is not { } place)
        {
            return;
        }

        if (_groundChanges++ < MostGroundLines)
        {
            _groundLines = [.. _groundLines, DescribedGround(frame, ground, place, now)];
        }

        (_groundFrame, _standsOn, _groundFrom) = (frame, stands, place);
    }

    private string DescribedGround(uint frame, ReportedGround? ground, Vector3D place, double now)
    {
        string name = ground is { Object: not 0 and var guid } ? $"object 0x{guid:x}" : "an object it does not name";
        string what = ground switch
        {
            null => "stands on the level or on nothing",
            { PoseTime: > 0 and var pose, Yaw: var yaw } => string.Create(CultureInfo.InvariantCulture,
                $"stands on {name}, its pose at {pose:F3} s ({_raid.WorldSeconds(now) - pose:F3} s ago), yaw {yaw:F1}"),
            _ => $"stands on {name}, no pose time",
        };
        string before = _standsOn is null
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture,
                $"; {(frame - _groundFrame) * PawnBlackboard.TickSeconds:F1} s on the one before, {place.Z - _groundFrom.Z:F0} cm up and {Along(_groundFrom, place):F0} along");
        return string.Create(CultureInfo.InvariantCulture, $"player {_member.Id}, frame {frame} at {place.X:F0},{place.Y:F0},{place.Z:F0}: {what}{before}");
    }

    private static double Along(Vector3D from, Vector3D to) => Math.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)));

    // Follows the reports up to the newest frame. Without collision data the simulation is where the client says; a dead character
    // goes where its body falls, and one in a pod where its capsule flies.
    private void FollowReportedMoves(double now)
    {
        if (_frames.Movement is not { } movement)
        {
            return;
        }

        FollowReportedGround(movement.Frame + 1, now);
        if (_raid.Collision is null)
        {
            return;
        }

        ReportedMoves moves = _member.ReportedMoves;
        moves.Mode = _raid.GameData.Settings.MovementValidation;
        moves.ToleranceMultiplier = _raid.GameData.Settings.MovementToleranceMultiplier;
        if (moves.Mode == ValidationMode.Off)
        {
            return;
        }

        if (!_movesFollowed || _teleport is not null || _member.Vitals.IsDead || _families.Of<PlayerMultiProbes>().Riding)
        {
            _movesFollowed = true;
            moves.StartAgain(movement.Frame + 1);
            return;
        }

        while (moves.Follow(_input, movement) is { } jump)
        {
            if (moves.DescribesMore)
            {
                moves.Describe(Described(jump, now));
            }
        }

        if (moves.Mode != ValidationMode.Enforce || moves.TakeCorrection() is not { } pullback)
        {
            return;
        }

        AdminRefusal result = Teleport(pullback);
        if (result == AdminRefusal.None && moves.DescribesMore)
        {
            moves.Describe(string.Create(CultureInfo.InvariantCulture,
                $"player {_member.Id} [enforced]: pulled back to {pullback.X:F0},{pullback.Y:F0},{pullback.Z:F0}"));
        }
    }

    private string Described(ReportedJump jump, double now)
    {
        (Vector3D from, Vector3D to) = (jump.From, jump.To);
        double along = Along(from, to);
        string fight = (_member.Weapons.Mood(jump.Frame - 1).Combat, !_member.HurtLately.IsReady(_raid.WorldSeconds(now))) switch
        {
            (true, true) => "in combat, hurt",
            (true, false) => "in combat",
            (false, true) => "hurt",
            _ => "no fight",
        };

        return string.Create(CultureInfo.InvariantCulture,
            $"player {_member.Id}, frame {jump.Frame}: {along:F0} cm along, {to.Z - from.Z:F0} up from {from.X:F0},{from.Y:F0},{from.Z:F0}; {Described(jump.Before)} -> {Described(jump.After)}; {fight}; {NearestWayOut(to)}");
    }

    private static string Described(CharacterState? character) => character switch
    {
        null => "unknown",
        { Downed: not null } => "downed",
        { Pushed: true } => "knockback",
        { Zipline: not null } => "zipline",
        { SnapHook.Busy: true } => "Snap Hook",
        { GrapplingHook.Hook.Attached: true } => "Grappling Hook",
        { OnLadder: true } => "ladder",
        { Vaulting: true } => "vault",
        { WallRun: not null } => "wall run",
        { Landing: not null } => "heavy landing",
        { Rolling: true } => "dodge roll",
        { Ramming: true } => "ram",
        { Stance: var stance, Locomotion: var locomotion } => $"{stance} {locomotion}",
    };

    // The ways out move players too: an elevator, a train at its station, a MultiProbe capsule that flies off.
    private string NearestWayOut(Vector3D place)
    {
        (string Name, double Metres)[] ways =
        [
            .. _raid.Extraction.Points.Select(point =>
                ($"{point.Model.Kind}{(point.Contains(place) ? ", player inside," : string.Empty)}", Metres(point.Placement.Location, place))),
            .. _raid.MultiProbes.Consoles.Select(console => ("MultiProbe", Metres(console.Placement.Location, place))),
        ];
        if (ways.Length == 0)
        {
            return "no way out";
        }

        (string name, double metres) = ways.MinBy(way => way.Metres);
        return string.Create(CultureInfo.InvariantCulture, $"{name} {metres:F0} m away");
    }

    private static double Metres(Vector3D from, Vector3D to) => (Double3.From(from) - Double3.From(to)).Length() / 100;
}
