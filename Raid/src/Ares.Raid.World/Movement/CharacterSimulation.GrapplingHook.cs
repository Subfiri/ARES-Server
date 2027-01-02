using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Movement;

/// <summary>The Grappling Hook: its item's tick and the swing on its rope.</summary>
public sealed partial class CharacterSimulation
{
    // How far under a swinging character the ground is looked for: further than any rope reaches.
    private const double SwingGroundReach = 2 * GrapplingHookParameters.HookRange;

    /// <summary>
    /// The Grappling Hook item's tick, which runs before the movement node like the Snap Hook's
    /// (<see cref="GrapplingHookUse.StepItem"/>). A character that is down or being pushed has no hook out.
    /// </summary>
    /// <param name="controls">The tick's Grappling Hook controls.</param>
    /// <param name="frame">Input frame of the tick.</param>
    /// <param name="targets">Moving grapple targets (such as walking ARCs), or null for static world only.</param>
    public void StepGrapplingHookItem(GrapplingHookControls controls, uint frame, GrappleTargets? targets = null)
    {
        GrapplingHookUse next = State is { Downed: not null } or { Knockback.Running: true }
            ? State.GrapplingHook.End()
            : State.GrapplingHook.StepItem(controls, frame, State, _world, targets);
        // A ladder or a zipline that was taken on the last tick ended the swing.
        State = State with { GrapplingHook = State is { Ladder: null, Zipline: null } ? next : next with { Swing = null } };
    }

    /// <summary>
    /// Whether the character swings on its Grappling Hook's rope this tick: it did on the last one, or the rope takes over from
    /// ground movement, the air, a slide or a ladder (<see cref="RopeSwingMovement.CanStart"/>).
    /// </summary>
    /// <param name="fireDown">Whether the primary use is held, which climbs the rope.</param>
    /// <returns>Whether it swings.</returns>
    public bool Swings(bool fireDown) => State.GrapplingHook switch
    {
        { Hook.Attached: false } or { LetGo: true } => false,
        { Swing: not null } => true,
        var use => State is { Vaulting: false, WallRun: null, Roll: null, Ram: null, Landing: null, Zipline: null }
            && RopeSwingMovement.CanStart(use.Rope, State.Body?.Position ?? State.Position, SwingHalfHeight, State.Velocity, GroundUnderSwing(), SwingMode, fireDown),
    };

