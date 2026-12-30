using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The wind of a map condition: it pushes a raider outdoors, and drains their shield.</summary>
public sealed class StormWindTests
{
    private const int Seed = 123456789;
    private const double Precision = 1e-6;

    // Strong for 100 s, then calm for 100 s, over and over.
    private static readonly WindExposure s_gusts = new([Key(0, 1), Key(100, 1), Key(100.01f, 0), Key(200, 0)]);
    private static readonly WindExposure s_steady = new([Key(0, 1), Key(900, 1)]);
    private static readonly IndoorVolumePlacement s_house = new("Cell", "House", IndoorVolumeKind.Indoor, new Vector3D(5000, 0, 100), default, new Vector3D(500, 500, 200));

    [Fact]
    public void The_wind_blows_one_way_all_raid_and_comes_and_goes_with_its_curve()
    {
        StormWind wind = Wind(s_gusts);
        Vector3D push = wind.On(default, false, 0).Push;

        Assert.Equal(1, Length(push), Precision);
        Assert.Equal(0, push.Z);
        Assert.Equal(push, wind.On(new Vector3D(-90000, 4000, 300), true, 99).Push);
        Assert.Equal(push, wind.On(default, false, 250).Push);
        Assert.False(wind.On(default, false, 150).Blows);
        Assert.NotEqual(push, new StormWind(s_gusts, new IndoorSpaces([], []), Seed + 1).On(default, false, 0).Push);
    }

    [Fact]
    public void The_wind_does_not_reach_indoors()
    {
        StormWind wind = Wind(s_steady);
        Assert.Equal(new CharacterWind(true, default), wind.On(new Vector3D(5000, 0, 0), false, 0));
        Assert.False(wind.On(new Vector3D(6000, 0, 0), false, 0).Indoors);
    }

    [Theory]
    [InlineData(400, 1, 500)]
    [InlineData(300, 1, 375)]
    [InlineData(600, 1, 700)]
    [InlineData(400, -1, 300)]
    [InlineData(1000, -1, 800)]
    [InlineData(400, 0, 400)]
    public void The_wind_changes_the_ground_speed_by_a_quarter_at_most(double maximum, double alignment, double expected)
    {
        Vector3D push = new(1, 0, 0);
        Vector3D velocity = alignment == 0 ? new Vector3D(0, 250, 0) : new Vector3D(250 * alignment, 0, 0);
        Assert.Equal(expected, StormWind.GroundSpeed(maximum, velocity, push), 3);
        Assert.Equal(maximum, StormWind.GroundSpeed(maximum, velocity, default));
        Assert.Equal(maximum, StormWind.GroundSpeed(maximum, default, push));
    }

    [Fact]
    public void The_wind_carries_a_character_in_the_air_and_helps_or_brakes_a_slide()
    {
        Vector3D push = new(0, 1, 0);
        Assert.Equal(new Vector3D(100, 200, -50), StormWind.InAir(new Vector3D(100, 0, -50), push, 0.5));
        Assert.Equal(1.05, StormWind.SlideInput(push, push).Y, Precision);
        Assert.Equal(-0.9, StormWind.SlideInput(new Vector3D(0, -1, 0), push).Y, Precision);
        Assert.Equal(new Vector3D(0.3, 0.4, 0), StormWind.SlideInput(new Vector3D(0.3, 0.4, 0), default));
    }

    [Fact]
    public void A_character_runs_faster_along_the_wind_than_against_it()
    {
        double still = Run(null, 0);
        CharacterWind wind = new(false, new Vector3D(1, 0, 0));
        Assert.Equal(GroundMovementParameters.Armed.MaximumSpeed, still, 3);
        Assert.Equal(StormWind.GroundSpeed(still, new Vector3D(1, 0, 0), wind.Push), Run(wind, 0), 1);
        Assert.Equal(StormWind.GroundSpeed(still, new Vector3D(-1, 0, 0), wind.Push), Run(wind, Math.PI), 1);

        // Indoors nothing changes.
        Assert.Equal(still, Run(new CharacterWind(true, default), 0));
    }

