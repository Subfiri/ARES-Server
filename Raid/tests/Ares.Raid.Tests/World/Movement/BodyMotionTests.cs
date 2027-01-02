using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World.Movement;

public sealed class BodyMotionTests
{
    private const double Tick = PawnBlackboard.TickSeconds;

    [Fact]
    public void A_walk_on_level_ground_keeps_its_height_and_covers_its_speed()
    {
        CollisionWorld world = World();
        BodyState body = BodyMotion.Start(world, new Vector3D(-1000, 0, 0));
        Assert.False(body.Airborne);

        for (uint frame = 1; frame <= 30; frame++)
        {
            body = BodyMotion.Move(world, BodyMotion.Begin(body, frame, false), new Vector3D(300, 0, 0), Tick);
        }

        Assert.False(body.Airborne);
        Assert.Equal(-700, body.Position.X, 6);
        Assert.Equal(0, body.Position.Z, 6);
        Assert.Equal((300, 0), (body.Velocity.X, body.Velocity.Y));
        Assert.Equal(0, body.Velocity.Z, 9);
        Assert.True(body.Ground.Carries);
    }

    [Fact]
    public void A_jump_takes_off_after_its_delay_rises_with_the_jump_speed_and_lands()
    {
        CollisionWorld world = World();
        BodyState body = BodyMotion.Start(world, new Vector3D(-1000, 0, 0));
        uint frame = 10;
        body = BodyMotion.Move(world, BodyMotion.Begin(body, frame, true), default, Tick);
        Assert.Equal(frame, body.JumpRequestedAt);

        while (!body.Airborne)
        {
            frame++;
            body = BodyMotion.Move(world, BodyMotion.Begin(body, frame, false), default, Tick);
        }

        Assert.Equal(10u + (uint)AirMovementParameters.JumpDelayTicks, frame);
        Assert.True(body.Jumping);
        Assert.Null(body.JumpRequestedAt);
        const double First = AirMovementParameters.JumpSpeed - (AirMovementParameters.FallAcceleration * Tick);
        Assert.Equal(First, body.Velocity.Z, 6);
        Assert.Equal(First * Tick, body.Position.Z, 6);

        double highest = 0;
        int airTicks = 1;
        while (body.Airborne)
        {
            frame++;
            airTicks++;
            body = BodyMotion.Move(world, BodyMotion.Begin(body, frame, false), default, Tick);
            highest = Math.Max(highest, body.Position.Z);
        }

        // The landing tick is on the ground: the feet passed under it and the landing spring holds them.
        // Semi-implicit steps (speed first) stay below the continuous apex by at most half a tick of the jump speed.
        const double Apex = AirMovementParameters.JumpSpeed * AirMovementParameters.JumpSpeed / (2 * AirMovementParameters.FallAcceleration);
        Assert.InRange(highest, Apex - (AirMovementParameters.JumpSpeed * Tick / 2), Apex);
        Assert.InRange(airTicks, 19, 22);
        Assert.True(body.Landing);
        Assert.False(body.Jumping);
        Assert.InRange(body.Position.Z, -20, 0);

        for (int settle = 0; settle < 30; settle++)
        {
            frame++;
            body = BodyMotion.Move(world, BodyMotion.Begin(body, frame, false), default, Tick);
        }

        // A character that stands still after its landing keeps the height the landing left it at.
        Assert.False(body.Landing);
        Assert.InRange(body.Position.Z, -GroundContactParameters.SettledDistance, GroundContactParameters.SettledDistance);
        Assert.Equal(0, body.Velocity.Z);
    }