    /// <summary>
    /// A tick of a swing on the Grappling Hook's rope (<see cref="RopeSwingMovement"/>): climbing, letting out rope, pumping and
    /// letting go. As with the Snap Hook's pull, the client's reports give the position: its rope wraps around edges and its
    /// feet kick off walls, which the server does not simulate. Without a report the simulated step moves the character. The
    /// action layer shows the swing's stance.
    /// </summary>
    /// <param name="input">Character button claims.</param>
    /// <param name="movement">Movement axes and buttons from the same frame.</param>
    /// <param name="yaw">Control heading in radians.</param>
    /// <param name="seconds">Simulation step duration in seconds.</param>
    /// <param name="fireDown">Whether the primary use is held.</param>
    /// <param name="reported">Position the client reports after the tick, if known.</param>
    /// <param name="before">Position the client reported before the tick, if known.</param>
    /// <param name="unsettled">Whether the reported positions show the character jumping, falling or landing.</param>
    /// <param name="runScale">The character's running speed multiplier (<see cref="MovementModifiers.RunScale"/>).</param>
    /// <returns>The next character state.</returns>
    public CharacterState StepSwinging(CharacterInput input, MovementInput movement, double yaw, double seconds, bool fireDown, Vector3D? reported,
        Vector3D? before, bool unsettled = false, double runScale = 1)
    {
        GrapplingHookUse use = State.GrapplingHook;
        Vector3D feet = State.Body?.Position ?? State.Position;
        Vector3D velocity = State.Velocity;
        double halfHeight = SwingHalfHeight;
        RopeSwingGround ground = GroundUnderSwing();
        GrappleRope rope = use.Rope;
        RopeSwingState swing;
        double catching = 0;
        if (use.Swing is { } running)
        {
            swing = running;
        }
        else
        {
            RoughMovementMode mode = SwingMode;
            (swing, rope) = RopeSwingMovement.Begin(rope, feet, halfHeight, ref velocity, ref mode, ground.Walkable, fireDown, out catching);
        }

        // The rope is as long as where the client swings shows it to be: the server's own count of the reel must not break it.
        rope = rope with { WorkingLength = Math.Max(rope.WorkingLength, Length(rope.Pivot, RopeSwingMovement.RopeEnd(feet, halfHeight)) - SwingParameters.RopeBreakStretch) };
        const double Full = PendulumInput.MovementAxisMaximum;
        RopeSwingStep step = RopeSwingMovement.Step(_data, swing, rope, new RopeSwingInput(movement.Forward / Full, movement.Right / Full, yaw, fireDown,
            movement.Buttons.HasFlag(MovementButtons.Crouch), movement.JumpPressed, State.Exhausted, VaultDetection.Requested(input)), feet, velocity, halfHeight, ground, seconds);
        velocity = step.Velocity;
        Vector3D position = reported ?? step.Position;
        if (reported is { } after && before is { } start)
        {
            velocity = new Vector3D((after.X - start.X) / seconds, (after.Y - start.Y) / seconds, (after.Z - start.Z) / seconds);
        }

        BodyState? body = _world is not null ? BodyMotion.Start(_world, position, velocity) : null;
        body = body is { } placed ? placed with { Jumping = placed.Airborne && step.Exit == RopeSwingExit.JumpOff } : null;
        // The rope does not break a fall by itself: hitting the ground on it is a landing like any other.
        HeavyLandingState? landing = body is { } swung ? PutDown(swung, yaw, State.SimulationSeconds + seconds, input.Frame) : null;
        Step(input, position);
        AdvanceNodes(movement, State.SimulationSeconds + seconds, runScale);
        State = State with
        {
            Position = position,
            Body = body,
            LastScramble = default,
            Velocity = velocity,
            Yaw = step.Yaw ?? State.Yaw,
            SimulationSeconds = State.SimulationSeconds + seconds,
            MovementStartedAt = null,
            Stance = step.ActionLayerWritten ? SwingParameters.ActionStance : State.Stance,
            Locomotion = step.ActionLayerWritten ? SwingParameters.ActionLocomotion : State.Locomotion,
            MovementStance = body is { Airborne: false } ? CharacterStance.Stand : CharacterStance.InAir,
            Shuffling = false,
            SlideStartedAt = null,
            Slide = null,
            SlideExitTicks = 0,
            Roll = null,
            RollFinished = false,
            RollExitTicks = 0,
            Ram = null,
            HeavyLandingTicks = landing is null ? 0 : 1,
            Landing = landing,
            LandingFinished = false,
            LandingBlend = default,
            LandingFollowed = false,
            LandingRecoveryTag = landing?.Recovery ?? State.LandingRecoveryTag,
            JumpAirTicks = 0,
            CrouchLatched = false,
            Ladder = null,
            LadderFlags = 0,
            LadderFollowedTicks = 0,
            CrouchBlockTicks = Math.Max(step.CrouchBlockTicks, State.CrouchBlockTicks - 1),
            Vault = null,
            VaultFinished = false,
            VaultMissed = false,
            VaultFollowedTicks = 0,
            WallRun = null,
            WallRunExitTicks = 0,
            Unsettled = unsettled || landing is not null,
            GrapplingHook = use with
            {
                RopeLength = step.Rope.WorkingLength,
                Swing = step.Exit == RopeSwingExit.None && landing is null ? step.State : null,
                LetGo = !step.Rope.Anchored,
                SwingTags = step.Flags,
                StaminaCost = catching + step.StaminaCost,
            },
        };
        return State;
    }

    private double SwingHalfHeight => State.OnCrouchedCapsule ? GroundContactParameters.CrouchedHalfHeight : PlayerStartCapsule.Group.HalfHeight;

    private RoughMovementMode SwingMode => State.Body is { Airborne: true } ? RoughMovementMode.Air : RoughMovementMode.Ground;

    // The ground under the character, which a swing looks for further down than its feet do.
    private RopeSwingGround GroundUnderSwing()
    {
        if (_world is null || State.Body is not { } body)
        {
            return RopeSwingGround.None;
        }

        if (body.Ground.Supported)
        {
            return new RopeSwingGround(body.Position.Z - body.Ground.Height, body.Ground.Walkable, new Vector3D(body.Ground.Normal.X, body.Ground.Normal.Y, body.Ground.Normal.Z));
        }

        CollisionHit? below = _world.Raycast(body.Position with { Z = body.Position.Z + SwingHalfHeight }, -System.Numerics.Vector3.UnitZ, SwingGroundReach, PlacementFlags.BlocksPawn);
        return below is { } hit
            ? new RopeSwingGround(body.Position.Z - hit.Point.Z, false, new Vector3D(hit.Normal.X, hit.Normal.Y, hit.Normal.Z))
            : RopeSwingGround.None;
    }

    private static double Length(Vector3D from, Vector3D to) =>
        Math.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)) + ((to.Z - from.Z) * (to.Z - from.Z)));
}