    [Fact]
    public void A_frame_tells_the_client_that_the_wind_moves_its_character()
    {
        PendulumSlot shown = Action(new CharacterWind(false, new Vector3D(1, 0, 0)));
        Assert.Equal(PawnBlackboard.WindStormMapCondition, Value(shown, PawnBlackboard.ActionMapConditionField));
        Assert.Equal(2048UL, Value(shown, PawnBlackboard.ActionWindIntensityField));
        Assert.Equal(0UL, Value(shown, PawnBlackboard.ActionFlagsField) & PawnBlackboard.IndoorsActionFlag);

        PendulumSlot indoors = Action(new CharacterWind(true, default));
        Assert.Equal(PawnBlackboard.WindStormMapCondition, Value(indoors, PawnBlackboard.ActionMapConditionField));
        Assert.Equal(0UL, Value(indoors, PawnBlackboard.ActionWindIntensityField));
        Assert.Equal(PawnBlackboard.IndoorsActionFlag, Value(indoors, PawnBlackboard.ActionFlagsField) & PawnBlackboard.IndoorsActionFlag);

        Assert.Equal(0UL, Value(Action(null), PawnBlackboard.ActionMapConditionField));
        return;

        static PendulumSlot Action(CharacterWind? wind) =>
            PawnBlackboardFrames.State(TestGameData.Data, PawnBlackboardFrames.FirstTick, new PawnMotion(default, Yaw: 0) { Wind = wind }, 0)[PawnBlackboard.ActionStateSlot];

        static ulong Value(PendulumSlot slot, int field) => PendulumCodec.Integer(PendulumRegistry.Descriptors[slot.DescriptorId!.Value].Fields[field], slot.Value);
    }

    [Fact]
    public void The_strong_wind_drains_the_shield_and_nothing_else()
    {
        RaidPlayer player = new ScriptedPlayer(loadout: ShieldTests.WithShield()).Member;
        WindShieldDrain drain = new(s_steady);
        double shield = player.Vitals.Shield.Health;
        double health = player.Vitals.Health;

        Drain(true, 0, 10);
        Assert.Equal(shield - (10 * s_steady.ShieldDrain), player.Vitals.Shield.Health, Precision);
        Drain(false, 10, 20);
        Assert.Equal(shield - (10 * s_steady.ShieldDrain), player.Vitals.Shield.Health, Precision);
        player.Sheltered = true;
        Drain(true, 20, 30);
        Assert.Equal(shield - (10 * s_steady.ShieldDrain), player.Vitals.Shield.Health, Precision);
        player.Sheltered = false;
        player.Invulnerable = true;
        Drain(true, 30, 40);
        Assert.Equal(shield - (10 * s_steady.ShieldDrain), player.Vitals.Shield.Health, Precision);
        player.Invulnerable = false;
        Drain(true, 40, 2000);
        Assert.Equal((0, health), (player.Vitals.Shield.Health, player.Vitals.Health));
        return;

        void Drain(bool blows, int from, int until)
        {
            for (int quarter = from * 4; quarter <= until * 4; quarter++)
            {
                drain.Advance(player, blows, quarter / 4.0);
            }
        }
    }

    [Fact]
    public void A_raid_with_the_condition_has_its_wind_and_a_regular_one_has_none()
    {
        ScriptedPlayer session = new(loadout: ShieldTests.WithShield(), condition: TestGameData.Data.MapConditions["WindStorm"] with { Wind = s_steady });
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        double shield = session.Member.Vitals.Shield.Health;
        for (int step = 0; step < 100; step++)
        {
            session.Service(at += 0.05);
        }

        CharacterWind wind = Assert.NotNull(session.Channels.SimulatedCharacter!.Value.Wind);
        Assert.Equal(session.Raid.Hazards.Wind!.On(session.Member.Spawn.Location, false, 0), wind);
        Assert.Equal(!wind.Indoors, session.Member.Vitals.Shield.Health < shield);
        Assert.Equal("/Script/Angelscript.Turbulence", Assert.Single(WorldState.KnownActors(TestGameData.Data.MapConditions["WindStorm"])).ScriptClass);

        ScriptedPlayer regular = new();
        Assert.Null(regular.Raid.Hazards.Wind);
        Assert.Null(regular.Member.WindDrain);
    }