    [Fact]
    public void Moving_feet_settle_on_the_ground_and_standing_feet_keep_their_height()
    {
        CollisionWorld world = World();
        BodyState body = BodyMotion.Start(world, new Vector3D(-1000, 0, 1));

        // Standing a little above the ground changes nothing.
        body = BodyMotion.Move(world, BodyMotion.Begin(body, 1, false), default, Tick);
        Assert.Equal(1, body.Position.Z);
        Assert.Equal(0, body.Velocity.Z);

        // One walking tick takes the share of the height that the smoothest path to rest within the settle time covers.
        const double Share = Tick / GroundContactParameters.SettleSeconds;
        const double Pull = 30 * Share * Share * (1 - Share) * (1 - Share) / GroundContactParameters.SettleSeconds;
        body = BodyMotion.Move(world, BodyMotion.Begin(body, 2, false), new Vector3D(30, 0, 0), Tick);
        Assert.Equal(-Pull, body.Velocity.Z, 9);
        Assert.Equal(1 - (Pull * Tick), body.Position.Z, 9);

        for (uint frame = 3; frame < 60; frame++)
        {
            body = BodyMotion.Move(world, BodyMotion.Begin(body, frame, false), new Vector3D(30, 0, 0), Tick);
        }

        Assert.Equal(0, body.Position.Z, 4);
        Assert.InRange(body.Velocity.Z, -0.001, 0);
    }

    [Fact]
    public void A_jump_press_in_the_air_does_not_jump()
    {
        CollisionWorld world = World();
        BodyState body = BodyMotion.Start(world, new Vector3D(-1000, 0, 500));
        Assert.True(body.Airborne);

        body = BodyMotion.Begin(body, 5, true);

        Assert.Null(body.JumpRequestedAt);
        Assert.False(body.Jumping);
    }

    [Fact]
    public void Walking_off_a_ledge_falls_once_the_pill_has_left_it_and_lands_below()
    {
        CollisionWorld world = World();
        BodyState body = BodyMotion.Start(world, new Vector3D(-100, 0, 0));
        uint frame = 0;
        double left = double.NaN;
        while (body.Position.X < 400 && frame < 200)
        {
            frame++;
            body = BodyMotion.Move(world, BodyMotion.Begin(body, frame, false), new Vector3D(300, 0, 0), Tick);
            if (body.Airborne && double.IsNaN(left))
            {
                left = body.Position.X;
            }
        }

        // The upper floor ends at x = 0; the lower one is 300 below.
        Assert.InRange(left, GroundContactParameters.PillRadius, GroundContactParameters.PillRadius + 25);
        Assert.False(body.Airborne);
        Assert.Equal(-300, body.Position.Z, 0);
    }

    [Fact]
    public void A_wall_stops_the_walk_at_the_pill_radius_and_turns_it_along_the_wall()
    {
        CollisionWorld world = World();
        BodyState body = BodyMotion.Start(world, new Vector3D(-1000, 0, 0));
        for (uint frame = 1; frame <= 60; frame++)
        {
            body = BodyMotion.Move(world, BodyMotion.Begin(body, frame, false), new Vector3D(0, 300, 0), Tick);
        }

        // The wall's face is at y = 200.
        Assert.InRange(body.Position.Y, 200 - GroundContactParameters.PillRadius - 0.5, 200 - GroundContactParameters.PillRadius + 0.01);
        Assert.Equal(0, body.Velocity.Y, 3);

        double along = body.Position.X;
        for (uint frame = 61; frame <= 90; frame++)
        {
            body = BodyMotion.Move(world, BodyMotion.Begin(body, frame, false), new Vector3D(200, 200, 0), Tick);
        }

        Assert.Equal(along + 200, body.Position.X, 0);
        Assert.InRange(body.Position.Y, 200 - GroundContactParameters.PillRadius - 0.5, 200 - GroundContactParameters.PillRadius + 0.01);
        Assert.Equal(0, body.Position.Z, 6);
    }

    [Theory]
    [InlineData(200, 1, 178)]
    [InlineData(50, 1, 36)]
    [InlineData(200, 0.5, 189)]
    [InlineData(50, 0.5, 43)]
    [InlineData(200, 0, 200)]
    public void A_wall_takes_a_share_of_the_speed_along_it_up_to_a_most(double along, double loss, double expected)
    {
        CollisionWorld world = World();
        BodyState body = AtTheWall(world, 0);

        body = BodyMotion.Move(world, BodyMotion.Begin(body, 1, false), new Vector3D(along, 300, 0), Tick, loss);

        Assert.Equal(expected, body.Velocity.X, 1);
        Assert.InRange(body.Velocity.Y, 0, 1);
    }

