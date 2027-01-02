using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Movement;

/// <summary>The death and downed nodes of the character simulation.</summary>
public sealed partial class CharacterSimulation
{
    /// <summary>
    /// A tick of a character that is down: from the tick it goes down (a downed or dead status) to the tick it has stood
    /// up. Going down, the death node plays a death animation picked from the latest hit (straight into the downed node
    /// from a fatal heavy landing); once it is over and the character, still downed, is near the ground, the downed node
    /// holds it, then lets it crawl. A dead character stays in its node and can no longer move or turn. A revived
    /// character stands up in the downed node; ground movement (<see cref="StepOnGround"/>) takes over on the tick after.
    /// One revived during its death animation finishes the animation, wherever the ground is, then goes through the
    /// downed node the same way.
    /// Going down again while standing up sends it back to the death node.
    /// </summary>
    /// <param name="input">Character button claims.</param>
    /// <param name="movement">Movement axes and buttons from the same frame.</param>
    /// <param name="yaw">Control heading in radians.</param>
    /// <param name="seconds">Simulation step duration in seconds.</param>
    /// <param name="vitals">The character's vital status on this tick.</param>
    /// <param name="steerAboveMaximum">Whether input steering is enabled above maximum speed.</param>
    /// <param name="fixBrakingOvershoot">Whether braking overshoot is corrected.</param>
    /// <param name="position">Reported position, used when the body is not simulated.</param>
    /// <param name="electrified">Whether electrification disables the flashlight.</param>
    /// <returns>The next character state.</returns>
    public CharacterState StepDowned(CharacterInput input, MovementInput movement, double yaw, double seconds, VitalInput vitals,
        bool steerAboveMaximum, bool fixBrakingOvershoot, Vector3D? position = null, bool electrified = false)
    {
        if (input.Frame != movement.Frame)
        {
            throw new ArgumentException("Movement and character claims must belong to the same frame", nameof(movement));
        }

        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds));
        }

        uint frame = input.Frame;
        BodyState? body = _world is not null && State.Body is { } previousBody ? BodyMotion.Begin(previousBody, frame, false) : null;
        (Vector3D normal, bool walkable, bool nearGround) = Floor(body);
        DownedCharacter? before = State.Downed is { Exited: false } running ? running : null;
        (DownedCharacter down, DeathNodeStep nodeStep) = before switch
        {
            null or { DiedAgain: true } => GoDown(before, vitals, frame),
            { Stage: DownedStage.Dying, ClipFinished: true } when vitals.Status == VitalStatus.Alive || (vitals.Status == VitalStatus.Downed && nearGround) => (before with
            {
                Stage = DownedStage.Downed,
                StageStart = frame,
                Node = default,
                NodeVelocity = default,
                BlendFrom = before.Facing,
                BlendTicks = DeathMovementParameters.DownedBlendTicks,
            }, new DeathNodeStep(DeathNodeAction.Downed, CharacterGraphTransitionKind.DeathToDowned, Duration: DeathMovementParameters.DownedTicks)),
            _ => (before, default),
        };

        down = down with
        {
            Lies = down.Stage == DownedStage.Downed && (down.Lies || body is { Airborne: false }),
            Fell = body switch
            {
                { Airborne: false } landed when before is { Lies: true, Fell: null } => PutDown(landed, yaw, State.SimulationSeconds + seconds, frame),
                { Airborne: false } => down.Fell,
                _ => null,
            },
        };

        int ticks = (int)(frame - down.StageStart);
        double share = down.BlendTicks <= 0 ? 1 : Math.Min(1, ticks / (double)down.BlendTicks);
        bool entering = before is null && ticks == 0;
        Vector3D velocity;
        LocoMode locomotion = LocoMode.Still;
        ScrambleStatus? scramble = null;
        if (down.Stage == DownedStage.Dying)
        {
            // The animation's root motion along its heading, or its tumble on steep ground, takes over from the movement it leaves during the blend.
            DeathClipStep step = DeathMovement.Step(ClipOf(down.Clip.Animation), down.Clip, seconds);
            Vector3D leaving = State.Velocity with { Z = 0 };
            Vector3D animated = MoveAnimated(step.Velocity, !nearGround, seconds, rolls: false, out scramble);
            velocity = new Vector3D(leaving.X + ((animated.X - leaving.X) * share), leaving.Y + ((animated.Y - leaving.Y) * share), 0);
            bool finished = down.ClipFinished || step.Finished;
            down = down with
            {
                Clip = step.State,
                ClipFinished = finished,
                Facing = Turn(down.BlendFrom, down.Clip.Heading, share),
                Tags = ticks == 0 ? 0 : _data.Names.GraphFlags.DeathNodeTags | (finished ? 0 : _data.Names.GraphFlags.DeathClipTags),
                InAir = !nearGround || scramble is { Tumbling: true },
                Crouched = false,
                ClipFlag = ticks > 0,
            };
        }
        else if (ticks == 0)
        {
            // The downed node's first tick holds the character; its own steps start with the next one.
            velocity = default;
            down = down with { Facing = down.BlendFrom, Tags = 0, InAir = !walkable, Crouched = false, ClipFlag = before is { Stage: DownedStage.Dying } };
        }
        else
        {
            double? frozen = vitals.Status == VitalStatus.Dead ? down.FrozenYaw ?? down.Facing : null;
            DownedInput read = new(movement, frozen ?? yaw, vitals.Status != VitalStatus.Alive, false, walkable, normal, Immobilized: frozen is not null || vitals.Immobilized,
                SpeedMultiplier: _skills.CrawlSpeedMultiplier, NearGround: nearGround)
            {
                ShipWind = ShipWindNow,
            };
            // A tumble goes on from the movement before.
            DownedStep step = DownedMovement.Step(_data, down.Node with { Scramble = State.Scramble }, read, down.NodeVelocity, seconds, steerAboveMaximum, fixBrakingOvershoot);
            velocity = step.Velocity;
            scramble = step.State.Scramble;
            locomotion = step.ActionLocomotion;
            down = down with
            {
                Node = step.State,
                NodeVelocity = step.Velocity,
                Facing = Turn(down.BlendFrom, step.Yaw, share),
                FrozenYaw = frozen,
                Tags = step.GraphTags,
                InAir = step.InAir,
                Crouched = step.Crouched,
                ClipFlag = false,
                SlopeScalar = step.SlopeInputScalar ?? down.SlopeScalar,
                MaxSpeed = step.MaxMoveSpeed ?? down.MaxSpeed,
                Direction = step.ResultingDirection ?? InputDirection.None,
                DiedAgain = step.Exit == DownedExit.DownedAgain,
                Exited = step.Exit == DownedExit.StoodUp,
            };
            nodeStep = down.DiedAgain ? new DeathNodeStep(DeathNodeAction.DiedAgain) : nodeStep;
            velocity = walkable ? AlongSlope(velocity, normal) : velocity;
        }

        double strength = Math.Sqrt((movement.Forward * movement.Forward) + (movement.Right * movement.Right)) / PendulumInput.MovementAxisMaximum;
        down = down with { InputDirection = DodgeRollMovement.Direction(movement), InputStrength = Math.Min(1, strength) };
        Vector3D moved = velocity;
        if (_world is not null && body is { } begun)
        {
            body = BodyMotion.Move(_world, begun, velocity, seconds);
            (position, moved) = (body.Value.Position, body.Value.Velocity);
        }

        Step(input, position, electrified);
        State = State with
        {
            Body = body,
            LastScramble = scramble is { } steep ? (steep, frame) : State.LastScramble,
            Velocity = moved,
            Yaw = down.Facing,
            SimulationSeconds = State.SimulationSeconds + seconds,
            MovementStartedAt = null,
            Stance = entering ? State.Stance : CharacterStance.Dbno,
            Locomotion = entering ? State.Locomotion : locomotion,
            MovementStance = frame - down.DownedAt < DeathMovementParameters.MovementStanceKeptTicks ? State.MovementStance : CharacterStance.Stand,
            Shuffling = false,
            SlideStartedAt = null,
            Slide = null,
            SlideExitTicks = 0,
            Roll = null,
            RollFinished = false,
            RollExitTicks = 0,
            Ram = null,
            HeavyLandingTicks = 0,
            Landing = null,
            LandingFinished = false,
            LandingBlend = default,
            LandingFollowed = false,
            Knockback = null,
            JumpAirTicks = 0,
            CrouchLatched = false,
            Ladder = null,
            LadderFlags = 0,
            LadderFollowedTicks = 0,
            Zipline = null,
            CrouchBlockTicks = 0,
            Vault = null,
            VaultFinished = false,
            VaultMissed = false,
            VaultFollowedTicks = 0,
            WallRun = null,
            WallRunExitTicks = 0,
            Unsettled = body is { Airborne: true },
            SnapHook = SnapHookUse.None,
            GrapplingHook = State.GrapplingHook.End(),
            Downed = down,
            Nodes = State.Nodes.NextDowned(frame, nodeStep),
        };
        return State;
    }

    // The tick the character goes down, or down again while it stood up: the death node and its animation, or straight
    // into the downed node out of a fatal heavy landing.
    private (DownedCharacter Down, DeathNodeStep Step) GoDown(DownedCharacter? before, VitalInput vitals, uint frame)
    {
        ulong frozen = before?.FrozenFlags ?? (State.GraphFlags(_data) & _data.Names.GraphFlags.DownedFrozen);
        // A fatal landing has played out; a landing a re-seed started this tick runs its node from the next step on.
        bool landing = State.Landing is { Fatal: true } || State.Nodes.HeavyLandingRunning || InHeavyLanding;
        if (before is null && vitals.KilledByFall && landing)
        {
            return (new DownedCharacter
            {
                Stage = DownedStage.Downed,
                DownedAt = frame,
                StageStart = frame,
                Node = new DownedState(SkipGoingDown: true),
                BlendFrom = State.Yaw,
                BlendTicks = DeathMovementParameters.EntryBlendTicks,
                Facing = State.Yaw,
                FrozenFlags = frozen,
            }, new DeathNodeStep(DeathNodeAction.Downed, CharacterGraphTransitionKind.HeavyLandingToDowned, Duration: DeathMovementParameters.DownedTicks));
        }

        // The steering heading: where the character last moved, else where it faces.
        double heading = (State.Velocity.X * State.Velocity.X) + (State.Velocity.Y * State.Velocity.Y) > DeathMovementParameters.HeadingSpeed * DeathMovementParameters.HeadingSpeed
            ? Math.Atan2(State.Velocity.Y, State.Velocity.X)
            : State.Yaw;
        int animation = DeathAnimationChoice.Pick(_data.Movement.DeathAnimations,
            new DeathAnimationQuery(vitals.LatestDamage, vitals.KilledByFall, State.Stance, State.Locomotion, heading, State.Velocity, unchecked((int)(frame * (ulong)PawnBlackboard.TimePerTick))));
        DeathNode node = new(_data.Movement.DeathClipId(animation) ?? 0, heading, PawnDeathNodeState.SteeringAngle(heading * 180 / Math.PI));
        bool again = before is not null;
        return (new DownedCharacter
        {
            Stage = DownedStage.Dying,
            DownedAt = before?.DownedAt ?? frame,
            StageStart = frame,
            Clip = new DeathClipState(animation, heading),
            BlendFrom = State.Yaw,
            BlendTicks = again ? DeathMovementParameters.DiedAgainBlendTicks : DeathMovementParameters.EntryBlendTicks,
            Facing = State.Yaw,
            FrozenFlags = frozen,
        }, new DeathNodeStep(DeathNodeAction.Death, again ? CharacterGraphTransitionKind.DownedToDeath : DeathEntry(), node,
            again ? DeathMovementParameters.DiedAgainTicks : DeathMovementParameters.EntryTicks));
    }

    // The transition into the death node from the movement node that runs.
    private CharacterGraphTransitionKind DeathEntry() =>
        State is { Ladder: not null } or { LadderFollowedTicks: > 0 } ? CharacterGraphTransitionKind.LadderToDeath : State.Nodes.LeftNode.IntoDeath;

    private DeathAnimationClip? ClipOf(int animation) =>
        animation >= 0 && animation < _data.Movement.DeathAnimations.Clips.Count ? _data.Movement.DeathAnimations.Clips[animation] : null;

    // The ground under the body: its normal, whether the downed node can lie on it, and whether the feet are near it.
    private static (Vector3D Normal, bool Walkable, bool NearGround) Floor(BodyState? body)
    {
        if (body is not { } current)
        {
            return (FlatGroundMovement.Level, true, true);
        }

        if (!current.Ground.Supported)
        {
            return (FlatGroundMovement.Level, false, false);
        }

        Vector3D normal = new(current.Ground.Normal.X, current.Ground.Normal.Y, current.Ground.Normal.Z);
        bool near = current.Position.Z - current.Ground.Height <= DeathMovementParameters.NearGroundDistance;
        return (normal, near && normal.Z >= GroundContactParameters.WalkableNormalZ, near);
    }

    // A horizontal crawl velocity whose speed the character keeps along the slope it crawls on: the horizontal part of
    // that slope velocity.
    private static Vector3D AlongSlope(Vector3D horizontal, Vector3D normal)
    {
        double speed = Math.Sqrt((horizontal.X * horizontal.X) + (horizontal.Y * horizontal.Y));
        if (speed <= 0 || normal.Z <= 0)
        {
            return horizontal;
        }

        double rise = -((normal.X * horizontal.X) + (normal.Y * horizontal.Y)) / (normal.Z * speed);
        double scale = 1 / Math.Sqrt(1 + (rise * rise));
        return new Vector3D(horizontal.X * scale, horizontal.Y * scale, 0);
    }

    // A share of the turn from one heading to another, the short way round.
    private static double Turn(double from, double to, double share) => from + (Math.IEEERemainder(to - from, 2 * Math.PI) * share);
}
