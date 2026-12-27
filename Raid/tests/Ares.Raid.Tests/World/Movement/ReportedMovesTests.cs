using System.Numerics;
using Ares.Common.Game;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World.Movement;

/// <summary>What a client reports of its character's place is counted when no motion explains it, and followed all the same.</summary>
public sealed class ReportedMovesTests
{
    private const uint Start = 30;
    private const uint FramesPerSecond = 30;
    private const uint Last = Start + (5 * FramesPerSecond);

    // The fastest second measured of honest players on foot.
    private const double Sprint = 762;

    private static readonly CollisionWorld s_floor = ScriptedClient.World((new Vector3D(0, 0, -10), new Vector3(20000, 20000, 10)));

    [Fact]
    public void A_sprint_is_within_the_limits()
    {
        (ReportedMoves moves, List<ReportedJump> jumps, _) = Follow(frame => Along(frame, Sprint), s_floor);

        Assert.Null(moves.OverLimit);
        Assert.Empty(jumps);
    }

    /// <summary>Half a metre a frame is no single jump, but too fast for a character on foot: each second of it counts once.</summary>
    [Fact]
    public void Every_second_that_is_too_fast_counts_once()
    {
        (ReportedMoves moves, List<ReportedJump> jumps, _) = Follow(frame => Along(frame, 1500), s_floor);

        // Some 1500 centimetres: the client's input rounds its places.
        Assert.StartsWith("4 on foot, 0 sliding, 0 riding; farthest 150", moves.OverLimit, StringComparison.Ordinal);
        Assert.Empty(jumps);
    }

    [Fact]
    public void A_step_of_ten_metres_is_one_jump_and_the_character_stands_where_the_client_says()
    {
        const uint Jump = Start + 70;
        (ReportedMoves moves, List<ReportedJump> jumps, PlayerMovement movement) = Follow(frame => new Vector3D(frame < Jump ? 0 : 1000, 0, 0), s_floor);

        ReportedJump jump = Assert.Single(jumps);
        Assert.Equal(Jump, jump.Frame);
        Assert.Equal((0, 1000), (Math.Round(jump.From.X), Math.Round(jump.To.X)));
        Assert.NotNull(jump.Before);
        Assert.NotNull(jump.After);
        Assert.StartsWith("1 on foot", moves.OverLimit, StringComparison.Ordinal);
        Assert.Equal(1000, movement.Latest.Position.X, PlayerMovement.PositionTolerance);
    }

    [Fact]
    public void Falling_has_no_limit()
    {
        const double Drop = AirMovementParameters.FallAcceleration * PawnBlackboard.TickSeconds * PawnBlackboard.TickSeconds / 2;
        (ReportedMoves moves, List<ReportedJump> jumps, _) =
            Follow(frame => new Vector3D(0, 0, 30000 - (frame > Start + 30 ? Drop * (frame - Start - 30) * (frame - Start - 30) : 0)), s_floor);

        Assert.Null(moves.OverLimit);
        Assert.Empty(jumps);
    }

    /// <summary>A client that hangs reports the same place for some frames and then makes all their steps at once.</summary>
    [Theory]
    [InlineData(3, 0)]
    [InlineData(5, 0)]
    [InlineData(20, 1)]
    public void Only_a_short_hang_explains_a_long_step(int heldFrames, int jumps)
    {
        const uint Hangs = Start + 60;
        (_, List<ReportedJump> found, _) = Follow(frame => Along(frame > Hangs && frame <= Hangs + heldFrames ? Hangs : frame, Sprint), s_floor);

        Assert.Equal(jumps, found.Count);
    }

    /// <summary>The packets with the frames in between are lost: the step is measured from the last place known.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1000, 1)]
    public void A_jump_does_not_hide_behind_lost_frames(double distance, int jumps)
    {
        const uint Lost = Start + 60;
        InputHistory input = new();
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, Start, default, 0, s_floor);
        ReportedMoves moves = new();
        for (uint latest = Start + 3; latest <= Last; latest++)
        {
            // A packet carries three frames, so nine lost packets leave seven frames unknown.
            if (latest is >= Lost and < Lost + 9)
            {
                continue;
            }

            Advance(input, movement, frame => new ScriptedFrame(Along(frame, Sprint) with { Y = frame < Lost ? 0 : distance }), latest);
            while (moves.Follow(input, movement) is not null)
            {
            }
        }