    [Fact]
    public void A_wall_takes_no_speed_from_a_body_in_the_air()
    {
        CollisionWorld world = World();
        BodyState body = AtTheWall(world, 150);
        Assert.True(body.Airborne);

        body = BodyMotion.Move(world, BodyMotion.Begin(body, 1, false), new Vector3D(200, 300, 0), Tick, 1);

        Assert.True(body.Airborne);
        Assert.Equal(200, body.Velocity.X, 1);
        Assert.InRange(body.Velocity.Y, 0, 1);
    }

    [Theory]
    [InlineData(MovementButtons.None, 1)]
    [InlineData(MovementButtons.Crouch, GroundContactParameters.CrouchedWallSpeedLossFactor)]
    public void A_character_walking_against_a_wall_is_slowed_by_its_stance(MovementButtons buttons, double loss)
    {
        CollisionWorld world = World();
        CharacterSimulation simulation = new(TestGameData.Data, AtTheWall(world, 0).Position, world: world);
        GroundMovementParameters parameters = buttons == MovementButtons.Crouch ? GroundMovementParameters.Crouched : GroundMovementParameters.Unarmed;

        // Heading 60 degrees off the wall.
        const double Yaw = Math.PI / 3;
        for (uint frame = 1; frame <= 60; frame++)
        {
            Push(frame);
        }

        Vector3D before = simulation.State.Velocity;
        Vector3D unhindered = FlatGroundMovement.StepVelocity(before, FlatGroundMovement.Direction(new MovementInput(61, 126, 0, buttons), Yaw),
            FlatGroundMovement.Level, PawnBlackboard.TickSeconds, parameters, true, true);
        Vector3D after = Push(61).Velocity;

        // The speed has settled where the tick's acceleration along the wall makes up for the loss.
        Assert.InRange(after.X, 10, 80);
        Assert.Equal(before.X, after.X, 1);
        Assert.Equal(unhindered.X * (1 - (GroundContactParameters.WallSpeedLossShare * loss)), after.X, 1);
        return;

        CharacterState Push(uint frame) =>
            simulation.StepOnGround(new CharacterInput(frame, 0), new MovementInput(frame, 126, 0, buttons), Yaw, PawnBlackboard.TickSeconds,
                GroundMovementParameters.Unarmed, steerAboveMaximum: true, fixBrakingOvershoot: true);
    }

    [Fact]
    public void A_body_pushed_out_of_a_wall_moves_no_faster_than_it_was_asked_to()
    {
        CollisionWorld world = World();
        // Placed with its pill a few units into the wall, whose face is at y = 200.
        BodyState body = BodyMotion.Start(world, new Vector3D(-1000, 200 - GroundContactParameters.PillRadius + 5, 0));
        BodyState moved = BodyMotion.Move(world, BodyMotion.Begin(body, 1, false), new Vector3D(2, 0, 0), Tick);

        Assert.True(moved.Position.Y < body.Position.Y);
        Assert.InRange(Math.Sqrt((moved.Velocity.X * moved.Velocity.X) + (moved.Velocity.Y * moved.Velocity.Y)), 0, 2 + 1e-9);
    }

    [Fact]
    public void Ground_lower_than_the_knees_is_stepped_onto_and_does_not_block()
    {
        CollisionWorld world = World();
        BodyState body = BodyMotion.Start(world, new Vector3D(-1000, -400, 0));
        for (uint frame = 1; frame <= 40; frame++)
        {
            body = BodyMotion.Move(world, BodyMotion.Begin(body, frame, false), new Vector3D(0, -300, 0), Tick);
        }

        // A platform 20 high starts at y = -500.
        Assert.Equal(-800, body.Position.Y, 6);
        Assert.False(body.Airborne);
        Assert.Equal(20, body.Position.Z, 1);
    }

