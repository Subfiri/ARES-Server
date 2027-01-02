using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World.Movement;

/// <summary>Scrambling up and tumbling down steep ground, with and without the skill Sure-Footed Scrambler. The ramps rise along X.</summary>
public sealed class ScrambleTests
{
    private const sbyte Forward = 126;
    private const double Tick = PawnBlackboard.TickSeconds;
    private const double SkillSeconds = 2;
    private static readonly MovementSkills s_skilled = MovementSkills.None with { ScrambleSeconds = SkillSeconds };

    [Theory]
    [InlineData(40, false)]
    [InlineData(40, true)]
    public void Ground_up_to_the_trigger_angle_is_climbed_without_a_scramble(double degrees, bool skilled)
    {
        List<CharacterState> states = Climb(degrees, 90, skilled, MovementButtons.Sprint);
        Assert.All(states, state => Assert.False(state.Scramble.Active));
        Assert.All(states, state => Assert.False(state.Body!.Value.Airborne));
        Assert.Equal(LocoMode.Sprinting, states[^1].Locomotion);
    }

    [Theory]
    [InlineData(48)]
    [InlineData(56)]
    [InlineData(62)]
    public void The_skill_keeps_a_sprint_up_steep_ground_going_for_longer(double degrees)
    {
        List<CharacterState> plain = Climb(degrees, 120, false, MovementButtons.Sprint);
        List<CharacterState> skilled = Climb(degrees, 120, true, MovementButtons.Sprint);
        int plainTicks = Sustained(plain);
        int skilledTicks = Sustained(skilled);

        // Steeper ground takes the time faster.
        double drain = Math.Round(PawnBlackboard.TimePerTick * degrees / ScrambleParameters.TriggerDegrees);
        Assert.InRange(plainTicks, (300 / drain) - 2, (300 / drain) + 2);
        Assert.InRange(skilledTicks, (1500 / drain) - 3, (1500 / drain) + 3);
        Assert.True(Highest(skilled) > Highest(plain) + 100, $"{Highest(skilled)} with the skill, {Highest(plain)} without");

        // No snap back into the air, and no faster than a run once it scrambles.
        Assert.All(skilled.Take(skilledTicks), state => Assert.False(state.Body!.Value.Airborne));
        CharacterState late = skilled[skilledTicks - 1];
        // Near the steepest ground the raider's body brushes against the slope.
        Assert.InRange(Speed(late), degrees < 60 ? 200 : 100, GroundMovementParameters.Unarmed.MaximumSpeed);
        Assert.Equal(ScrambleParameters.DecaySeconds / Tick * PawnBlackboard.TimePerTick, late.Scramble.DecayTimer);
    }

    [Fact]
    public void A_scramble_runs_out_and_the_raider_tumbles_down()
    {
        List<CharacterState> states = Climb(52, 200, false, MovementButtons.Sprint);
        ScrambleState[] order = [.. states.Select(state => state.Scramble.State).SkipWhile(state => state == ScrambleState.None).Aggregate(new List<ScrambleState>(),
            (seen, state) =>
            {
                if (seen.Count == 0 || seen[^1] != state)
                {
                    seen.Add(state);
                }

                return seen;
            }).Take(3)];
        Assert.Equal([ScrambleState.Sustained, ScrambleState.Decaying, ScrambleState.Tumbling], order);
        int tumbled = states.FindIndex(state => state.Scramble.Tumbling);
        Assert.True(states[tumbled + 15].Velocity.X < -200);
        // The feet settling on the ground below add some height.
        Assert.All(states.Where(state => state.Scramble.Tumbling), state => Assert.InRange(Speed(state), 0, ScrambleParameters.MaximumTumbleSpeed + 70));
    }

    [Fact]
    public void Without_a_sprint_the_raider_slips_at_once()
    {
        List<CharacterState> states = Climb(52, 30, true, MovementButtons.None);
        ScrambleStatus first = states.First(state => state.Scramble.Active).Scramble;
        Assert.Equal((ScrambleState.Decaying, 0, 0), (first.State, first.Timer, first.DecayTimer));
        Assert.True(first.Force > 0);
        Assert.DoesNotContain(states, state => state.Scramble.State == ScrambleState.Sustained);
        Assert.True(states[^1].Velocity.X < 0);
    }

