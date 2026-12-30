using System.Numerics;
using Ares.Common.Testing;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World.Movement;

/// <summary>
/// Long falls: the character stays in the air for the whole fall, and its landing measures the height it fell however the
/// ground stops the last step of the fall.
/// </summary>
public sealed class LongFallTests
{
    private const double Tick = 1.0 / 30;

    private static readonly CollisionWorld s_floor = ScriptedClient.World((new Vector3D(0, 0, -10), new Vector3(4000, 4000, 10)));

    [Fact]
    public void A_fall_from_any_height_lands_with_the_height_it_fell_whichever_part_of_a_tick_the_ground_stops()
    {
        // Every few centimetres of starting height puts the floor at another point of the fall's last tick; a fast fall
        // often reaches it in the middle of the tick's move.
        for (double height = 700; height <= 7000; height += 37)
        {
            CharacterSimulation simulation = new(TestGameData.Data, new Vector3D(0, 0, height), world: s_floor);
            CharacterState state = simulation.State;
            for (uint frame = 1; state.Landing is null; frame++)
            {
                Assert.True(frame < 200, $"no landing from {height}");
                state = simulation.StepOnGround(new CharacterInput(frame, 0), new MovementInput(frame, 0, 0, MovementButtons.None), 0, Tick,
                    GroundMovementParameters.Unarmed, steerAboveMaximum: true, fixBrakingOvershoot: true);
                if (state.Landing is null)
                {
                    Assert.Equal((CharacterStance.InAir, CharacterStance.InAir), (state.Stance, state.MovementStance));
                }
            }

            // The fall's last step can overshoot the floor by at most one tick of the impact speed.
            HeavyLandingState landing = state.Landing.Value;
            Assert.InRange(landing.FallHeight, height - 2, height + (-landing.ImpactVerticalSpeed * Tick) + 2);
            double speed = Math.Sqrt(2 * AirMovementParameters.FallAcceleration * height);
            Assert.InRange(-landing.ImpactVerticalSpeed, speed - (AirMovementParameters.FallAcceleration * Tick), speed + (AirMovementParameters.FallAcceleration * Tick));
        }
    }

    [Theory]
    [InlineData(1000.0, -4970.0, -5000.0, false)]
    [InlineData(150.0, 30.0, 0.0, false)]
    [InlineData(150.0, 3000.0, 0.0, true)]
    public void A_report_that_jumps_to_another_place_moves_the_body_there_without_the_jump_as_speed(double x, double z, double ground, bool falls)
    {
        // A platform 50 m above wide ground; the client reports standing on it, then (a teleport) from somewhere else, from
        // where it drops freely onto the ground below: down to just above the ground, aside, or up into the air.
        CollisionWorld world = ScriptedClient.World((new Vector3D(0, 0, -10), new Vector3(200, 200, 10)), (new Vector3D(0, 0, -5010), new Vector3(8000, 8000, 10)));
        Vector3D there = new(x, 0, z);
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, 0, default, 0, world);
        List<CharacterState> states = ScriptedClient.Deliver(movement, frame => new ScriptedFrame(Report(frame)), ScriptedClient.InOrder(3, 160));
        Assert.All(states, state => Assert.InRange(state.Velocity.Z, -PawnBlackboard.VelocityRange, PawnBlackboard.VelocityRange));
        HeavyLandingState[] landings = [.. states.Where(state => state.Landing is not null).Select(state => state.Landing!.Value).DistinctBy(landing => landing.StartFrame)];
        if (!falls)
        {
            Assert.Empty(landings);
        }
        else
        {
            Assert.InRange(Assert.Single(landings).FallHeight, z - ground - 100, z - ground + 200);
        }

        return;

