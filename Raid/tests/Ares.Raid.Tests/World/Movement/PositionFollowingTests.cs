using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World.Movement;

public sealed class PositionFollowingTests
{
    private const uint Start = 30;
    private const uint Last = Start + 20;

    [Fact]
    public void A_body_the_reports_agree_with_is_simulated_without_following()
    {
        PlayerMovement movement = Run(_ => new Vector3D(100, 200, 0), PlayerMovement.PositionTolerance);

        Assert.Equal(0, movement.Reseeds);
        Assert.Null(movement.LastReseed);
        BodyState body = movement.Latest.Body!.Value;
        Assert.False(body.Airborne);
        Assert.Equal(100, body.Position.X, 0);
        Assert.Equal(0, body.Position.Z, 0);
        Assert.Equal(body.Position, movement.Latest.Position);
    }

    [Fact]
    public void A_body_far_from_the_reported_position_continues_from_it()
    {
        // The client reports a walk the input does not ask for: ten units per tick.
        PlayerMovement movement = Run(frame => new Vector3D(100 + (10.0 * (frame - Start)), 200, 0), PlayerMovement.PositionTolerance);

        // The body takes over the reported speed as well and then brakes, since the input asks for no walk. So it falls behind
        // again a few ticks later, not on every tick after the first, which places it where the client reports it.
        Assert.InRange(movement.Reseeds, 2, (int)(Last - Start - 2) - 1);
        Assert.Equal(new PositionReseedCounts(0, 0, 0, 0, movement.Reseeds), movement.ReseedCounts);
        PositionReseed reseed = movement.LastReseed!.Value;
        Assert.Equal(300, reseed.ReportedSpeed!.Value, 30.0);
        Assert.InRange(reseed.Speed, 0, 300);
        // The first one is ten units, give or take a position step.
        Assert.InRange(reseed.Distance, PlayerMovement.PositionTolerance, movement.WorstReseed);
        Assert.InRange(movement.WorstReseed, 9, 11);
        Assert.Equal(100 + (10.0 * (movement.Frame + 1 - Start)), movement.Latest.Position.X, PlayerMovement.PositionTolerance);
    }

    [Theory]
    [InlineData(PositionReseedKind.Air, true, 0, 5, 127, 300, 300, 0)]
    [InlineData(PositionReseedKind.Slope, false, 1, 4, 127, 300, 300, 20)]
    [InlineData(PositionReseedKind.Height, false, 1, 4, 127, 300, 300, 0)]
    [InlineData(PositionReseedKind.HeldBack, false, 5, 1, 127, 150, 25, 20)]
    [InlineData(PositionReseedKind.HeldBack, false, 7, 0, 127, 216, 0, 0)]
    [InlineData(PositionReseedKind.Sideways, false, 5, 1, 127, 150, 140, 0)]
    [InlineData(PositionReseedKind.Sideways, false, 5, 1, 0, 150, 25, 0)]
    public void A_tick_the_body_followed_the_report_after_tells_what_it_was_like(PositionReseedKind kind, bool airborne, double sideways, double height, int forward,
        double speed, double reported, double slope)
    {
        double steepness = slope * Math.PI / 180;
        PositionReseed reseed = new(1, new Vector3D(0, -sideways, -height), airborne, new MovementInput(1, (sbyte)forward, 0, MovementButtons.None), 0, speed, reported,
            new Vector3((float)Math.Sin(steepness), 0, (float)Math.Cos(steepness)));

        Assert.Equal(kind, reseed.Kind);
        Assert.Equal(slope, reseed.SlopeDegrees, 0.1);
        PositionReseedCounts counted = default(PositionReseedCounts).Add(kind, 1);
        Assert.Equal(1, counted.Total);
        Assert.Equal(default, counted.Add(kind, -1));
    }

    [Fact]
    public void A_reported_position_above_the_ground_puts_the_body_in_the_air()
    {
        PlayerMovement movement = Run(frame => new Vector3D(100, 200, frame < Last - 3 ? 0 : 150), PlayerMovement.PositionTolerance);

        Assert.True(movement.Latest.Body!.Value.Airborne);
        Assert.Equal(CharacterStance.InAir, movement.State(movement.Frame)!.Value.Stance);
        Assert.True(movement.Latest.Unsettled);
    }

    [Theory]
    [InlineData(25)]
    [InlineData(60)]
    [InlineData(400)]
    public void A_client_standing_on_something_the_collision_lacks_stands(double height)
    {
        PlayerMovement movement = Run(_ => new Vector3D(100, 200, height), PlayerMovement.PositionTolerance);

        BodyState body = movement.Latest.Body!.Value;
        Assert.False(body.Airborne);
        Assert.Equal(height, body.Position.Z, 0);
        Assert.Equal(CharacterStance.Stand, movement.State(movement.Frame)!.Value.Stance);
        // The character's frames, which carry the inventory, may go out.
        Assert.False(movement.Latest.Unsettled);
    }