    [Theory]
    [InlineData(MovementButtons.None)]
    [InlineData(MovementButtons.Sprint | MovementButtons.Jump)]
    public void Letting_go_of_the_sprint_or_pressing_jump_ends_the_climb(MovementButtons after)
    {
        CharacterSimulation simulation = OnRamp(52, s_skilled);
        for (uint frame = 1; frame <= 10; frame++)
        {
            Step(simulation, frame, MovementButtons.Sprint);
        }

        Assert.Equal(ScrambleState.Sustained, simulation.State.Scramble.State);
        ScrambleStatus slipping = Step(simulation, 11, after).Scramble;
        Assert.Equal((ScrambleState.Decaying, 0, 0), (slipping.State, slipping.Timer, slipping.DecayTimer));
    }

    [Fact]
    public void Ground_steeper_than_65_degrees_carries_nobody()
    {
        foreach (bool skilled in new[] { false, true })
        {
            List<CharacterState> states = Climb(69, 30, skilled, MovementButtons.Sprint);
            Assert.True(states[5].Body!.Value.Airborne);
            Assert.All(states.Skip(2), state => Assert.False(state.Scramble.Active));
            Assert.True(states[^1].Position.Z < states[0].Position.Z);
        }
    }

    [Fact]
    public void A_landing_on_steep_ground_starts_a_tumble_on_the_next_tick()
    {
        CharacterSimulation simulation = CharacterSimulation.From(TestGameData.Data, new CharacterState(0, new Vector3D(0, 0, 60), false), Ramp(52), s_skilled);
        uint frame = 0;
        do
        {
            frame++;
            Step(simulation, frame, MovementButtons.Sprint);
        }
        while (simulation.State.Body!.Value.Airborne);

        Assert.False(simulation.State.Scramble.Active);
        CharacterState next = Step(simulation, frame + 1, MovementButtons.Sprint);
        Assert.True(next.Scramble.Tumbling);
        // The tumble's second, less its first tick on ground this steep.
        Assert.InRange(next.Scramble.Timer, 574, 580);
    }

    [Fact]
    public void A_tumble_that_has_lasted_its_time_turns_into_a_slide()
    {
        CharacterSimulation simulation = CharacterSimulation.From(TestGameData.Data, new CharacterState(0, new Vector3D(0, 0, 60), false), Ramp(52));
        uint frame = 0;
        while (simulation.State.Slide is null && frame < 200)
        {
            frame++;
            Step(simulation, frame, MovementButtons.None, 0);
        }

        // The press tick ends the tumble, the ground movement under the slide's first ticks starts to slip again and the slide then drops it.
        CharacterState pressed = simulation.State;
        Assert.True(pressed.Slide!.Value.FromTumble);
        Assert.False(pressed.Scramble.Active);
        Assert.NotEqual(CharacterStance.Slide, pressed.Stance);
        Assert.True(Step(simulation, frame + 1, MovementButtons.None, 0).Scramble.Active);
        CharacterState sliding = Step(simulation, frame + 2, MovementButtons.None, 0);
        Assert.Equal(CharacterStance.Slide, sliding.Stance);
        Assert.NotEqual(LocoMode.Sprinting, sliding.MovementLocomotion);
        for (uint later = 3; later <= 4; later++)
        {
            Assert.Equal(sliding.Scramble, Step(simulation, frame + later, MovementButtons.None, 0).Scramble);
        }

        CharacterState on = Step(simulation, frame + 5, MovementButtons.None, 0);
        Assert.Equal((CharacterStance.Slide, false), (on.Stance, on.Scramble.Active));
    }