        Vector3D Report(uint frame)
        {
            if (frame < 20)
            {
                return default;
            }

            double seconds = (frame - 20) * Tick;
            return there with { Z = Math.Max(ground, there.Z - (AirMovementParameters.FallAcceleration * seconds * seconds / 2)) };
        }
    }

    [Fact]
    public void Fall_impact_speed_stays_within_blackboard_velocity_range()
    {
        double expectedSpeed = Math.Sqrt(2 * AirMovementParameters.FallAcceleration * 7000);
        Assert.True(AirMovementParameters.FallAcceleration > 0);
        Assert.InRange(expectedSpeed, 1, PawnBlackboard.VelocityRange);
    }

    [RealDataFact]
    public void Sprinting_off_the_dam_control_tower_falls_the_whole_way_and_lands_with_a_fatal_fall()
    {
        CollisionWorld world = new(RealMaps.Trees(TestGameData.Dam.WorldName));

        // The top of the control tower, sprinted off towards the west, about 76 m above the ground below.
        Vector3D top = new(478300, 566370, -26800);
        double heading = Math.Atan2(566873 - top.Y, 476588 - top.X);
        (sbyte forward, sbyte right) = ((sbyte)Math.Round(127 * Math.Cos(heading)), (sbyte)Math.Round(127 * Math.Sin(heading)));

        // The client's own path: the same simulation with nothing to follow.
        PlayerMovement own = new(TestGameData.Data, TestGameData.Dam, 0, top, 0, world, double.PositiveInfinity);
        List<CharacterState> path = ScriptedClient.Deliver(own, frame => Script(frame, top), ScriptedClient.InOrder(3, 150));

        // The client reports its path exactly, drifting sideways from it (the body follows it with re-seeds in the air), or a
        // little lower (it touches down first, and the re-seed onto its position lands the body).
        Func<uint, Vector3D>[] clients =
        [
            Reported,
            frame => Reported(frame) with { X = Reported(frame).X + (Math.Max(0, (int)frame - 20) * 1.5) },
            frame => Reported(frame) with { Z = Reported(frame).Z - 5 },
        ];
        foreach (Func<uint, Vector3D> client in clients)
        {
            PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, 0, top, 0, world);
            List<CharacterState> states = ScriptedClient.Deliver(movement, frame => Script(frame, client(frame)), ScriptedClient.InOrder(3, 150));
            CharacterState landed = states.First(state => state.Landing is not null);

            // Below the tower's top the whole fall is in the air (hopping its railing, a re-seed can stand the body on it).
            int below = states.FindIndex(state => state.Position.Z < top.Z - 50);
            int touched = states.IndexOf(landed);
            Assert.InRange(touched - below, 65, 80);
            Assert.All(states[below..touched], state => Assert.Equal((CharacterStance.InAir, true), (state.Stance, state.Body!.Value.Airborne)));

            HeavyLandingState landing = landed.Landing!.Value;
            double drop = top.Z - path[^1].Position.Z;
            // The jump off the top adds about 160. After a re-seed the height comes from a vertical speed the reports show, which
            // rounding puts off by up to 23 units per second: 65 units of height at the end of this fall.
            Assert.InRange(landing.FallHeight, drop * 0.98, drop + 225);
            Assert.False(landing.Recovery);
            Assert.True(FallDamage.Land(landing.FallHeight, landing.ImpactVerticalSpeed, 100, FallDamageModifiers.None).Fatal);
        }

        return;

        ScriptedFrame Script(uint frame, Vector3D position) => new(position, forward, right, MovementButtons.Sprint | (frame == 16 ? MovementButtons.Jump : MovementButtons.None));

        // A client's feet stop on the ground it lands on.
        Vector3D Reported(uint frame)
        {
            Vector3D at = frame <= 1 ? top : path[(int)Math.Min(frame - 2, path.Count - 1)].Position;
            return at with { Z = Math.Max(at.Z, path[^1].Position.Z) };
        }
    }

    [Fact]
    public void Riding_a_zipline_down_onto_the_ground_is_no_fall_but_dropping_off_it_is()
    {
        // The Dam's steepest line, ridden down at full speed to its lower end, where the ground is.
        ZiplineLine line = TestGameData.Dam.ZiplineLines.Select(placement => ZiplineLine.From(TestGameData.Data, placement)).MaxBy(candidate => Math.Abs(candidate.Rotation.Pitch))!;
        bool downwards = line.Rotation.Pitch < 0;
        double halfHeight = PlayerStartCapsule.Group.HalfHeight;
        Vector3D hang = ZiplineMovement.HangOffset(TestGameData.Data);
        double end = downwards ? line.Length : 0;
        Vector3D bottom = Feet(end);
        CollisionWorld ground = ScriptedClient.World((bottom with { Z = bottom.Z - 10 }, new Vector3(4000, 4000, 10)));
        double step = ZiplineParameters.MaximumSpeed * Tick * (downwards ? 1 : -1);
        double from = end - (step * 60);

        // Without the ride the descent reads as a fall; riding, touching down at the line's end is not one.
        PlayerMovement unknown = new(TestGameData.Data, TestGameData.Dam, 0, Ride(0), 0, ground);
        Assert.Contains(ScriptedClient.Deliver(unknown, frame => new ScriptedFrame(Ride(frame)), ScriptedClient.InOrder(3, 100)),
            state => state.Landing is not null);
        PlayerMovement riding = new(TestGameData.Data, TestGameData.Dam, 0, Ride(0), 0, ground);
        riding.Ride(1, line);
        List<CharacterState> states = ScriptedClient.Deliver(riding, frame => new ScriptedFrame(Ride(frame)), ScriptedClient.InOrder(3, 100));
        Assert.DoesNotContain(states, state => state.Landing is not null);
        Assert.NotNull(states[^1].Zipline);

        // Dropping off the line ends the ride; the fall to the ground below then lands as any fall does.
        PlayerMovement dropping = new(TestGameData.Data, TestGameData.Dam, 0, Ride(0), 0, ScriptedClient.World((bottom with { Z = bottom.Z - 1510 }, new Vector3(4000, 4000, 10))));
        dropping.Ride(1, line);
        Vector3D detached = Ride(20);
        List<CharacterState> fell = ScriptedClient.Deliver(dropping, frame => new ScriptedFrame(Drop(frame)), ScriptedClient.InOrder(3, 120));
        Assert.Contains(fell, state => state.Landing is { FallHeight: > 1000 });
        Assert.Null(fell[^1].Zipline);
        return;

        Vector3D Feet(double along)
        {
            Vector3D hands = line.World(new Vector3D(Math.Clamp(along, 0, line.Length), 0, 0));
            return new Vector3D(hands.X + hang.X, hands.Y + hang.Y, hands.Z + hang.Z - halfHeight);
        }

        Vector3D Ride(uint frame) => Feet(from + (step * frame));

        Vector3D Drop(uint frame)
        {
            double seconds = (frame - 20.0) * Tick;
            return frame <= 20 ? Ride(frame) : detached with { Z = Math.Max(detached.Z - (AirMovementParameters.FallAcceleration * seconds * seconds / 2), bottom.Z - 1500) };
        }
    }
}
