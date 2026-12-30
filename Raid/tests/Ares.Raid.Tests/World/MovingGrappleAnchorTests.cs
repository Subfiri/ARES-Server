using Ares.Raid.World.Enemies.Movement;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>Grappling hook anchors attached to moving parts of walking ARCs (Bastion / Queen).</summary>
public sealed class MovingGrappleAnchorTests
{
    [Fact]
    public void Hook_hits_a_walking_bastion_part_tracks_its_motion_and_reports_anchor_velocity()
    {
        WalkerYard yard = new(Arcs.Bastion, shutIn: false);
        yard.Run(2);
        Vector3D arcAt = yard.Pose.Location;

        // Place the raider 450 cm away from the Bastion, aiming straight at its body/leg.
        Vector3D raider = arcAt with { X = arcAt.X - 450 };
        GrappleTargets targets = yard.Arcs.GrappleTargets;

        // Aim directly across the Bastion to confirm TraceGrapple returns a moving binding.
        GrappleHit? direct = targets.Trace(raider with { Z = arcAt.Z + 80 }, arcAt with { X = arcAt.X + 450, Z = arcAt.Z + 80 });
        Assert.NotNull(direct);
        Assert.NotNull(direct.Value.Anchor);
        Assert.Equal(yard.Arc.Index, direct.Value.Anchor.Value.ArcIndex);

        // Now throw through GrapplingHookUse.StepItem so the projectile flies and attaches on its own.
        CharacterState character = new(0, raider, false) { Yaw = 0 };
        uint frame = 10;
        GrapplingHookUse use = GrapplingHookUse.None.StepItem(
            new GrapplingHookControls(new GrapplingHookInHand(true, true), true, false, GrappleReport.Holding, default, 0, 0),
            frame++,
            character,
            world: null,
            targets);

        // Release primary use to throw the hook.
        use = use.StepItem(
            new GrapplingHookControls(new GrapplingHookInHand(true, false), false, false, GrappleReport.Holding, default, 0, 0),
            frame++,
            character,
            world: null,
            targets);

        for (int i = 0; i < 30 && !use.Hook.Attached; i++)
        {
            use = use.StepItem(
                new GrapplingHookControls(new GrapplingHookInHand(true, false), false, false, GrappleReport.Flying, default, 0, 0),
                frame++,
                character,
                world: null,
                targets);
        }

        Assert.True(use.Hook.Attached);
        Assert.NotNull(use.Hook.Anchor);
        Assert.Equal(yard.Arc.Index, use.Hook.Anchor.Value.ArcIndex);

        Vector3D beforePos = use.Hook.Position;
        Vector3D beforePivot = use.Rope.Pivot;

        // Lift the Bastion so the bound part moves upward significantly.
        Assert.NotNull(yard.Arcs.Lift(yard.Arc, new ArcLiftOrder(2000, 500, 0), yard.Now));
        yard.Run(ArcLiftOrder.WaitSeconds + 1.0);
        Assert.True(yard.Pose.Location.Z > arcAt.Z + 200);

        use = use.StepItem(
            new GrapplingHookControls(new GrapplingHookInHand(true, false), false, false, GrappleReport.Holding, default, 0, 0),
            frame,
            character,
            world: null,
            targets);

        Assert.True(use.Hook.Attached);
        Assert.True(use.Hook.Position.Z > beforePos.Z + 100);
        Assert.True(use.Rope.Pivot.Z > beforePivot.Z + 100);
        Assert.True(use.Hook.AnchorVelocity.Z > 1000);
        Assert.Equal(use.Hook.AnchorVelocity, use.Rope.AnchorVelocity);
    }