    [Fact]
    public void A_falling_client_stays_in_the_air()
    {
        // The height a fall from rest at the fifth tick has reached, high above the ground.
        const double Drop = AirMovementParameters.FallAcceleration * PawnBlackboard.TickSeconds * PawnBlackboard.TickSeconds / 2;
        PlayerMovement movement = Run(frame => new Vector3D(100, 200, 3000 - (frame > Start + 5 ? Drop * (frame - Start - 5) * (frame - Start - 5) : 0)),
            PlayerMovement.PositionTolerance);

        Assert.True(movement.Latest.Body!.Value.Airborne);
        Assert.True(movement.Latest.Unsettled);
        // From the first falling tick on.
        Assert.All(Enumerable.Range((int)Start + 6, (int)(movement.Frame - Start - 6)), frame => Assert.True(movement.State((uint)frame)!.Value.Unsettled));
    }

    [Fact]
    public void An_infinite_tolerance_never_follows_the_reports()
    {
        PlayerMovement movement = Run(frame => new Vector3D(100 + (10.0 * (frame - Start)), 200, 0), double.PositiveInfinity);

        // The body stays where the first simulated tick placed it: the position reported after that tick.
        Assert.Equal(0, movement.Reseeds);
        Assert.Equal(120, movement.Latest.Position.X, 0);
    }

    [Fact]
    public void Without_collision_the_position_stays_the_reported_one()
    {
        InputHistory history = new();
        history.Read(Payload(Start + 3, _ => new Vector3D(100, 200, 0)));
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, Start, new Vector3D(100, 200, 0), 0);

        CharacterState state = movement.Advance(history, armed: false);