    [Fact]
    public void A_slide_down_steep_ground_goes_on_without_the_crouch_button()
    {
        (CharacterSimulation simulation, uint frame) = Tumbling(52);
        while (simulation.State.Slide is null && frame < 200)
        {
            frame++;
            Step(simulation, frame, MovementButtons.None, 0);
        }

        const int Cancelled = (int)(SlideMovementParameters.MinimumCancelSeconds / Tick);
        for (int tick = 0; tick < Cancelled + 30; tick++)
        {
            frame++;
            Step(simulation, frame, MovementButtons.None, 0);
        }

        Assert.True(simulation.State.Slide!.Value.Ticks > Cancelled);
        Assert.Equal(CharacterStance.Slide, simulation.State.Stance);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_tumble_goes_on_while_ground_movement_takes_over_from_a_landing_or_a_roll(bool lands)
    {
        (CharacterSimulation tumbling, uint frame) = Tumbling(52);
        CharacterState before = tumbling.State;
        Vector3D falling = new(0, 0, -1500);
        CharacterState left = lands
            ? before with { Landing = HeavyLandingMovement.Begin(TestGameData.Data, 700, falling, falling, 0) with { Ticks = 200 }, LandingBlend = (0, 15) }
            : before with
            {
                Roll = DodgeRollMovement.Begin(DodgeRollMovement.Select(false), new MovementInput(frame, 0, 0, MovementButtons.None), 0, before.Velocity, 0),
                RollExitTicks = 1,
            };
        CharacterSimulation simulation = CharacterSimulation.From(TestGameData.Data, left, Ramp(52));
        for (uint tick = 1; tick <= 2; tick++)
        {
            CharacterState plain = Step(tumbling, frame + tick, MovementButtons.None, 0);
            CharacterState blended = Step(simulation, frame + tick, MovementButtons.None, 0);

            // The slope pushes for both movements, while the time runs down only once.
            Assert.Equal(plain.Scramble.Timer, blended.Scramble.Timer);
            Assert.True(blended.Scramble.Force > plain.Scramble.Force);
            Assert.InRange(Speed(blended), Speed(before), ScrambleParameters.MaximumTumbleSpeed + 70);
        }
    }

    [Theory]
    [InlineData(52)]
    [InlineData(60)]
    public void A_raider_shot_down_on_steep_ground_goes_on_tumbling(double degrees)
    {
        (CharacterSimulation simulation, uint frame) = Tumbling(degrees);
        CharacterState before = simulation.State;
        List<CharacterState> dying = [];
        while (simulation.State.Downed is not { Stage: DownedStage.Downed, Node.Ticks: > 3 } && dying.Count < 300)
        {
            frame++;
            dying.Add(simulation.StepDowned(new CharacterInput(frame, 0), new MovementInput(frame, 0, 0, MovementButtons.None), 0, Tick, new VitalInput(VitalStatus.Downed), true, true));
        }

        Assert.Equal(DownedStage.Downed, simulation.State.Downed!.Stage);
        Assert.All(dying, state => Assert.True(state.Scramble.Tumbling));
        Assert.All(dying, state => Assert.True(state.Scramble.Force >= before.Scramble.Force));
        // The raider keeps its speed down the slope, which near the most a tumble reaches varies a little.
        Assert.All(dying.Where(state => state.Downed!.Stage == DownedStage.Dying), state => Assert.True(state.Velocity.X < before.Velocity.X * 0.9));
    }

    [Fact]
    public void A_jump_out_of_a_scramble_goes_away_from_the_slope()
    {
        CharacterSimulation simulation = OnRamp(52, s_skilled);
        for (uint frame = 1; frame <= 12; frame++)
        {
            Step(simulation, frame, MovementButtons.Sprint);
        }

        uint next = 13;
        CharacterState before = simulation.State;
        while (simulation.State.Body!.Value is { Airborne: false })
        {
            before = simulation.State;
            Step(simulation, next, MovementButtons.Jump | (next == 13 ? 0 : MovementButtons.PreviousJump));
            next++;
        }

        // Half the speed it had along the slope, back down.
        Assert.True(before.Velocity.X > 0);
        Assert.Equal(before.Velocity.X - (Speed(before) / 2), simulation.State.Velocity.X, 25.0);
        Assert.True(simulation.State.Velocity.Z > 600);
        Step(simulation, next, MovementButtons.None);
        Assert.False(simulation.State.Scramble.Active);
    }

    [Theory]
    [InlineData(500, true)]
    [InlineData(10, false)]
    public void A_vault_onto_something_holds_the_scramble_and_one_over_it_drops_it(float halfDepth, bool held)
    {
        const PlacementFlags Blocks = PlacementFlags.BlocksPawn | PlacementFlags.BlocksClimbable;
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("floor", boxes: [SyntheticMaps.Box(new Vector3(4000, 4000, 10))])), cell, SyntheticMaps.At(0, 0, -10), Blocks);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("block", boxes: [SyntheticMaps.Box(new Vector3(halfDepth, 500, 57.5f))])), cell,
            SyntheticMaps.At(90 + halfDepth, 0, 57.5), Blocks);
        CollisionWorld world = new(builder.Build());
        CharacterSimulation simulation = new(TestGameData.Data, new Vector3D(-100, 0, 0), world: world);
        uint frame = 1;
        for (; frame <= 10; frame++)
        {
            Vault(0);
        }

        Assert.NotNull(Vault(1UL << VaultParameters.RequestBit).Vault);
        while (simulation.State.Nodes.VaultEntrySlot >= 0)
        {
            frame++;
            Vault(0);
        }

        // The tumble of a climb up steep ground, which a vault ends.
        ScrambleStatus tumbling = new(ScrambleState.Tumbling, 424, 0, 0.6);
        simulation = CharacterSimulation.From(TestGameData.Data, simulation.State with { LastScramble = (tumbling, frame), Locomotion = LocoMode.Sprinting }, world);
        for (int tick = 0; tick < 4; tick++)
        {
            frame++;
            Assert.True(Vault(0).Vaulting);
        }

        Assert.Equal(held ? tumbling : default, simulation.State.Scramble);
        Assert.Equal(held ? LocoMode.Sprinting : LocoMode.Running, simulation.State.Locomotion);
        return;

        CharacterState Vault(ulong claims) =>
            simulation.StepOnGround(new CharacterInput(frame, claims), new MovementInput(frame, Forward, 0, MovementButtons.None), 0, Tick, GroundMovementParameters.Unarmed,
                steerAboveMaximum: true, fixBrakingOvershoot: true, vaults: TestGameData.Data.Movement.Vaults(armed: false, exhausted: false));
    }

    [Fact]
    public void A_dodge_roll_up_steep_ground_is_turned_back_down()
    {
        CharacterSimulation simulation = OnRamp(52, MovementSkills.None);
        for (uint frame = 1; frame <= 6; frame++)
        {
            Step(simulation, frame, MovementButtons.Sprint);
        }

        CharacterState pressed = Step(simulation, 7, MovementButtons.Sprint | MovementButtons.DodgeRoll);
        Assert.True(pressed.Roll!.Value.Direction.X > 0.9);
        CharacterState rolling = Step(simulation, 8, MovementButtons.Sprint);
        Assert.True(rolling.Rolling);
        Assert.True(rolling.Scramble.Tumbling);
        Assert.True(rolling.Roll!.Value.Direction.X < -0.9);
        for (uint frame = 9; frame <= 16; frame++)
        {
            Step(simulation, frame, MovementButtons.Sprint);
        }

        Assert.True(simulation.State.Velocity.X < 0);
    }

    [Fact]
    public void The_timers_follow_the_slope_like_the_games_own()
    {
        Vector3D normal = Normal(47.1);
        ScrambleStatus status = ScrambleMovement.Update(default, normal, false, new Vector3D(400, 0, 400), false, false, ScrambleParameters.SustainSeconds);
        Assert.Equal(new ScrambleStatus(ScrambleState.Sustained, 1500, 1200), status);
        status = ScrambleMovement.Update(status, normal, false, new Vector3D(400, 0, 400), false, false, ScrambleParameters.SustainSeconds);
        Assert.Equal(1479, status.Timer);
        status = ScrambleMovement.Update(status with { Timer = 1210 }, normal, false, new Vector3D(400, 0, 400), false, false, ScrambleParameters.SustainSeconds);
        Assert.Equal((ScrambleState.Decaying, 1189), (status.State, status.Timer));

        // What is left of the time scales the input.
        Assert.Equal(1189 / 1200.0, ScrambleMovement.Input(status, new Vector3D(1, 0, 0)).X, 9);
        Assert.Equal(1, ScrambleMovement.Input(default, new Vector3D(1, 0, 0)).X);
    }

    [Theory]
    [InlineData(-23, 108, 155, -95)]
    [InlineData(23, -108, 155, 0)]
    public void A_take_off_pushes_by_half_the_speed_when_it_goes_uphill(double x, double y, double z, double push)
    {
        // Downhill is -Y.
        const double Radians = 50.3 * Math.PI / 180;
        Vector3D normal = new(0, -Math.Sin(Radians), Math.Cos(Radians));
        Vector3D velocity = ScrambleMovement.TakeOff(new ScrambleStatus(ScrambleState.Decaying), normal, new Vector3D(x, y, z));
        Assert.Equal((x, z), (velocity.X, velocity.Z));
        Assert.Equal(y + push, velocity.Y, 1.0);
        Assert.Equal(new Vector3D(x, y, z), ScrambleMovement.TakeOff(default, normal, new Vector3D(x, y, z)));
    }

    [Fact]
    public void A_state_nothing_runs_lasts_for_two_ticks()
    {
        ScrambleStatus tumbling = new(ScrambleState.Tumbling, 500);
        CharacterState state = new(10, default, false) { LastScramble = (tumbling, 8) };
        Assert.Equal(tumbling, state.Scramble);
        Assert.Equal(default, (state with { Frame = 11 }).Scramble);
    }

    [Fact]
    public void Frames_show_the_scramble()
    {
        ScrambleStatus tumbling = new(ScrambleState.Tumbling, 437, 0, 0.5);
        ScrambleStatus sustained = new(ScrambleState.Sustained, 1458, 1200);
        ulong scrambling = TestGameData.Flags.Scrambling;
        Assert.Equal((0UL, 0UL, 0UL, 0UL, 0UL), Shown(default));
        Assert.Equal((1UL, 1458UL, 1200UL, 0UL, scrambling), Shown(sustained));
        Assert.Equal((3UL, 437UL, 0UL, 32UL, scrambling | TestGameData.Flags.Tumbling), Shown(tumbling));
        return;

        static (ulong State, ulong Timer, ulong Decay, ulong Force, ulong Tags) Shown(ScrambleStatus scramble)
        {
            const uint Latest = 1000;
            CharacterState state = new(Latest, default, false) { LastScramble = (scramble, Latest) };
            IReadOnlyDictionary<int, PendulumSlot> frame = PawnBlackboardFrames.State(TestGameData.Data, Latest, new PawnMotion(state.Position, state.Velocity, 0, state), 0);
            return (Value(PawnBlackboard.ActionStateSlot, PawnBlackboard.ScrambleStateField), Value(PawnBlackboard.ActionStateSlot, PawnBlackboard.ScrambleTimerField),
                Value(PawnBlackboard.ActionStateSlot, PawnBlackboard.ScrambleDecayField), Value(PawnBlackboard.ActionStateSlot, PawnBlackboard.SlopeForceField),
                Value(PawnBlackboard.GraphStateSlot, PawnBlackboard.GraphTagsField) & (TestGameData.Flags.Scrambling | TestGameData.Flags.Tumbling));

            ulong Value(int slot, int field) => PendulumCodec.Integer(PendulumRegistry.Descriptors[frame[slot].DescriptorId!.Value].Fields[field], frame[slot].Value);
        }
    }

    // The ticks a raider runs at a ramp, straight up it.
    private static List<CharacterState> Climb(double degrees, uint ticks, bool skilled, MovementButtons buttons)
    {
        CharacterSimulation simulation = OnRamp(degrees, skilled ? s_skilled : MovementSkills.None);
        return [.. Enumerable.Range(1, (int)ticks).Select(frame => Step(simulation, (uint)frame, buttons))];
    }

    // A raider who fell onto a ramp and has tumbled down it for a few ticks, and the latest tick.
    private static (CharacterSimulation Simulation, uint Frame) Tumbling(double degrees)
    {
        CharacterSimulation simulation = CharacterSimulation.From(TestGameData.Data, new CharacterState(0, new Vector3D(0, 0, 60), false), Ramp(degrees));
        uint frame = 0;
        while (simulation.State.Scramble is not { Tumbling: true, Timer: < 400 })
        {
            frame++;
            Assert.True(frame < 100);
            Step(simulation, frame, MovementButtons.None, 0);
        }

        return (simulation, frame);
    }

    // How long the sprint keeps the first scramble up.
    private static int Sustained(List<CharacterState> states) =>
        states.SkipWhile(state => !state.Scramble.Active).TakeWhile(state => state.Scramble.State == ScrambleState.Sustained).Count();

    private static double Highest(List<CharacterState> states) => states.Max(state => state.Position.Z);

    private static double Speed(CharacterState state) =>
        Math.Sqrt((state.Velocity.X * state.Velocity.X) + (state.Velocity.Y * state.Velocity.Y) + (state.Velocity.Z * state.Velocity.Z));

    private static Vector3D Normal(double degrees) => new(-Math.Sin(degrees * Math.PI / 180), 0, Math.Cos(degrees * Math.PI / 180));

    private static CharacterState Step(CharacterSimulation simulation, uint frame, MovementButtons buttons, sbyte forward = Forward) =>
        simulation.StepOnGround(new CharacterInput(frame, 0), new MovementInput(frame, forward, 0, buttons), 0, Tick, GroundMovementParameters.Unarmed,
            steerAboveMaximum: true, fixBrakingOvershoot: true, sprint: SprintMovementParameters.Unarmed, slide: SlideMovementParameters.Default);

    // A raider in a sprint at the foot of a ramp.
    private static CharacterSimulation OnRamp(double degrees, MovementSkills skills) => CharacterSimulation.From(TestGameData.Data, new CharacterState(0, default, false)
    {
        Velocity = new Vector3D(300, 0, 0),
        Locomotion = LocoMode.Sprinting,
        MovementLocomotion = LocoMode.Sprinting,
    }, Ramp(degrees), skills);

    private static CollisionWorld Ramp(double degrees)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("slope", boxes: [SyntheticMaps.Box(new Vector3(20000, 2000, 10))])), cell,
            SyntheticMaps.At(0, 0, -10 / Math.Cos(degrees * Math.PI / 180), SyntheticMaps.Rotation(-degrees, 0, 1, 0)), PlacementFlags.BlocksPawn);
        return new CollisionWorld(builder.Build());
    }
}