    [Theory]
    [InlineData(20, true)]
    [InlineData(50, true)]
    [InlineData(64, true)]
    [InlineData(67, false)]
    public void A_slope_carries_the_character_up_to_the_walkable_angle(double degrees, bool walkable)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("slope", boxes: [SyntheticMaps.Box(new Vector3(2000, 2000, 10))])), cell,
            SyntheticMaps.At(0, 0, 0, SyntheticMaps.Rotation(degrees, 0, 1, 0)), PlacementFlags.BlocksPawn);
        CollisionWorld world = new(builder.Build());
        double height = world.GroundHeight(0, 0, 500, 1000, PlacementFlags.BlocksPawn)!.Value;

        GroundContact ground = BodyMotion.Probe(world, new Vector3D(0, 0, height));

        Assert.True(ground.Supported);
        Assert.Equal(walkable, ground.Walkable);
        Assert.Equal(height, ground.Height, 0.01);
        // On steep ground some probes end outside the reach, so the fitted plane is only roughly the slope.
        Assert.Equal(Math.Cos(degrees * Math.PI / 180), ground.Normal.Z, walkable ? 0.001 : 0.05);
        Assert.Equal(!walkable, BodyMotion.Start(world, new Vector3D(0, 0, height)).Airborne);
    }

    [Theory]
    [InlineData(352, -2.3)]
    [InlineData(-358, 2.4)]
    public void Feet_that_run_along_a_slope_settle_on_the_ground_ahead(double speed, double above)
    {
        // The slope rises along x. The heights are the ones the game's own character keeps on such a slope: its feet trail
        // the ground ahead of it, which leaves them this far off the ground under it.
        const double Degrees = 17.7;
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("slope", boxes: [SyntheticMaps.Box(new Vector3(4000, 2000, 10))])), cell,
            SyntheticMaps.At(0, 0, 0, SyntheticMaps.Rotation(-Degrees, 0, 1, 0)), PlacementFlags.BlocksPawn);
        CollisionWorld world = new(builder.Build());
        BodyState body = BodyMotion.Start(world, new Vector3D(0, 0, Height(0)));
        Vector3D velocity = new(speed, 0, 0);

        for (uint frame = 1; frame <= 40; frame++)
        {
            body = BodyMotion.Move(world, BodyMotion.Begin(body, frame, false), velocity, Tick);
        }

        double climb = speed * Math.Tan(Degrees * Math.PI / 180);
        Assert.False(body.Airborne);
        Assert.Equal(climb, body.Velocity.Z, 1.0);
        Assert.Equal(above, body.Position.Z - Height(body.Position.X), 0.3);
        // The distance to the ground ahead at which the settle keeps up with the slope.
        Assert.Equal(-climb * 0.0961, body.GroundDistance, 0.2);
        return;

        double Height(double x) => world.GroundHeight(x, 0, 3000, 6000, PlacementFlags.BlocksPawn)!.Value;
    }

    [Fact]
    public void The_ground_takes_the_surface_type_under_the_axis_else_under_the_first_probe_that_reaches_ground()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("floor", boxes: [SyntheticMaps.Box(new Vector3(500, 500, 10))])), cell,
            SyntheticMaps.At(0, 0, -10), PlacementFlags.BlocksPawn, PhysicalSurfaceType.Concrete);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("mat", boxes: [SyntheticMaps.Box(new Vector3(10, 10, 1))])), cell,
            SyntheticMaps.At(0, 0, -0.5), PlacementFlags.BlocksPawn, PhysicalSurfaceType.Fabric);
        CollisionWorld world = new(builder.Build());

        Assert.Equal(PhysicalSurfaceType.Fabric, BodyMotion.Probe(world, new Vector3D(0, 0, 0)).Surface);
        Assert.Equal(PhysicalSurfaceType.Concrete, BodyMotion.Probe(world, new Vector3D(200, 0, 0)).Surface);
        Assert.Equal(PhysicalSurfaceType.Concrete, BodyMotion.Probe(world, new Vector3D(510, 0, 0)).Surface);
        Assert.Equal(PhysicalSurfaceType.Default, BodyMotion.Probe(world, new Vector3D(2000, 0, 0)).Surface);
    }

    [Fact]
    public void Under_a_low_ceiling_a_crouched_character_neither_stands_up_nor_jumps()
    {
        // A floor at height 0 and, over x below 0, a ceiling 130 above it: room to crouch, not to stand.
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("floor", boxes: [SyntheticMaps.Box(new Vector3(4000, 4000, 10))])), cell,
            SyntheticMaps.At(0, 0, -10), PlacementFlags.BlocksPawn);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("ceiling", boxes: [SyntheticMaps.Box(new Vector3(1000, 1000, 10))])), cell,
            SyntheticMaps.At(-1000, 0, 140), PlacementFlags.BlocksPawn);
        CollisionWorld world = new(builder.Build());

        Assert.False(BodyMotion.CanStand(world, new Vector3D(-500, 0, 0)));
        Assert.True(BodyMotion.CanStand(world, new Vector3D(500, 0, 0)));

        CharacterSimulation simulation = new(TestGameData.Data, new Vector3D(-500, 0, 0), world: world);
        for (uint frame = 1; frame <= 5; frame++)
        {
            Step(simulation, frame, MovementButtons.Crouch | (frame > 1 ? MovementButtons.PreviousCrouch : MovementButtons.None));
        }

        CharacterState released = Step(simulation, 6, MovementButtons.PreviousCrouch);
        for (uint frame = 7; frame <= 20; frame++)
        {
            Step(simulation, frame, frame == 7 ? MovementButtons.Jump : MovementButtons.PreviousJump);
        }

        Assert.Equal(CharacterStance.Crouch, released.MovementStance);
        Assert.Equal(CharacterStance.Crouch, simulation.State.MovementStance);
        Assert.False(simulation.State.Body!.Value.Airborne);
        Assert.Null(simulation.State.Body.Value.JumpRequestedAt);
    }

    [Fact]
    public void A_character_starts_no_dodge_roll_while_it_runs_into_a_wall()
    {
        CollisionWorld world = World();
        CharacterSimulation simulation = new(TestGameData.Data, AtTheWall(world, 0).Position, world: world);

        // Straight into the wall, then a roll press that still pushes into it.
        for (uint frame = 1; frame <= 5; frame++)
        {
            Head(simulation, frame, Math.PI / 2, MovementButtons.None);
        }

        CharacterState refused = Head(simulation, 6, Math.PI / 2, MovementButtons.DodgeRoll);
        Assert.True(refused.Body!.Value.AgainstWall);
        Assert.Null(refused.Roll);

        // Two ticks away from the wall, the same press rolls.
        Head(simulation, 7, -Math.PI / 2, MovementButtons.None);
        Head(simulation, 8, -Math.PI / 2, MovementButtons.None);
        CharacterState rolled = Head(simulation, 9, -Math.PI / 2, MovementButtons.DodgeRoll);
        Assert.False(rolled.Body!.Value.AgainstWall);
        Assert.NotNull(rolled.Roll);
    }

    [Theory]
    [InlineData(-500, CharacterStance.Crouch)]
    [InlineData(1500, CharacterStance.Stand)]
    public void After_a_dodge_roll_a_character_stands_up_only_where_there_is_room(double y, CharacterStance expected)
    {
        // A floor at height 0 and, over y below 0, a ceiling 130 above it.
        CollisionWorld world = ScriptedClient.World((new Vector3D(0, 0, -10), new Vector3(4000, 4000, 10)),
            (new Vector3D(0, -1000, 140), new Vector3(4000, 1000, 10)));
        CharacterSimulation simulation = new(TestGameData.Data, new Vector3D(-2000, y, 0), world: world);
        Head(simulation, 1, 0, MovementButtons.None);
        uint frame = 2;
        CharacterState state = Head(simulation, frame++, 0, MovementButtons.DodgeRoll);
        Assert.NotNull(state.Roll);
        while (state.Roll is not null && frame < 100)
        {
            state = Head(simulation, frame++, 0, MovementButtons.PreviousDodgeRoll);
        }

        Assert.Null(state.Roll);
        Assert.Equal(expected, state.MovementStance);
        Assert.Equal(expected, state.Stance);

        // The crouch the roll left is not the crouch button's.
        Assert.Equal(expected == CharacterStance.Crouch, state.CrouchLatched);
        Assert.Equal(0ul, state.GraphFlags(TestGameData.Data) & TestGameData.Data.Names.GraphTags.AbilityCrouch.Mask);
    }

    [Fact]
    public void A_character_at_a_wall_stands_up_but_one_inside_it_stays_crouched()
    {
        CollisionWorld world = World();
        Vector3D touching = AtTheWall(world, 0).Position;

        // At the wall, also with a report rounded towards it; and a centimetre inside.
        Assert.True(BodyMotion.CanStand(world, touching));
        Assert.True(BodyMotion.CanStand(world, touching with { Y = touching.Y + 0.4 }));
        Assert.False(BodyMotion.CanStand(world, touching with { Y = touching.Y + 1 }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_crouch_at_a_wall_ends_with_the_button(bool pushing)
    {
        CollisionWorld world = World();
        CharacterSimulation simulation = new(TestGameData.Data, AtTheWall(world, 0).Position, world: world);
        MovementButtons pressed = MovementButtons.Crouch;
        for (uint frame = 1; frame <= 20; frame++)
        {
            Assert.Equal(CharacterStance.Crouch, Go(frame, pressed).MovementStance);
            pressed = MovementButtons.Crouch | MovementButtons.PreviousCrouch;
        }

        Assert.Equal(CharacterStance.Stand, Go(21, MovementButtons.PreviousCrouch).MovementStance);
        return;

        CharacterState Go(uint frame, MovementButtons buttons) =>
            pushing ? Head(simulation, frame, Math.PI / 2, buttons) : Step(simulation, frame, buttons);
    }

    [Fact]
    public void A_requested_vault_over_a_low_wall_runs_its_path_and_hands_back_to_movement_in_the_air()
    {
        // A floor at height 0 and a wall 115 high and 20 thick across the way, 90 ahead of the character.
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("floor", boxes: [SyntheticMaps.Box(new Vector3(4000, 4000, 10))])), cell,
            SyntheticMaps.At(0, 0, -10), PlacementFlags.BlocksPawn | PlacementFlags.BlocksClimbable);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("wall", boxes: [SyntheticMaps.Box(new Vector3(10, 500, 57.5f))])), cell,
            SyntheticMaps.At(100, 0, 57.5), PlacementFlags.BlocksPawn | PlacementFlags.BlocksClimbable);
        CollisionWorld world = new(builder.Build());
        CharacterSimulation simulation = new(TestGameData.Data, new Vector3D(-100, 0, 0), world: world);
        uint frame = 1;
        for (; frame <= 10; frame++)
        {
            Walk(simulation, frame, 0);
        }

        CharacterState found = Walk(simulation, frame++, 1UL << VaultParameters.RequestBit);
        Assert.NotNull(found.Vault);
        Assert.False(found.VaultMissed);
        Assert.Equal(VaultKind.Over, found.Vault!.Value.Kind);
        Assert.Equal(VaultParameters.ActionStance, found.Stance);
        Assert.Equal(TestGameData.Flags.Vaulting, found.GraphFlags(TestGameData.Data) & TestGameData.Flags.Vaulting);
        Assert.True(found.Body!.Value.Airborne);

        int duration = VaultMovement.Duration(found.Vault.Value);
        for (int tick = 1; tick < duration; tick++)
        {
            Assert.True(Walk(simulation, frame++, 0).Vaulting);
        }

        Assert.True(simulation.State.VaultFinished);
        CharacterState after = Walk(simulation, frame, 0);
        Assert.False(after.Vaulting);
        Assert.Equal(0UL, after.GraphFlags(TestGameData.Data) & TestGameData.Flags.Vaulting);
        Assert.True(after.Body!.Value.Position.X > 110);
    }

    [Fact]
    public void A_vault_request_with_nothing_to_vault_is_reported_as_missed()
    {
        CharacterSimulation simulation = new(TestGameData.Data, new Vector3D(-1000, 0, 0), world: World());
        CharacterState state = Walk(simulation, 1, 1UL << VaultParameters.RequestBit);

        Assert.True(state.VaultMissed);
        Assert.False(state.Vaulting);
    }

    [Fact]
    public void A_probe_finds_no_ground_beyond_its_reach()
    {
        CollisionWorld world = World();

        Assert.True(BodyMotion.Probe(world, new Vector3D(-1000, 0, GroundContactParameters.GroundReach - 1)).Supported);
        Assert.False(BodyMotion.Probe(world, new Vector3D(-1000, 0, GroundContactParameters.GroundReach + 1)).Supported);
    }

    // A body whose pill touches the wall of World, this far above the upper floor.
    private static BodyState AtTheWall(CollisionWorld world, double height)
    {
        BodyState body = BodyMotion.Start(world, new Vector3D(-1000, 200 - GroundContactParameters.PillRadius - 1, height));
        return BodyMotion.Move(world, body, new Vector3D(0, 300, 0), Tick);
    }

    // An upper floor at height 0 for x below 0, a lower floor 300 below it everywhere, a tall wall whose face is
    // at y = 200 and a platform 20 high beyond y = -500, both over the upper floor.
    private static CollisionWorld World()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("upper", boxes: [SyntheticMaps.Box(new Vector3(2000, 2000, 10))])), cell,
            SyntheticMaps.At(-2000, 0, -10), PlacementFlags.BlocksPawn);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("lower", boxes: [SyntheticMaps.Box(new Vector3(4000, 4000, 10))])), cell,
            SyntheticMaps.At(0, 0, -310), PlacementFlags.BlocksPawn);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("wall", boxes: [SyntheticMaps.Box(new Vector3(1500, 50, 200))])), cell,
            SyntheticMaps.At(-2000, 250, 200), PlacementFlags.BlocksPawn);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("platform", boxes: [SyntheticMaps.Box(new Vector3(1500, 500, 10))])), cell,
            SyntheticMaps.At(-2000, -1000, 10), PlacementFlags.BlocksPawn);
        return new CollisionWorld(builder.Build());
    }

    private static CharacterState Walk(CharacterSimulation simulation, uint frame, ulong claims) =>
        simulation.StepOnGround(new CharacterInput(frame, claims), new MovementInput(frame, 126, 0, MovementButtons.None), 0, PawnBlackboard.TickSeconds,
            GroundMovementParameters.Unarmed, steerAboveMaximum: true, fixBrakingOvershoot: true, vaults: TestGameData.Data.Movement.Vaults(armed: false, exhausted: false));

    // A tick with the stick held forward, heading this way.
    private static CharacterState Head(CharacterSimulation simulation, uint frame, double yaw, MovementButtons buttons) =>
        simulation.StepOnGround(new CharacterInput(frame, 0), new MovementInput(frame, 126, 0, buttons), yaw, PawnBlackboard.TickSeconds,
            GroundMovementParameters.Unarmed, steerAboveMaximum: true, fixBrakingOvershoot: true);

    private static CharacterState Step(CharacterSimulation simulation, uint frame, MovementButtons buttons) =>
        simulation.StepOnGround(new CharacterInput(frame, 0), new MovementInput(frame, 0, 0, buttons), 0, PawnBlackboard.TickSeconds,
            GroundMovementParameters.Unarmed, steerAboveMaximum: true, fixBrakingOvershoot: true);
}