        Assert.Null(input.Position(Lost + 3));
        Assert.Equal(jumps, moves.Jumps);
    }

    /// <summary>Through the floor it stood on, onto another one below.</summary>
    [Fact]
    public void A_step_down_that_is_no_fall_is_a_jump()
    {
        const uint Jump = Start + 70;
        (ReportedMoves moves, List<ReportedJump> jumps, _) = Follow(frame => new Vector3D(0, 0, frame < Jump ? 0 : -1000), s_floor);

        Assert.Equal(Jump, Assert.Single(jumps).Frame);
        Assert.Null(moves.OverLimit);
    }

    /// <summary>
    /// A zipline is faster than any feet. The client hangs for a frame on the way: it reports the same place twice and then makes
    /// two steps at once.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_a_character_on_a_zipline_may_be_as_fast_as_one(bool rides)
    {
        ZiplineLine line = TestGameData.Dam.ZiplineLines.Select(placement => ZiplineLine.From(TestGameData.Data, placement)).MaxBy(candidate => candidate.Length)!;
        Vector3D hang = ZiplineMovement.HangOffset(TestGameData.Data);
        double step = line.Length / (Last - Start + 10);
        Assert.InRange(step * FramesPerSecond, MoveLimit.Of(MoveKind.OnFoot).Along + 100, ZiplineParameters.MaximumSpeed);
        // Two of its steps at once are longer than one step may be.
        Assert.True(step * 2 > MoveLimit.Of(MoveKind.OnFoot).AlongStep);

        (ReportedMoves moves, List<ReportedJump> jumps, _) = Follow(Ride, ScriptedClient.World((Ride(Start) with { Z = -90000 }, new Vector3(10, 10, 10))),
            movement =>
            {
                if (rides)
                {
                    movement.Ride(Start + 1, line);
                }
            });

        Assert.Equal(rides, moves.OverLimit is null);
        Assert.Equal(rides, jumps.Count == 0);
        return;

        Vector3D Ride(uint frame)
        {
            Vector3D hands = line.World(new Vector3D(step * ((frame == Start + 80 ? frame - 1 : frame) - Start + 5), 0, 0));
            return new Vector3D(hands.X + hang.X, hands.Y + hang.Y, hands.Z + hang.Z - PlayerStartCapsule.Group.HalfHeight);
        }
    }

    [Fact]
    public void What_the_raid_moved_itself_is_not_counted()
    {
        const uint Moved = Start + 70;
        InputHistory input = new();
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, Start, default, 0, s_floor);
        ReportedMoves moves = new();
        for (uint latest = Start + 3; latest <= Last; latest++)
        {
            Advance(input, movement, frame => new ScriptedFrame(new Vector3D(frame < Moved ? 0 : 5000, 0, 0)), latest);
            if (latest == Moved)
            {
                moves.StartAgain(latest);
            }

            Assert.Null(moves.Follow(input, movement));
        }

        Assert.Null(moves.OverLimit);
    }

    /// <summary>A client that learns late of a push makes its steps at once; anywhere else, such a step is a jump.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(300, 1)]
    public void Catching_up_with_a_push_is_no_jump(double aside, int counted)
    {
        Assert.NotEmpty(TestGameData.Data.Movement.KnockbackLevels);
        const uint Pushed = Start + 70;
        const uint Seen = Pushed + 12;
        Push push = new(ForceMagnitude.VeryHeavy, new Vector3D(-1, 0, 0));
        Dictionary<uint, Vector3D> moved = [];
        InputHistory still = new();
        PlayerMovement alone = new(TestGameData.Data, TestGameData.Dam, Start, default, 0, s_floor, double.PositiveInfinity);
        alone.KnockBack(Pushed, push);
        for (uint latest = Start + 3; latest <= Last; latest++)
        {
            Advance(still, alone, _ => new ScriptedFrame(default), latest);
            moved[alone.Frame] = alone.Latest.Position;
        }

        Assert.True(moved[Seen].X < -MoveLimit.LeastJump, $"pushed {-moved[Seen].X:0.0} cm");
        (ReportedMoves moves, List<ReportedJump> jumps, _) = Follow(frame => frame <= Seen ? default : moved[frame - 1] with { Y = moved[frame - 1].Y + aside }, s_floor, movement =>
        {
            movement.KnockBack(Pushed, push);
            movement.AnswerPush(Pushed, Seen);
        });

        Assert.Equal(counted, jumps.Count);
        Assert.Null(moves.OverLimit);
    }

    [Fact]
    public void Off_mode_skips_movement_anomaly_tracking()
    {
        InputHistory input = new();
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, Start, default, 0, s_floor);
        ReportedMoves moves = new() { Mode = ValidationMode.Off };
        for (uint latest = Start + 3; latest <= Last; latest++)
        {
            Advance(input, movement, frame => new ScriptedFrame(Along(frame, 3000)), latest);
            Assert.Null(moves.Follow(input, movement));
        }

        Assert.Null(moves.OverLimit);
        Assert.Equal(0, moves.Jumps);
        Assert.Null(moves.TakeCorrection());
    }

    [Fact]
    public void Enforce_mode_queues_pullback_for_blatant_speedhack_and_jump()
    {
        InputHistory input = new();
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, Start, default, 0, s_floor);
        ReportedMoves moves = new() { Mode = ValidationMode.Enforce, ToleranceMultiplier = 1.5 };
        Vector3D? correction = null;
        for (uint latest = Start + 3; latest <= Last; latest++)
        {
            Advance(input, movement, frame => new ScriptedFrame(Along(frame, 3000)), latest);
            while (moves.Follow(input, movement) is not null)
            {
            }

            correction ??= moves.TakeCorrection();
        }

        Assert.NotNull(correction);
        Assert.Equal(1, moves.Corrections);
    }

    private static Vector3D Along(uint frame, double speed) => new((frame - (double)Start) / FramesPerSecond * speed, 0, 0);

    private static void Advance(InputHistory input, PlayerMovement movement, Func<uint, ScriptedFrame> script, uint latest)
    {
        input.Read(ScriptedClient.Payload(script, latest));
        while (movement.Frame + 1 < latest)
        {
            movement.Advance(input, armed: false);
        }
    }

    // Five seconds of reports, followed after every packet as a raid does.
    private static (ReportedMoves Moves, List<ReportedJump> Jumps, PlayerMovement Movement) Follow(Func<uint, Vector3D> reported, CollisionWorld world,
        Action<PlayerMovement>? prepare = null)
    {
        InputHistory input = new();
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, Start, reported(Start), 0, world);
        prepare?.Invoke(movement);
        ReportedMoves moves = new();
        List<ReportedJump> jumps = [];
        for (uint latest = Start + 3; latest <= Last; latest++)
        {
            Advance(input, movement, frame => new ScriptedFrame(reported(frame)), latest);
            while (moves.Follow(input, movement) is { } jump)
            {
                jumps.Add(jump);
            }
        }

        return (moves, jumps, movement);
    }
}
