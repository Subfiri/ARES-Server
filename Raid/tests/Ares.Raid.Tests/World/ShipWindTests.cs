using System.Numerics;
using Ares.Raid.Tests.World.Movement;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The wind behind the exhausts of the Frigate: where and when it blows, and how it moves a raider.</summary>
public sealed class ShipWindTests
{
    private const double Tick = PawnBlackboard.TickSeconds;
    private const double Precision = 1e-6;
    private static readonly Vector3D s_wind = new(400, 0, 0);

    // Blows along +Y of a ship that heads along +X: calm for the first second of ten, half as strong at its front as at its back.
    private static readonly FrigateWind s_exhaust = new("Exhaust_0", new Vector3D(1000, 0, 200), 90, new Vector3D(500, 300, 100), 400, 5,
        [Key(0, 0), Key(1, 0), Key(1.01f, 1), Key(10, 1)], [Key(0, 1), Key(1, 0.5f)]);

    private static readonly FrigatePose s_pose = new("Cell", "Pose", new Vector3D(0, 0, 1000), 0);
    private static readonly CollisionWorld s_floor = ScriptedClient.World((new Vector3D(0, 0, -10), new Vector3(20000, 20000, 10)));

    [Fact]
    public void It_blows_only_inside_its_box_and_weaker_towards_the_front()
    {
        ShipWind wind = new([s_exhaust], s_pose);
        Near(new Vector3D(0, 300, 0), wind.At(new Vector3D(1000, 0, 1200), 10, null));
        Near(new Vector3D(0, 350, 0), wind.At(new Vector3D(1200, -250, 1250), 10, null));

        Assert.Equal(default, wind.At(new Vector3D(1000, 500, 1200), 10, null));
        Assert.Equal(default, wind.At(new Vector3D(1300, 0, 1200), 10, null));
        Assert.Equal(default, wind.At(new Vector3D(1000, 0, 1300), 10, null));
        Assert.Equal(default, wind.At(new Vector3D(1000, 0, 1100), 10, null));
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, false)]
    [InlineData(5.5, false)]
    [InlineData(6.5, true)]
    [InlineData(14.9, true)]
    [InlineData(15.5, false)]
    [InlineData(16.5, true)]
    public void It_comes_and_goes_by_the_time_of_the_raid(double time, bool blows) =>
        Assert.Equal(blows, new ShipWind([s_exhaust], s_pose).At(new Vector3D(1000, 0, 1200), time, null) != default);

    [Fact]
    public void It_turns_with_the_ship_and_adds_up_where_boxes_overlap()
    {
        ShipWind turned = new([s_exhaust, s_exhaust with { Actor = "Exhaust_1" }], s_pose with { Yaw = 90 });
        Near(new Vector3D(-600, 0, 0), turned.At(new Vector3D(0, 1000, 1200), 10, null));
        Assert.Equal(default, turned.At(new Vector3D(1000, 0, 1200), 10, null));
    }

    [Fact]
    public void A_wind_that_lost_its_power_no_longer_adds_to_the_others()
    {
        Vector3D point = new(1000, 0, 1200);
        ShipWind wind = new([s_exhaust, s_exhaust with { Actor = "Exhaust_1", Speed = 100 }], s_pose);
        double both = wind.At(point, 10, null).Y;
        Assert.Equal(both * 0.8, wind.At(point, 10, null, stopped: 0b10).Y, 1e-3);
        Assert.Equal(both * 0.2, wind.At(point, 10, null, stopped: 0b01).Y, 1e-3);
        Assert.Equal(default, wind.At(point, 10, null, stopped: 0b11));
    }

    /// <summary>A wall between the raider, who is 700 cm in front of the back of the box, and the exhaust.</summary>
    /// <param name="distance">How far the wall is from the raider.</param>
    /// <param name="share">How much of the wind reaches the raider.</param>
    [Theory]
    [InlineData(100, 0)]
    [InlineData(200, 0)]
    [InlineData(300, 0.5)]
    [InlineData(450, 1)]
    [InlineData(550, 1)]
    public void What_is_close_behind_a_raider_shelters_them(double distance, double share)
    {
        const double Front = 200;
        CollisionWorld wall = ScriptedClient.World((new Vector3D(1000, Front - distance - 10, 1200), new Vector3(300, 10, 100)));
        Vector3D point = new(1000, Front, 1200);
        ShipWind wind = new([s_exhaust], s_pose);
        double open = wind.At(point, 10, null).Y;

        Assert.Equal(400 * (1 - (0.5 * 0.7)), open, Precision);
        Assert.Equal(open * share, wind.At(point, 10, wall).Y, 1);
    }

    [Fact]
    public void Close_to_the_exhaust_nothing_shelters()
    {
        CollisionWorld wall = ScriptedClient.World((new Vector3D(1000, -400, 1200), new Vector3(300, 10, 100)));
        ShipWind wind = new([s_exhaust], s_pose);
        Assert.Equal(wind.At(new Vector3D(1000, -320, 1200), 10, null), wind.At(new Vector3D(1000, -320, 1200), 10, wall));
        Assert.Equal(wind.At(new Vector3D(1000, -250, 1200), 10, null), wind.At(new Vector3D(1000, -250, 1200), 10, wall));
    }

    [Fact]
    public void It_drives_a_standing_raider_to_about_its_own_speed()
    {
        List<CharacterState> blown = Run(s_wind, 90, 0, 0);
        Assert.True(blown[0].Velocity.X is > 25 and < 40, $"{blown[0].Velocity.X} after a tick");
        Assert.True(blown[14].Velocity.X > 250, $"{blown[14].Velocity.X} after half a second");
        Assert.InRange(blown[^1].Velocity.X, 370, 400);
        Assert.Equal(0, blown[^1].Velocity.Y);
        Assert.Equal(default, Run(default, 90, 0, 0)[^1].Velocity);
    }

    [Fact]
    public void It_carries_a_runner_along_and_holds_up_one_who_runs_against_it()
    {
        double still = Run(default, 60, PendulumInput.MovementAxisMaximum, 0)[^1].Velocity.X;
        double along = Run(s_wind, 60, PendulumInput.MovementAxisMaximum, 0)[^1].Velocity.X;
        double against = Run(s_wind, 60, PendulumInput.MovementAxisMaximum, Math.PI)[^1].Velocity.X;
        Assert.True(along > still, $"{along} along, {still} without");
        Assert.True(against > -still, $"{against} against, {-still} without");

        // A raider who is faster than the wind keeps their speed.
        Assert.Equal(still, Run(new Vector3D(50, 0, 0), 60, PendulumInput.MovementAxisMaximum, 0)[^1].Velocity.X);
    }

    [Fact]
    public void It_takes_a_raider_off_the_ground_half_again_as_far()
    {
        Vector3D velocity = default;
        for (int tick = 0; tick < 60; tick++)
        {
            velocity = ShipWindMovement.InAir(velocity, s_wind, Tick);
        }

        Assert.Equal(600, velocity.X, Precision);
        Assert.Equal(new Vector3D(600 / 0.45 * Tick, 0, -300), ShipWindMovement.InAir(new Vector3D(0, 0, -300), s_wind, Tick));
        Assert.Equal(new Vector3D(700, 0, 0), ShipWindMovement.InAir(new Vector3D(700, 0, 0), s_wind, Tick));
    }

    [Fact]
    public void An_animation_gains_on_the_speed_the_raider_had()
    {
        const double Drive = 400 / 0.45 * Tick;
        Assert.Equal(200 + Drive, ShipWindMovement.Animated(new Vector3D(100, 50, 0), new Vector3D(200, 0, 0), s_wind, false, Tick).X, Precision);
        Assert.Equal(400, ShipWindMovement.Animated(default, new Vector3D(395, 0, 0), s_wind, false, Tick).X, Precision);
        Assert.Equal(500, ShipWindMovement.Animated(new Vector3D(500, 0, 0), default, s_wind, false, Tick).X, Precision);
        Assert.Equal(new Vector3D(100, 50, 0), ShipWindMovement.Animated(new Vector3D(100, 50, 0), new Vector3D(200, 0, 0), default, false, Tick));
    }

    [Fact]
    public void A_frame_tells_the_client_of_the_ship_only_once_it_has_come_down()
    {
        Assert.Equal(PawnBlackboard.FrigateMapCondition, Condition(new Vector3D(0, 0, 0)));
        Assert.Equal(PawnBlackboard.FrigateMapCondition, Condition(s_wind));
        Assert.Equal(0UL, Condition(null));
        return;

        static ulong Condition(Vector3D? wind)
        {
            PawnMotion motion = new(default, Yaw: 0, Character: new CharacterState(1, default, false) { ShipWind = wind });
            PendulumSlot shown = PawnBlackboardFrames.State(TestGameData.Data, PawnBlackboardFrames.FirstTick, motion, 0)[PawnBlackboard.ActionStateSlot];
            return PendulumCodec.Integer(PendulumRegistry.Descriptors[shown.DescriptorId!.Value].Fields[PawnBlackboard.ActionMapConditionField], shown.Value);
        }
    }

    [Fact]
    public void A_raids_ship_brings_its_wind_when_it_has_come_down()
    {
        RoundConfiguration condition = TestGameData.Data.MapConditions["Frigate"];
        RoundConfiguration windy = condition with { Frigate = condition.Frigate! with { Winds = [s_exhaust] } };
        RoundFrigate frigate = RoundFrigate.Of(windy, [s_pose], [], 1)!;
        Vector3D point = new(1000, 0, 1200);
        frigate.Advance(0, 0);
        double lands = frigate.LandsAt!.Value;

        Assert.Null(frigate.WindOn(point, lands - 1, null));
        Assert.NotNull(frigate.WindOn(point, lands, null));
        Assert.Equal(default(Vector3D), frigate.WindOn(new Vector3D(90000, 0, 0), lands, null));

        // Game data that does not hold the wind.
        RoundFrigate calm = RoundFrigate.Of(condition with { Frigate = condition.Frigate! with { Winds = null } }, [s_pose], [], 1)!;
        calm.Advance(0, 0);
        Assert.Null(calm.WindOn(point, lands, null));
    }

    /// <summary>Two exhausts blow on a raider who stands still; each stops for them from its own frame on, also when that one has run already.</summary>
    [Fact]
    public void A_raider_is_pushed_only_by_the_winds_that_have_not_stopped_for_them()
    {
        const uint First = 100;
        FrigateWind steady = new("Exhaust_0", new Vector3D(0, 0, 100), 0, new Vector3D(15000, 15000, 500), 400, 0, [Key(0, 1), Key(10, 1)], [Key(0, 1), Key(1, 1)]);
        RoundConfiguration condition = TestGameData.Data.MapConditions["Frigate"];
        RoundConfiguration windy = condition with { Frigate = condition.Frigate! with { Winds = [steady, steady with { Actor = "Exhaust_1", Yaw = 90 }] } };
        RoundFrigate frigate = RoundFrigate.Of(windy, [s_pose with { Location = default }], [], 1)!;
        frigate.Advance(0, 1000);
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, First, default, 0, s_floor, double.PositiveInfinity) { Frigate = frigate };
        InputHistory history = new();

        Stand(30);
        Assert.True(movement.Latest.Velocity is { X: > 50, Y: > 50 });

        movement.StopWinds(movement.Frame + 1, 0b01);
        Stand(60);
        Assert.InRange(movement.Latest.Velocity.X, 0, 10);
        Assert.True(movement.Latest.Velocity.Y > 50);

        // The other one had stopped 30 frames ago already: those run again without it.
        uint stopped = movement.Frame - 29;
        Vector3D before = movement.Latest.Position;
        movement.StopWinds(stopped, 0b11);
        Assert.Equal(stopped, movement.Revise(history));
        Assert.True(movement.Latest.Position.Y < before.Y);
        Stand(60);
        Assert.Equal(0, movement.Latest.Velocity.Y, 1);
        return;

        void Stand(uint ticks)
        {
            uint first = movement.Frame;
            for (uint latest = first + 3; latest <= first + ticks; latest += 3)
            {
                PlayerMovementTests.Send(history, latest == First + 3 ? 0 : latest - 3, latest, _ => (0, MovementButtons.None, 0));
                for (int frame = 0; frame < 3; frame++)
                {
                    movement.Advance(history, armed: false);
                }
            }
        }
    }

    private static FloatCurveKey Key(float time, float value) => new(time, value, CurveInterpolation.Linear, 0, 0);

    private static void Near(Vector3D expected, Vector3D actual)
    {
        Assert.Equal(expected.X, actual.X, 1e-3);
        Assert.Equal(expected.Y, actual.Y, 1e-3);
        Assert.Equal(expected.Z, actual.Z, 1e-3);
    }

    // A raider on the ground in a steady wind.
    private static List<CharacterState> Run(Vector3D wind, uint ticks, sbyte forward, double yaw)
    {
        CharacterSimulation simulation = new(TestGameData.Data, default, world: s_floor);
        List<CharacterState> states = [];
        for (uint frame = 1; frame <= ticks; frame++)
        {
            simulation.Blow(null, wind);
            states.Add(simulation.StepOnGround(new CharacterInput(frame, 0), new MovementInput(frame, forward, 0, MovementButtons.None), yaw, Tick,
                GroundMovementParameters.Armed, true, false));
        }

        return states;
    }
}