    [Fact]
    public void Swinging_on_a_moving_anchor_pulls_the_raider_and_preserves_momentum_on_jump_release()
    {
        Vector3D anchorPos = new(0, 0, 900);
        Vector3D normal = new(0, 0, -1);
        Vector3D anchorVel = new(400, 0, 200);
        GrappleAnchorBinding binding = new(0, 1, default, normal);
        GrappleTargets targets = new(
            (_, _) => null,
            b => b == binding ? new GrappleAnchorPose(anchorPos, normal, anchorVel) : null);

        CharacterState state = new(0, new Vector3D(0, 0, 100), false)
        {
            Yaw = 0,
            GrapplingHook = new GrapplingHookUse(
                new GrappleHookState(
                    Thrown: true,
                    Attached: true,
                    HasTarget: true,
                    CreatedTick: 1,
                    Position: anchorPos with { Z = anchorPos.Z - GrapplingHookParameters.SurfaceOffset },
                    AttachmentNormal: normal,
                    Anchor: binding,
                    AnchorVelocity: anchorVel),
                RopeLength: 500),
        };

        CharacterSimulation sim = CharacterSimulation.From(TestGameData.Data, state);
        // Step the item tick so anchor pose and velocity are refreshed.
        sim.StepGrapplingHookItem(
            new GrapplingHookControls(new GrapplingHookInHand(true, false), true, false, GrappleReport.Holding, new Vector3D(1, 0, 0), 0, Math.PI / 2),
            frame: 2,
            targets);
        Assert.Equal(anchorVel, sim.State.GrapplingHook.Rope.AnchorVelocity);

        // Step a swing tick with forward input and taut rope moving away from the raider.
        CharacterInput input = new(3, 0);
        MovementInput move = new(3, PendulumInput.MovementAxisMaximum, 0, MovementButtons.None);
        CharacterState swung = sim.StepSwinging(input, move, 0, PawnBlackboard.TickSeconds, fireDown: true, reported: null, before: null);

        Assert.NotNull(swung.GrapplingHook.Swing);
        Assert.True(swung.Velocity.Z > 0);

        // Jump off the moving anchor: rope releases and upward/forward momentum is preserved and boosted.
        Vector3D velocityBeforeJump = swung.Velocity;
        MovementInput jumpMove = new(4, PendulumInput.MovementAxisMaximum, 0, MovementButtons.Jump);
        CharacterState jumped = sim.StepSwinging(new CharacterInput(4, 0), jumpMove, 0, PawnBlackboard.TickSeconds, fireDown: false, reported: null, before: null);

        Assert.Null(jumped.GrapplingHook.Swing);
        Assert.True(jumped.GrapplingHook.LetGo);
        Assert.True(jumped.Velocity.Z > velocityBeforeJump.Z);
    }

    [Fact]
    public void Hook_retracts_immediately_when_arc_is_destroyed_or_bound_part_breaks()
    {
        WalkerYard yard = new(Arcs.Bastion, shutIn: false);
        yard.Run(2);
        Vector3D arcAt = yard.Pose.Location;
        GrappleTargets targets = yard.Arcs.GrappleTargets;

        GrappleHit? hit = targets.Trace(new Vector3D(arcAt.X - 500, arcAt.Y, arcAt.Z + 80), new Vector3D(arcAt.X + 500, arcAt.Y, arcAt.Z + 80));
        Assert.NotNull(hit);
        Assert.NotNull(hit.Value.Anchor);

        CharacterState character = new(0, new Vector3D(arcAt.X - 500, arcAt.Y, arcAt.Z), false);
        GrapplingHookUse attached = new(
            new GrappleHookState(
                Thrown: true,
                Attached: true,
                HasTarget: true,
                CreatedTick: 5,
                Position: hit.Value.Point,
                AttachmentNormal: hit.Value.Normal,
                Anchor: hit.Value.Anchor),
            RopeLength: 600,
            Swing: new RopeSwingState(600));

        // Kill the ARC (simulates destruction / wreck state).
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(0.1);

        GrapplingHookUse retracted = attached.StepItem(
            new GrapplingHookControls(new GrapplingHookInHand(true, false), false, false, GrappleReport.Holding, default, 0, 0),
            frame: 20,
            character,
            world: null,
            targets);

        Assert.False(retracted.Hook.Attached);
        Assert.True(retracted.Hook.Retracting);
        Assert.Null(retracted.Hook.Anchor);
        Assert.Null(retracted.Swing);
        Assert.Equal(default, retracted.Hook.AnchorVelocity);
    }

    [Fact]
    public void Hook_retracts_immediately_when_bound_part_sampler_returns_null()
    {
        bool[] partAlive = [true];
        GrappleAnchorBinding binding = new(7, 42, new Vector3D(10, 0, 0), new Vector3D(-1, 0, 0));
        GrappleTargets targets = new(
            (_, _) => null,
            b => partAlive[0] && b == binding ? new GrappleAnchorPose(new Vector3D(300, 0, 200), new Vector3D(-1, 0, 0)) : null);

        CharacterState character = new(0, default, false);
        GrapplingHookControls controls = new(new GrapplingHookInHand(true, false), false, false, GrappleReport.Holding, default, 0, 0);

        GrapplingHookUse attached = new(
            new GrappleHookState(
                Thrown: true,
                Attached: true,
                HasTarget: true,
                CreatedTick: 1,
                Position: new Vector3D(299, 0, 200),
                AttachmentNormal: new Vector3D(-1, 0, 0),
                Anchor: binding));

        // While part is alive, hook stays attached.
        GrapplingHookUse held = attached.StepItem(controls, 10, character, null, targets);
        Assert.True(held.Hook.Attached);
        Assert.Equal(binding, held.Hook.Anchor);

        // Once the part breaks off, sampler returns null and the hook detaches and retracts.
        partAlive[0] = false;
        GrapplingHookUse broken = held.StepItem(controls, 11, character, null, targets);
        Assert.False(broken.Hook.Attached);
        Assert.True(broken.Hook.Retracting);
        Assert.Null(broken.Hook.Anchor);
    }