    [Fact]
    public void The_wind_keeps_to_the_raids_time_over_skipped_frames_and_after_a_reconnect()
    {
        // Strong for five seconds, calm for five.
        const double HalfSeconds = 5;
        WindExposure gusts = new([Key(0, 1), Key(4.99f, 1), Key(5, 0), Key(10, 0)]);
        ScriptedPlayer session = new(condition: TestGameData.Data.MapConditions["WindStorm"] with { Wind = gusts });
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);
        Until(session, 4);
        Blows(session, true);

        // The gust ends while none of the client's inputs arrive.
        Step(session, 45);
        Blows(session, false);

        // A new connection counts its frames from the start again.
        ScriptedPlayer again = new(session, session.Principal.UserId, reserved: true);
        again.Possess();
        (frame, at) = again.Settle(30, at);
        Until(again, 9);
        Blows(again, false);
        Until(again, 1);
        Blows(again, true);
        return;

        void Until(ScriptedPlayer player, double phase)
        {
            for (int step = 0; Math.Abs((player.Raid.WorldSeconds(at) % (2 * HalfSeconds)) - phase) > 0.1; step++)
            {
                Assert.True(step < 200);
                Step(player);
            }
        }

        void Step(ScriptedPlayer player, uint frames = 3)
        {
            player.Input(frame, frame + frames);
            (frame, at) = (frame + frames, at + (frames * PawnBlackboard.TickSeconds));
            player.Service(at);
        }

        static void Blows(ScriptedPlayer player, bool expected)
        {
            CharacterWind wind = Assert.NotNull(player.Channels.SimulatedCharacter!.Value.Wind);
            Assert.Equal((false, expected), (wind.Indoors, wind.Blows));
        }
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    public void A_downed_raider_is_out_of_the_wind_by_the_capsule_they_lie_on(bool exited, bool lies, bool crouched)
    {
        CharacterState state = new(1, default, false) { Downed = new DownedCharacter { Exited = exited, Crouched = lies } };
        Assert.Equal(crouched, state.OnCrouchedCapsule);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_time_and_invalid_step_inputs_do_not_poison_wind_math(double badValue)
    {
        StormWind wind = Wind(s_steady);
        Vector3D push = new(1, 0, 0);
        Vector3D velocity = new(100, 200, -50);

        Assert.False(wind.StrongAt(badValue));
        Assert.False(wind.On(default, false, badValue).Blows);
        Assert.Equal(velocity, StormWind.InAir(velocity, push, badValue));
        Assert.Equal(velocity, StormWind.InAir(velocity, push, 0));
        Assert.Equal(velocity, StormWind.InAir(velocity, push, -0.5));
        Assert.Equal(400, StormWind.GroundSpeed(400, new Vector3D(badValue, 0, 0), push));
        Assert.Equal(velocity, StormWind.SlideInput(velocity, new Vector3D(badValue, 0, 0)));
    }

    private static StormWind Wind(WindExposure exposure) => new(exposure, new IndoorSpaces([s_house], []), Seed);

    private static FloatCurveKey Key(float time, float value) => new(time, value, CurveInterpolation.Linear, 0, 0);

    // The speed of an armed character that has run for two seconds.
    private static double Run(CharacterWind? wind, double yaw)
    {
        CharacterSimulation simulation = new(TestGameData.Data, default);
        CharacterState state = default;
        for (uint frame = 1; frame <= 60; frame++)
        {
            simulation.Blow(wind);
            state = simulation.StepOnGround(new CharacterInput(frame, 0), new MovementInput(frame, PendulumInput.MovementAxisMaximum, 0, MovementButtons.None), yaw,
                PawnBlackboard.TickSeconds, GroundMovementParameters.Armed, true, false);
        }

        return Length(state.Velocity);
    }

    private static double Length(Vector3D vector) => Math.Sqrt((vector.X * vector.X) + (vector.Y * vector.Y) + (vector.Z * vector.Z));
}