        Assert.Null(state.Body);
        Assert.Equal(new Vector3D(100, 200, 0), state.Position, (left, right) => Math.Abs(left.X - right.X) < 1 && Math.Abs(left.Y - right.Y) < 1 && Math.Abs(left.Z - right.Z) < 1);
        Assert.Equal(0, movement.Reseeds);
    }

    [Fact]
    public void A_client_standing_on_an_unsupported_surface_keeps_crouched_stance_without_heavy_landing()
    {
        PlayerMovement movement = Run(_ => new Vector3D(100, 200, 400), PlayerMovement.PositionTolerance, buttons: MovementButtons.Crouch);

        CharacterState latest = movement.Latest;
        Assert.False(latest.Body!.Value.Airborne);
        Assert.Null(latest.Landing);
        Assert.False(latest.Unsettled);
        Assert.Equal(CharacterStance.Crouch, latest.Stance);
        Assert.Equal(CharacterStance.Crouch, latest.MovementStance);
    }

    [Fact]
    public void A_client_reporting_a_moving_ground_object_stands_while_accelerating()
    {
        // Quadratic vertical motion mimics an accelerating elevator or moving platform where static collision is absent.
        PlayerMovement movement = Run(frame => new Vector3D(100, 200, 400 + (2.0 * (frame - Start) * (frame - Start))),
            PlayerMovement.PositionTolerance, platformTime: 100);

        CharacterState latest = movement.Latest;
        Assert.False(latest.Body!.Value.Airborne);
        Assert.Equal(CharacterStance.Stand, latest.Stance);
        Assert.Equal(CharacterStance.Stand, latest.MovementStance);
        Assert.False(latest.Unsettled);
    }

    [Fact]
    public void Reseat_keeps_stance_and_downed_in_air_consistent_with_the_body()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("floor", boxes: [SyntheticMaps.Box(new Vector3(4000, 4000, 10))])),
            builder.AddCell("/Game/Cell", []), SyntheticMaps.At(0, 0, -10), PlacementFlags.BlocksPawn);
        CollisionWorld world = new(builder.Build());
        CharacterSimulation simulation = new(TestGameData.Data, new Vector3D(100, 200, 0), world: world);

        // Reseating onto an airborne body updates stance and marks the state unsettled.
        CharacterState airborne = simulation.Reseat(BodyMotion.Start(world, new Vector3D(100, 200, 300), default));
        Assert.True(airborne.Body!.Value.Airborne);
        Assert.Equal((CharacterStance.InAir, CharacterStance.InAir, true), (airborne.Stance, airborne.MovementStance, airborne.Unsettled));

        // Reseating back onto a standing body clears InAir and restores Stand/Crouch without a false heavy landing when disallowed.
        CharacterState grounded = simulation.Reseat(BodyMotion.StandAt(airborne.Body.Value, new Vector3D(100, 200, 300)),
            allowLanding: false, airUnsettled: false, crouched: true);
        Assert.False(grounded.Body!.Value.Airborne);
        Assert.Null(grounded.Landing);
        Assert.Equal((CharacterStance.Crouch, CharacterStance.Crouch, false), (grounded.Stance, grounded.MovementStance, grounded.Unsettled));

        // Downed characters also keep Downed.InAir in sync with the reseated body.
        CharacterSimulation downed = CharacterSimulation.From(TestGameData.Data,
            grounded with { Downed = new DownedCharacter { Stage = DownedStage.Downed } }, world);
        CharacterState downedAir = downed.Reseat(BodyMotion.Start(world, new Vector3D(100, 200, 300), default));
        Assert.True(downedAir.Downed!.InAir);
        CharacterState downedGround = downed.Reseat(BodyMotion.StandAt(downedAir.Body!.Value, new Vector3D(100, 200, 0)), allowLanding: false);
        Assert.False(downedGround.Downed!.InAir);
    }

    // Simulates up to the frame before the last one, as a raid does, on level ground at height 0.
    private static PlayerMovement Run(Func<uint, Vector3D> reported, double tolerance, MovementButtons buttons = MovementButtons.None, ulong platformTime = 0)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("floor", boxes: [SyntheticMaps.Box(new Vector3(4000, 4000, 10))])),
            builder.AddCell("/Game/Cell", []), SyntheticMaps.At(0, 0, -10), PlacementFlags.BlocksPawn);
        CollisionWorld world = new(builder.Build());
        InputHistory history = new();
        PlayerMovement movement = new(TestGameData.Data, TestGameData.Dam, Start, reported(Start), 0, world, tolerance);

        for (uint latest = Start + 3; latest <= Last; latest++)
        {
            history.Read(Payload(latest, reported, buttons, platformTime));
            while (movement.Frame + 1 < latest)
            {
                movement.Advance(history, armed: false);
            }
        }

        return movement;
    }

    // A client payload coded against the defaults, carrying the latest three frames: no buttons, no movement input.
    private static byte[] Payload(uint latest, Func<uint, Vector3D> reported, MovementButtons buttons = MovementButtons.None, ulong platformTime = 0)
    {
        BitWriter writer = new();
        writer.WriteBit(true);
        writer.WriteBounded(0, PendulumFrames.BaselineRange);
        PendulumFrames.WriteRelative(writer, latest, 0);
        Dictionary<int, PendulumSlot> previous = [];
        for (uint frame = latest - 2; frame <= latest; frame++)
        {
            Dictionary<int, PendulumSlot> current = Slots(reported(frame), buttons, platformTime);
            PendulumCodec.Input.WriteFrame(writer, current.Values, previous);
            previous = current;
        }

        return writer.ToArray();
    }

    private static Dictionary<int, PendulumSlot> Slots(Vector3D at, MovementButtons buttons = MovementButtons.None, ulong platformTime = 0)
    {
        int positionDescriptor = PendulumInput.SlotDescriptors[PendulumInput.PositionSlot];
        int movementDescriptor = PendulumInput.SlotDescriptors[PendulumInput.MovementSlot];
        int claimsDescriptor = PendulumInput.SlotDescriptors[PendulumInput.CharacterClaimsSlot];
        (int Slot, int Descriptor, byte[] Value)[] values =
        [
            (PendulumInput.PositionSlot, positionDescriptor, PendulumCodec.Default.Value(positionDescriptor,
            [
                Quantized(positionDescriptor, PendulumInput.PositionXField, at.X),
                Quantized(positionDescriptor, PendulumInput.PositionYField, at.Y),
                Quantized(positionDescriptor, PendulumInput.PositionZField, at.Z),
                new PendulumIntegerValue(PendulumInput.PlatformTimeField, platformTime),
            ])),
            (PendulumInput.MovementSlot, movementDescriptor, PendulumCodec.Default.Value(movementDescriptor,
            [
                new PendulumIntegerValue(PendulumInput.ForwardField, PendulumInput.MovementAxisBias),
                new PendulumIntegerValue(PendulumInput.RightField, PendulumInput.MovementAxisBias),
                new PendulumIntegerValue(PendulumInput.MovementFlagsField, (ulong)buttons),
            ])),
            (PendulumInput.CharacterClaimsSlot, claimsDescriptor, PendulumCodec.Default.Value(claimsDescriptor,
                [new PendulumIntegerValue(PendulumInput.CharacterClaimsFlagsField, 0)])),
        ];
        Dictionary<int, PendulumSlot> slots = [];
        int offset = 0;
        foreach ((int slot, int descriptor, byte[] value) in values)
        {
            int size = (value.Length + 255) / 256;
            slots[slot] = new PendulumSlot(slot, offset, size, descriptor, value);
            offset += size;
        }

        return slots;
    }

    private static PendulumIntegerValue Quantized(int descriptor, int field, double world)
    {
        PendulumScalarField scalar = (PendulumScalarField)PendulumRegistry.Descriptors[descriptor].Fields[field];
        return new PendulumIntegerValue(field, (ulong)Math.Round((world + PawnBlackboard.PositionRange) * (scalar.Maximum - 1) / (2 * PawnBlackboard.PositionRange)));
    }
}