    [Fact]
    public void Hook_retracts_immediately_when_moving_anchor_teleports()
    {
        Vector3D[] anchorPos = [new(300, 0, 200)];
        GrappleAnchorBinding binding = new(7, 42, new Vector3D(10, 0, 0), new Vector3D(-1, 0, 0));
        GrappleTargets targets = new(
            (_, _) => null,
            b => b == binding ? new GrappleAnchorPose(anchorPos[0], new Vector3D(-1, 0, 0)) : null);

        CharacterState character = new(0, default, false) { Velocity = new Vector3D(250, 0, 120) };
        GrapplingHookControls controls = new(new GrapplingHookInHand(true, false), false, false, GrappleReport.Holding, default, 0, 0);

        GrapplingHookUse attached = new(
            new GrappleHookState(
                Thrown: true,
                Attached: true,
                HasTarget: true,
                CreatedTick: 1,
                Position: new Vector3D(299, 0, 200),
                AttachmentNormal: new Vector3D(-1, 0, 0),
                Anchor: binding),
            RopeLength: 400,
            Swing: new RopeSwingState(400));

        // Normal small step stays attached.
        anchorPos[0] = new Vector3D(305, 0, 200);
        GrapplingHookUse held = attached.StepItem(controls, 10, character, null, targets);
        Assert.True(held.Hook.Attached);

        // Teleport > 500 cm in a single tick detaches immediately and drops the swing.
        anchorPos[0] = new Vector3D(1200, 0, 200);
        GrapplingHookUse detached = held.StepItem(controls, 11, character, null, targets);
        Assert.False(detached.Hook.Attached);
        Assert.True(detached.Hook.Retracting);
        Assert.Null(detached.Hook.Anchor);
        Assert.Null(detached.Swing);
        Assert.Equal(default, detached.Hook.AnchorVelocity);
    }

    [Fact]
    public void Hook_retracts_immediately_when_static_wall_breaks_line_of_sight_to_anchor()
    {
        GrappleAnchorBinding binding = new(7, 42, new Vector3D(10, 0, 0), new Vector3D(-1, 0, 0));
        GrappleTargets targets = new(
            (_, _) => null,
            b => b == binding ? new GrappleAnchorPose(new Vector3D(400, 0, 90), new Vector3D(-1, 0, 0)) : null);

        CharacterState character = new(0, default, false) { Velocity = new Vector3D(180, 0, 90) };
        GrapplingHookControls controls = new(new GrapplingHookInHand(true, false), false, false, GrappleReport.Holding, default, 0, 0);

        GrapplingHookUse attached = new(
            new GrappleHookState(
                Thrown: true,
                Attached: true,
                HasTarget: true,
                CreatedTick: 1,
                Position: new Vector3D(399, 0, 90),
                AttachmentNormal: new Vector3D(-1, 0, 0),
                Anchor: binding),
            RopeLength: 500,
            Swing: new RopeSwingState(500));

        // Clear line of sight stays attached.
        GrapplingHookUse held = attached.StepItem(controls, 10, character, world: null, targets);
        Assert.True(held.Hook.Attached);

        // Wall placed between player capsule (0, 0, 90) and anchor (400, 0, 90) breaks LOS and detaches immediately.
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        int wall = builder.AddBody(SyntheticMaps.Body("wall", boxes: [SyntheticMaps.Box(new System.Numerics.Vector3(20, 200, 200))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex });
        builder.AddPlacement(wall, cell, SyntheticMaps.At(200, 0, 90),
            CollisionChannelMask.Of(GameCollisionChannels.AiTraceProjectile));
        CollisionWorld world = new(builder.Build());

        GrapplingHookUse detached = held.StepItem(controls, 11, character, world, targets);
        Assert.False(detached.Hook.Attached);
        Assert.True(detached.Hook.Retracting);
        Assert.Null(detached.Hook.Anchor);
        Assert.Null(detached.Swing);
        Assert.Equal(default, detached.Hook.AnchorVelocity);
    }
}
