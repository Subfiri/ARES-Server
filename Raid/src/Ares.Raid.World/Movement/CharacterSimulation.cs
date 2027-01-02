using System.Numerics;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Movement;

/// <summary>
/// Per-character input simulation: flashlight, ground movement and, with the level's collision, the position of the
/// body (walking on the ground, jumping, falling and landing), and the death and downed nodes while the character is
/// down. Without collision the position is the reported one.
/// </summary>
public sealed partial class CharacterSimulation
{
    private readonly GameDataSet _data;
    private readonly CollisionWorld? _world;
    private readonly MovementSkills _skills;

    // The capsule the vault search traces with.
    private readonly VaultCapsule _vaultCapsule;

    /// <summary>Creates a character at its initial position and flashlight state.</summary>
    /// <param name="data">The game data the character moves by.</param>
    /// <param name="position">Initial position.</param>
    /// <param name="flashlight">Initial flashlight state.</param>
    /// <param name="world">The level's collision, or null to keep the reported position.</param>
    public CharacterSimulation(GameDataSet data, Vector3D position, bool flashlight = false, CollisionWorld? world = null)
        : this(data, new CharacterState(0, position, flashlight), world, MovementSkills.None)
    {
    }

    private CharacterSimulation(GameDataSet data, CharacterState state, CollisionWorld? world, MovementSkills skills)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _world = world;
        _skills = skills;
        PlayerStartCapsule capsule = PlayerStartCapsule.Group;
        _vaultCapsule = new VaultCapsule(capsule.Radius, capsule.HalfHeight, capsule.HalfHeight, GroundContactParameters.CrouchedHalfHeight);
        State = world is null || state.Body is not null ? state : state with { Body = BodyMotion.Start(world, state.Position, state.Velocity) };
    }

    /// <summary>Creates a character in a given state.</summary>
    /// <param name="data">The game data the character moves by.</param>
    /// <param name="state">Initial state; its body is placed in the level when it has none.</param>
    /// <param name="world">The level's collision, or null to keep the reported position.</param>
    /// <param name="skills">The character's movement skills, or null for none.</param>
    /// <returns>The simulation.</returns>
    public static CharacterSimulation From(GameDataSet data, CharacterState state, CollisionWorld? world = null, MovementSkills? skills = null) =>
        new(data, state, world, skills ?? MovementSkills.None);

    /// <summary>State after the most recently applied input.</summary>
    public CharacterState State { get; private set; }

    /// <summary>An independent simulation starting at the current state.</summary>
    /// <returns>The copy.</returns>
    public CharacterSimulation Copy() => (CharacterSimulation)MemberwiseClone();

    /// <summary>Ends the character's aim on the coming tick, which the movement of the last one blocks.</summary>
    public void EndAim()
    {
        if (State.HeldItem is { Zoom: true } held)
        {
            State = State with { HeldItem = HeldItemMovement.EndAim(held, State.SimulationSeconds + PawnBlackboard.TickSeconds) };
        }
    }

    /// <summary>Applies one input; the caller supplies frames in simulation order, once each.</summary>
    /// <param name="input">Character button claims.</param>
    /// <param name="position">Reported position, or null to retain the current position.</param>
    /// <param name="electrified">Whether the character is electrified, which disables the flashlight.</param>
    /// <returns>The resulting character state.</returns>
    public CharacterState Step(CharacterInput input, Vector3D? position = null, bool electrified = false)
    {
        bool flashlight = !electrified && (input.FlashlightPressed ? !State.Flashlight : State.Flashlight);
        bool shoulderSwapped = input.ShoulderSwapRequested ? !State.ShoulderSwapped : State.ShoulderSwapped;
        State = State with { Frame = input.Frame, Position = position ?? State.Position, Flashlight = flashlight, ShoulderSwapped = shoulderSwapped };
        return State;
    }

    /// <summary>Advances level-ground motion with the supplied posture's movement parameters.</summary>
    /// <param name="input">Character button claims.</param>
    /// <param name="movement">Movement axes and buttons from the same frame.</param>
    /// <param name="yaw">Control heading in radians.</param>
    /// <param name="seconds">Simulation step duration in seconds.</param>
    /// <param name="parameters">Standing movement parameters for the current equipment.</param>
    /// <param name="steerAboveMaximum">Whether input steering is enabled above maximum speed.</param>
    /// <param name="fixBrakingOvershoot">Whether braking overshoot is corrected.</param>
    /// <param name="position">Reported position, used when the body is not simulated.</param>
    /// <param name="electrified">Whether the character is electrified, which disables the flashlight and blocks a dodge roll.</param>
    /// <param name="sprint">Sprint parameters when sprinting is allowed by the character's abilities.</param>
    /// <param name="slide">Slide parameters for the ground surface when sliding is allowed; requires sprint.</param>
    /// <param name="crouched">Crouch movement parameters; defaults to <see cref="GroundMovementParameters.Crouched"/>.</param>
    /// <param name="unsettled">Whether the character is jumping, falling or recovering from a heavy landing.</param>
    /// <param name="vaults">Vault definitions for the character's equipment when it can vault; vaults need the level's collision.</param>
    /// <param name="pitch">Control pitch in radians (positive looks up), which the vault search reads.</param>
    /// <param name="heldItem">The held item and weapon controls of this tick, or null to leave the held item out.</param>
    /// <param name="fatalFall">Whether the heavy landing running or starting on this tick downed the character.</param>
    /// <param name="aimingSpeed">Speed while the held item forces a walk; defaults to that of <see cref="GroundMovementParameters.Aiming"/>.</param>
    /// <param name="loaded">
    /// The attributes and carried load the speeds given here come from, or null to move by the parameters alone: a heavy load rolls differently
    /// and moves the slide's entry speed, a super-heavy one walks and does not jump.
    /// </param>
    /// <param name="ram">What the tick asks a ram for.</param>
    /// <returns>The next character state.</returns>
    public CharacterState StepOnGround(CharacterInput input, MovementInput movement, double yaw, double seconds,
        GroundMovementParameters parameters, bool steerAboveMaximum, bool fixBrakingOvershoot,
        Vector3D? position = null, bool electrified = false, SprintMovementParameters? sprint = null,
        SlideMovementParameters? slide = null, GroundMovementParameters? crouched = null, bool unsettled = false,
        VaultDefinitionSet? vaults = null, double pitch = 0, HeldItemInput? heldItem = null, bool fatalFall = false,
        double? aimingSpeed = null, MovementModifiers? loaded = null, RamInput ram = default)
    {
        if (input.Frame != movement.Frame)
        {
            throw new ArgumentException("Movement and character claims must belong to the same frame", nameof(movement));
        }

        // A vault the client asks for is searched before the jump rule; a vault found or under way replaces this tick's
        // movement. So does a wall run, which goes on before the search and starts where that found no vault.
        double runScale = loaded?.RunScale ?? 1;
        bool vaultMissed = false;
        if ((StepWallRun(input, movement, yaw, pitch, seconds, vaults, electrified, runScale)
            ?? StepVault(input, movement, yaw, pitch, seconds, vaults, electrified, runScale, out vaultMissed)
            ?? (loaded is { VaultsBlocked: true } ? null : StartWallRun(input, movement, yaw, pitch, seconds, vaults, electrified, runScale))) is { } replaced)
        {
            return replaced;
        }

        double strength = Math.Min(1, Math.Sqrt((movement.Forward * movement.Forward) + (movement.Right * movement.Right)) / PendulumInput.MovementAxisMaximum);
        double time = State.SimulationSeconds + seconds;
        double? started = strength == 0 ? null : State.MovementStartedAt ?? time;
        double current = Math.Sqrt((State.Velocity.X * State.Velocity.X) + (State.Velocity.Y * State.Velocity.Y));
        // A running roll or ram, and the tick after its last step, take the place of ground movement.
        bool rollRunning = State is { Roll: not null, RollExitTicks: 0 } or { Ram.ExitTicks: 0 };
        bool recovering = State is { Landing: not null, LandingFinished: false, LandingBlend.Total: 0 };

        // A dodge roll crouches the character, which stands up in the ticks that blend out of the roll where there is room.
        bool leavingRoll = State is { Roll: not null, RollExitTicks: > 0 };
        bool wasCrouched = State.MovementStance == CharacterStance.Crouch || leavingRoll;

        // A crouched character only jumps where it can stand up.
        bool jump = movement.JumpPressed && loaded is not { JumpBlocked: true } && !rollRunning && !recovering && (!wasCrouched || CanStand(position));
        BodyState? body = _world is not null && State.Body is { } previousBody ? BodyMotion.Begin(previousBody, input.Frame, jump) : null;
        bool airborne = body is { Airborne: true };

        // A landing from high enough is heavy: the character recovers before it moves on. A roll or crouch press shortly
        // before it can turn it into a recovery roll.
        double? recoveryPressedAt = RecoveryPressedAt(movement, time);
        HeavyLandingState? landing = recovering ? State.Landing : null;
        if (!recovering && State.Body is { Airborne: true } falling && body is { Airborne: false } && MeasuresLandings && LandsHeavily(falling))
        {
            landing = BeginLanding(falling, yaw, recoveryPressedAt is { } pressed && time - pressed <= HeavyLandingParameters.RecoveryRollPressSeconds,
                blocked: State.Landing is not null, input.Frame);
        }

        // A fall that downed the character plays out its landing with the highest level's animation, the character down.
        if (fatalFall && landing is { Fatal: false, Recovery: false } downing)
        {
            landing = Fatal(downing);
        }

        int heavyLanding = landing is not null ? 1 : 0;

        // A crouch press in the air starts a slide as well, and a tumble down steep ground that has lasted its time turns into one by itself.
        double? slideStarted = State.SlideStartedAt;
        SlideState? slideState = null;
        bool spent = State.Scramble.TumbleSpent;
        if (slideStarted is null && slide is not null && heavyLanding == 0 && !rollRunning && !DescenderKeepsUp(heldItem, input.Frame)
            && (spent ? ScrambleMovement.BecomesSlide(State.Velocity) : sprint is not null && SlideMovement.CanStart(movement, current, runScale)))
        {
            slideStarted = time;
            slideState = new SlideState(default, 0) { StartFrame = input.Frame, FromTumble = spent };
        }

        // Under a slide the ground movement only runs while the slide takes over from it. Rolls and landings scramble in their own way.
        ScrambleStatus? scramble = null;
        Vector3D? leftAnimation = rollRunning || landing is not null ? null : MoveLeftAnimation(airborne, seconds, out scramble);
        scramble = rollRunning || landing is not null || State.Slide is { Ticks: >= SlideMovementParameters.BlendTicks - 1 } ? scramble : ScrambleOnGround(movement, scramble);
        bool tumbling = scramble is { Tumbling: true };
        double runningSpeed = parameters.MaximumSpeed;

        // The press tick still sprints, and the first slide tick's ground movement is still that sprint.
        bool leavingSprint = slideStarted is not null && State.Slide is not { Ticks: > 0 } && (slideState ?? State.Slide) is not { FromTumble: true };
        // Releasing crouch stands the character up only where there is room to stand.
        bool crouchHeld = movement.Buttons.HasFlag(MovementButtons.Crouch);
        bool crouching = !leavingSprint && (crouchHeld || (wasCrouched && !airborne && !CanStand(position)));
        if (crouching)
        {
            parameters = crouched ?? GroundMovementParameters.Crouched;
        }

        bool shuffling = crouching && started is { } start && (input.WalkRequested
            || strength < GroundMovementParameters.WalkInputStrengthThreshold || time - start < GroundMovementParameters.CrouchShuffleSeconds);
        GroundMovementParameters actual = shuffling
            ? parameters with { MaximumSpeed = loaded?.CrouchShuffleSpeed ?? parameters.MaximumSpeed * GroundMovementParameters.CrouchShuffleSpeedFactor }
            : parameters;
        bool sprintHeld = movement.Buttons.HasFlag(MovementButtons.Sprint);
        HeldItemState? held = heldItem is { } item
            ? HeldItemMovement.Step(State.HeldItem ?? default, item, time, seconds) with { SprintHeld = sprintHeld }
            : null;
        bool itemAllowsSprint = held is not { } heldState
            || HeldItemMovement.AllowsSprint(heldState, State.SprintStartedAt, sprintHeld && State.HeldItem is not { SprintHeld: true });
        // An exhausted character does not sprint, whatever its sprint button does, and neither does one that something keeps from it.
        bool sprinting = sprint is not null && !State.Exhausted && loaded is not { SprintBlocked: true } && (leavingSprint
            || (sprintHeld && strength > 0 && !crouching && !input.WalkRequested && itemAllowsSprint));
        // A super-heavy load walks, whatever the sprint button and the held item ask for, unless a skill lets it sprint slower;
        // crouching is not affected. The character still counts as sprinting where that makes it faster than a walk.
        double? forcedWalk = loaded is { WalkForced: true } walking && !crouching
            ? walking.ForcedWalkSpeed(sprint?.BaseSpeed ?? 0, sprintClaimed: sprinting, sprintAllowed: sprinting)
            : null;
        double? sprintStarted = State.SprintStartedAt;
        if (forcedWalk is { } walk)
        {
            actual = actual with { MaximumSpeed = walk };
        }
        else if (sprinting && !tumbling && sprint is { } sprintParameters)
        {
            if (sprintStarted is null || (State.Locomotion != LocoMode.Sprinting && State is not { Nodes.GroundAdded: true, GroundNode.SprintGoesOn: true }))
            {
                sprintStarted = time;
            }

            actual = actual with { MaximumSpeed = SprintMovement.MaximumSpeed(_data, parameters.MaximumSpeed, sprintParameters, time - sprintStarted.Value) };
        }
        else if (held is { ForceWalk: true } && !shuffling)
        {
            // An item that forces a walk (aiming with some weapons) sets the aiming speed, standing or crouched.
            actual = actual with { MaximumSpeed = aimingSpeed ?? GroundMovementParameters.Aiming.MaximumSpeed };
        }

        if (held is { } heldNow)
        {
            held = heldNow with
            {
                ReloadBlocked = heldNow.ReloadBlocksSprint
                    && HeldItemMovement.BlocksReload(sprinting && !tumbling && forcedWalk is null && sprintStarted is { } since ? time - since : 0, heldNow.Reloading),
            };
        }

        bool boosted = sprinting && !tumbling && forcedWalk is null && sprint is { } sustained && slideStarted is null && actual.MaximumSpeed > sustained.BaseSpeed;
        actual = ScrambleMovement.Ground(scramble ?? default, actual, runningSpeed);

        double expectedStrength = Math.Abs(1 - strength) < GroundMovementParameters.InputStrengthSnapTolerance ? 1 : strength;
        double expected = actual.MaximumSpeed * expectedStrength;
        // Locomotion compares the whole speed, the vertical part included.
        LocoMode locomotion = Locomotion(expected, Math.Sqrt((current * current) + (State.Velocity.Z * State.Velocity.Z)), sprinting, shuffling,
            loaded?.WalkingSpeed ?? GroundMovementParameters.Walking.MaximumSpeed);
        // Ground movement runs along the ground the character stands on; uphill input on steep ground is weaker.
        Vector3D underfoot = body is { Airborne: false, Ground.Carries: true } standing
            ? new Vector3D(standing.Ground.Normal.X, standing.Ground.Normal.Y, standing.Ground.Normal.Z)
            : FlatGroundMovement.Level;
        (Vector3D slopeInput, double? slopeScalar) = FlatGroundMovement.SlopeInput(FlatGroundMovement.Direction(movement, yaw), underfoot);
        Vector3D wind = State.Wind?.Push ?? default;
        GroundMovementParameters blown = wind == default ? actual : actual with { MaximumSpeed = StormWind.GroundSpeed(actual.MaximumSpeed, State.Velocity, wind) };
        // A jump off ground the character scrambles on pushes it away from the slope.
        Vector3D leaping = scramble is { } left && body is { Jumping: true } ? ScrambleMovement.TakeOff(left, Floor(body).Normal, State.Velocity) : State.Velocity;
        Vector3D aloft = airborne
            ? ShipWindMovement.InAir(StormWind.InAir(FlatGroundMovement.CalculateVelocity(leaping, FlatGroundMovement.Direction(movement, yaw), seconds,
                AirMovementParameters.Horizontal(actual.MaximumSpeed), steerAboveMaximum, fixBrakingOvershoot), wind, seconds), ShipWindNow, seconds)
            : default;
        Vector3D velocity = airborne
            ? aloft
            : MoveOnGround(ScrambleMovement.Input(scramble ?? default, slopeInput), underfoot, seconds, blown, steerAboveMaximum, fixBrakingOvershoot, ref scramble);
        int exitTicks = 0;
        CharacterStance stance = crouching ? CharacterStance.Crouch : CharacterStance.Stand;
        (CharacterStance actionStance, LocoMode actionLocomotion) = (stance, locomotion);
        if (slideStarted is { } slideStart && slide is { } slideParameters && time > slideStart)
        {
            Vector3D groundNormal = body is { Airborne: false, Ground.Carries: true } onGround
                ? new Vector3D(onGround.Ground.Normal.X, onGround.Ground.Normal.Y, onGround.Ground.Normal.Z)
                : default;
            SlideStep step = FlatSlideMovement.Step(State.Slide ?? default, State.Velocity, movement, yaw, time - slideStart, (float)seconds,
                slideParameters, steerAboveMaximum, fixBrakingOvershoot, airborne && State.Velocity.Z < -current * SlideMovementParameters.CancelFallRatio,
                groundNormal, airborne, wind, ShipWindNow);

            // For its first ticks the slide's velocity only gradually replaces that of the ground movement it leaves.
            velocity = step.State.Ticks < SlideMovementParameters.BlendTicks
                ? Blend(velocity, step.Velocity, step.State.Ticks / (double)SlideMovementParameters.BlendTicks)
                : step.Velocity;

            // The finishing tick still shows the slide; the next one leaves it.
            slideState = step.State;
            slideStarted = step.Finished ? null : slideStarted;
            exitTicks = step.Finished ? 1 : 0;
            (actionStance, actionLocomotion) = (SlideMovementParameters.ActionStance, SlideMovementParameters.ActionLocomotion);

            // The slide crouches the character whatever the crouch button does; the movement state shows it a tick later.
            // The ground movement does not run, so its locomotion stays as it was.
            stance = State.Slide is { Ticks: > 0 } ? CharacterStance.Crouch : State.MovementStance;
            locomotion = State.MovementLocomotion;
        }
        else
        {
            switch (slide)
            {
                case { } exitParameters when State.SlideExitTicks is > 0 and < SlideMovementParameters.BlendTicks:
                {
                    // For a few ticks after a slide, the new movement only gradually replaces slide braking.
                    GroundMovementParameters sliding = ShipWindMovement.Grip(SlideMovementParameters.Ground with { MaximumSpeed = exitParameters.MaximumSpeed }, ShipWindNow);
                    Vector3D braking = ShipWindMovement.Push(FlatGroundMovement.CalculateVelocity(State.Velocity, default, seconds, sliding, steerAboveMaximum, fixBrakingOvershoot),
                        ShipWindNow, seconds, sliding, default, FlatGroundMovement.Level);
                    velocity = Blend(braking, velocity, State.SlideExitTicks / (double)SlideMovementParameters.BlendTicks);
                    exitTicks = State.SlideExitTicks + 1;
                    break;
                }
                case null:
                    slideStarted = null;
                    break;
            }
        }

        Vector3D push = default;
        if (airborne && (slideStarted is null || slideState is { Ticks: 0 }))
        {
            push = DescenderPush(heldItem, input.Frame, FlatGroundMovement.Direction(movement, yaw), seconds);
            velocity = new Vector3D(aloft.X + push.X, aloft.Y + push.Y, aloft.Z);
            (stance, actionStance) = (CharacterStance.InAir, CharacterStance.InAir);
        }

        DodgeRollState? roll = null;
        bool rollFinished = false;
        int rollExit = 0;
        RollNodeStep rollNode = RollNodeStep.None;
        switch (State)
        {
            case { Roll: { } running } when rollRunning:
                // The roll's animation drives the horizontal velocity; the movement state under the action is left as it was.
                DodgeRollStep step = DodgeRollMovement.Step(_data, running, State.Velocity, !airborne, -AirMovementParameters.FallAcceleration, seconds,
                    movement.Buttons.HasFlag(MovementButtons.Crouch) && !State.RollFinished);
                velocity = MoveAnimated(step.Velocity, airborne, seconds, rolls: true, out scramble);
                (actionStance, actionLocomotion) = (step.ActionStance, step.ActionLocomotion);
                (stance, locomotion) = (State.MovementStance, State.MovementLocomotion);
                roll = scramble is { Tumbling: true } ? step.State with { Direction = ScrambleMovement.RollDirection(step.State.Direction, Floor(State.Body).Normal) } : step.State;
                rollFinished = !State.RollFinished && step.Finished;
                rollExit = State.RollFinished ? 1 : 0;
                rollNode = State.RollFinished ? RollNodeStep.Exit : RollNodeStep.Rolling;
                (slideStarted, slideState, exitTicks) = (null, null, 0);
                break;
            case { Roll: { } ending, RollExitTicks: > 0 and < DodgeRollParameters.ExitBlendTicks }:
                // After the roll's last animated tick, ground movement takes over from that tick's velocity in equal steps.
                velocity = Blend(leftAnimation ?? velocity, velocity, State.RollExitTicks / (double)DodgeRollParameters.ExitBlendTicks);
                rollExit = State.RollExitTicks + 1 < DodgeRollParameters.ExitBlendTicks ? State.RollExitTicks + 1 : 0;
                roll = rollExit > 0 ? ending : null;
                break;
            case { Roll: null, Ram: null } when heavyLanding == 0 && DodgeRollMovement.CanStart(movement, airborne, blocked: electrified || State.MeleeAttacking || loaded is { RollBlocked: true }, againstWall: body is { AgainstWall: true }):
                // The tick of the press keeps its ground or slide movement; the roll steps from the next tick and ends a slide.
                roll = DodgeRollMovement.Begin(DodgeRollMovement.Select(locomotion == LocoMode.Sprinting, State.Exhausted, loaded is { HeavyRoll: true }, _skills.QuickRoll), movement, yaw, velocity, yaw);
                rollNode = RollNodeStep.Start;
                (slideStarted, exitTicks) = (null, 0);
                break;
        }

        // A roll goes before a ram, and a heavy landing ends one.
        RamTick rush = heavyLanding == 0
            ? StepRam(ram, State.Roll is null && roll is null && !airborne && slideStarted is null && locomotion == LocoMode.Sprinting && loaded is not { RamBlocked: true },
                body, velocity, seconds, input.Frame)
            : new RamTick(null, RollNodeStep.None, velocity);
        velocity = rush.Velocity;
        rollNode = rush.Node == RollNodeStep.None ? rollNode : rush.Node;
        if (rush.Moves)
        {
            (actionStance, actionLocomotion) = (airborne ? CharacterStance.InAir : CharacterStance.Uncontrolled, LocoMode.Sprinting);
            (stance, locomotion) = (State.MovementStance, State.MovementLocomotion);
            (slideStarted, slideState, exitTicks) = (null, null, 0);
        }

        bool landingFinished = false;
        (int Taken, int Total) landingBlend = default;
        if (landing is { } landingState)
        {
            // The landing's animation moves the character and ignores the movement input; the movement state shows the
            // landing a tick later and keeps its locomotion.
            HeavyLandingStep step = HeavyLandingMovement.Step(landingState, State.Velocity, !airborne, -AirMovementParameters.FallAcceleration, seconds);
            velocity = MoveAnimated(step.Velocity, airborne, seconds, rolls: false, out scramble);
            // A fatal landing shows the character down for the whole landing.
            (actionStance, actionLocomotion) = (landingState.Fatal ? CharacterStance.Dbno : step.ActionStance, step.ActionLocomotion);
            (stance, locomotion) = (landingState.Ticks == 0 ? State.MovementStance : CharacterStance.Stand, State.MovementLocomotion);
            (landing, landingFinished, heavyLanding) = (step.State, step.Finished, step.State.Ticks);
            // A heavy landing ends the slide the character fell in.
            (slideStarted, slideState, exitTicks) = (null, null, 0);
            landingBlend = step.Finished ? (0, step.ExitBlendTicks) : default;
        }
        else if (State is { Landing: { } ending, LandingBlend: { Total: > 0 } blend })
        {
            // After the last step, ground movement takes over from the animation's velocity in equal steps.
            velocity = Blend(leftAnimation ?? velocity, velocity, blend.Taken / (double)blend.Total);
            landingBlend = blend.Taken + 1 < blend.Total ? (blend.Taken + 1, blend.Total) : default;
            landing = landingBlend.Total > 0 ? ending with { Ticks = ending.Ticks + 1 } : null;
        }

        velocity = landing is null ? AfterKnockback(velocity, input.Frame, seconds) : velocity;
        // A slide leaves the character crouched, and so does a roll it did not start crouched; that crouch lasts until the
        // character stands up.
        bool crouchLatched = actionStance == CharacterStance.Slide || (rollRunning
            ? State.CrouchLatched
            : crouching && (State.CrouchLatched || (leavingRoll && State.MovementStance != CharacterStance.Crouch)));

        // A wall slows a walk along it. Slides, dodge rolls, heavy landings, wall runs and the ticks that blend out of them keep their speed.
        bool walks = actionStance is CharacterStance.Stand or CharacterStance.Crouch;
        walks = walks && exitTicks == 0 && !rollRunning && rollExit == 0 && State.Ram is null && landing is null && WallRunExitTicks == 0 && !BlendsOutOfKnockback(input.Frame);
        double standingLoss = stance == CharacterStance.Crouch ? GroundContactParameters.CrouchedWallSpeedLossFactor : 1;
        if (_world is not null && body is { } begun)
        {
            (begun, velocity) = LeaveWall(begun, velocity, seconds);
            BodyState moved = BodyMotion.Move(_world, begun, velocity, seconds, walks ? standingLoss : 0,
                lift: rollRunning || rush.Moves || landing is not null ? 0 : push.Z);
            (body, position, velocity) = (moved, moved.Position, moved.Velocity);
            unsettled = unsettled || moved.Airborne || moved.Landing || moved.JumpRequestedAt is not null;
        }

        unsettled = unsettled || landing is not null || BlendsOutOfKnockback(input.Frame);
        NodeLayout nodes = State.Nodes.Next(input.Frame, slideState, exitTicks, rollNode, rollNode == RollNodeStep.None ? null : roll,
            landing: HeavyLandingNodeStep.Of(_data, State, heavyLanding > 0 ? landing : null), death: DeathNodeStep.Of(State), rammed: rush.Ram);
        double? sprintedFor = nodes.GroundAdded ? SprintedFor(movement, runScale) : null;

        Step(input, position, electrified);
        State = State with
        {
            Body = body,
            Velocity = velocity,
            Yaw = yaw,
            SimulationSeconds = time,
            MovementStartedAt = started,
            SprintStartedAt = sprintedFor is { } sprinted ? time - sprinted : sprintStarted,
            // A slide ends a scramble with its press.
            LastScramble = slideState is { Ticks: 0 } ? (default, input.Frame) : scramble is { } climbing ? (climbing, input.Frame) : State.LastScramble,
            MovementSpeed = blown.MaximumSpeed,
            Stance = actionStance,
            Locomotion = actionLocomotion,
            MovementStance = stance,
            MovementLocomotion = sprintedFor is null ? locomotion : LocoMode.Sprinting,
            Shuffling = shuffling,
            SlideStartedAt = slideStarted,
            Slide = slideState,
            SlideExitTicks = exitTicks,
            Roll = roll,
            RollFinished = rollFinished,
            RollExitTicks = rollExit,
            Ram = rush.Ram,
            HeavyLandingTicks = heavyLanding,
            Landing = landing,
            LandingFinished = landingFinished,
            LandingBlend = landingBlend,
            LandingFollowed = landing is not null && State.LandingFollowed,
            RecoveryPressedAt = recoveryPressedAt,
            LandingRecoveryTag = heavyLanding > 0 ? landing!.Value.Recovery : State.LandingRecoveryTag,
            JumpAirTicks = body is { Airborne: true, Jumping: true } ? State.JumpAirTicks + 1 : 0,
            CrouchBlockTicks = Math.Max(0, State.CrouchBlockTicks - 1),
            CrouchLatched = crouchLatched,
            Ladder = null,
            LadderFlags = 0,
            LadderFollowedTicks = 0,
            Vault = null,
            VaultFinished = false,
            VaultMissed = vaultMissed,
            VaultFollowedTicks = 0,
            WallRun = null,
            WallRunExitTicks = WallRunExitTicks,
            Unsettled = unsettled,
            HeldItem = held ?? State.HeldItem,
            Downed = null,
            Nodes = nodes,
            GroundNode = nodes.GroundAdded
                ? GroundNodeState.Fresh(input.Frame, movement, sprintedFor)
                : State.GroundNode.Next(input.Frame, movement, slideState is { Ticks: > 0 } && shuffling ? parameters.MaximumSpeed : actual.MaximumSpeed, sprinting,
                    sprinting && Nullable.Equals(sprintStarted, time),
                    boosted, locomotion, stance, shuffling && slideState is not { Ticks: > 0 }, slideState is { Ticks: > 0 },
                    slideState is { Ticks: > 0 } ? null : slopeScalar),
        };
        return State;
    }

    // Ground movement that starts on this tick (after a slide, a roll, a landing or a vault) with the sprint button held and
    // the character already faster than a run goes on with a sprint: how long that one counts as having lasted, its burst
    // over. Null when it goes on with none.
    private double? SprintedFor(MovementInput movement, double runScale)
    {
        double speed = Math.Sqrt((State.Velocity.X * State.Velocity.X) + (State.Velocity.Y * State.Velocity.Y));
        return movement.Buttons.HasFlag(MovementButtons.Sprint) && speed > SprintMovementParameters.ResumeSpeed * runScale
            ? _data.Movement.SprintBurstCurve[^1].Time + _skills.SprintBurstSeconds
            : null;
    }

    /// <summary>Sets the graph-state tags of the character's carried load, which every later step keeps.</summary>
    /// <param name="tags">The tags (<see cref="MovementModifiers.GraphTags"/>).</param>
    public void Carry(ulong tags)
    {
        if (tags != State.LoadTags)
        {
            State = State with { LoadTags = tags };
        }
    }

    /// <summary>
    /// Climbs a ladder: getting onto its line, climbing, sprinting up, sliding down, falling off, dropping off by crouching
    /// and stepping off at the bottom move the character along the ladder. The phases the game plays as animations (the
    /// top entry, climbing off the top, jumping off) follow the positions the client reports. The action layer shows the
    /// ladder; the movement state under it is left as it was.
    /// </summary>
    /// <param name="input">Character button claims.</param>
    /// <param name="movement">Movement axes and buttons from the same frame.</param>
    /// <param name="yaw">Control heading in radians.</param>
    /// <param name="seconds">Simulation step duration in seconds.</param>
    /// <param name="reported">Position the client reports after the tick, if known.</param>
    /// <param name="before">Position the client reported before the tick, if known.</param>
    /// <param name="start">The climb this tick's input starts (<see cref="LadderMovement.Begin"/>); null to go on.</param>
    /// <param name="unsettled">Whether the reported positions show the character jumping, falling or landing.</param>
    /// <param name="electrified">Whether electrification disables the flashlight.</param>
    /// <param name="runScale">The character's running speed multiplier (<see cref="MovementModifiers.RunScale"/>).</param>
    /// <returns>The next character state.</returns>
    public CharacterState StepOnLadder(CharacterInput input, MovementInput movement, double yaw, double seconds, Vector3D? reported, Vector3D? before,
        LadderState? start = null, bool unsettled = false, bool electrified = false, double runScale = 1)
    {
        double time = State.SimulationSeconds + seconds;
        if ((start ?? State.Ladder) is not { } climbing)
        {
            // An animated phase after the ladder.
            Vector3D followed = reported ?? State.Position;
            Step(input, followed, electrified);
            return Follow(seconds, followed, before, yaw, unsettled, time, 0, State.LadderFollowedTicks + 1);
        }

        Vector3D feet = State.Body?.Position ?? State.Position;
        LadderStep step = LadderMovement.Step(_data, climbing, LadderInput.From(movement, input, yaw, State.Exhausted) with { ClimbSpeedMultiplier = _skills.ClimbSpeedMultiplier }, feet, State.Velocity,
            PlayerStartCapsule.Group.HalfHeight, seconds, _world);
        bool animated = step.Exit is LadderExit.JumpOff or LadderExit.ClimbOffTop;
        (Vector3D position, Vector3D velocity) = (climbing.PlayingTopEntry || animated) && reported is { } client
            ? (client, before is { } previous ? new Vector3D((client.X - previous.X) / seconds, (client.Y - previous.Y) / seconds, (client.Z - previous.Z) / seconds) : default)
            : (step.Position, step.Velocity);
        LadderState? next = step.Exit == LadderExit.None ? step.State : null;

        // On the ladder the character counts as on the ground; leaving it, the body is in the air when the floor is below.
        BodyState? body = _world is not null ? BodyMotion.Start(_world, position, velocity) with { Jumping = false } : null;
        if (next is not null && body is { } attached)
        {
            body = attached with { Airborne = false };
        }

        Step(input, position, electrified);
        AdvanceNodes(movement, time, runScale);
        State = State with
        {
            Body = body,
            Velocity = velocity,
            Yaw = step.Yaw,
            SimulationSeconds = time,
            MovementStartedAt = null,
            Stance = CharacterStance.Ladder,
            Locomotion = step.ActionLocomotion,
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
            JumpAirTicks = 0,
            CrouchLatched = false,
            Ladder = next,
            LadderFlags = step.Flags,
            LadderSprinting = step.StaminaDrain,
            LadderFollowedTicks = animated ? 1 : 0,
            LadderDiverged = start is null && State.LadderDiverged,
            CrouchBlockTicks = (step.Flags & _data.Names.GraphFlags.LadderCrouchInputBlocked) != 0 ? LadderMovement.CrouchBlockTicks : Math.Max(0, State.CrouchBlockTicks - 1),
            Vault = null,
            VaultFinished = false,
            VaultMissed = false,
            VaultFollowedTicks = 0,
            WallRun = null,
            WallRunExitTicks = 0,
            Unsettled = unsettled,
        };
        return State;
    }

    /// <summary>
    /// The Snap Hook item's tick, which runs before the movement node: its hook is thrown, flies, holds on, is called back or
    /// cleared (<see cref="SnapHookUse.StepItem"/>), from the feet before the tick.
    /// </summary>
    /// <param name="controls">The tick's Snap Hook controls.</param>
    /// <param name="frame">Input frame of the tick.</param>
    public void StepSnapHookItem(SnapHookControls controls, uint frame) =>
        State = State with { SnapHook = State.SnapHook.StepItem(_data, controls, frame, State.Body?.Position ?? State.Position, State.GraphFlags(_data), _world) };

    /// <summary>Whether the Snap Hook's move target starts a pull on a tick (from ground movement or a ladder).</summary>
    /// <param name="frame">Input frame of the tick.</param>
    /// <returns>Whether the pull starts.</returns>
    public bool PullStarts(uint frame) =>
        State is { SnapHook.Pull: null, Vaulting: false, WallRun: null, Roll: null, Ram: null, Stance: not CharacterStance.Slide } && SnapHookMovement.CanStart(State.SnapHook.Target, SnapHookUse.Time(frame));

    /// <summary>
    /// A tick pulled by the Snap Hook (<see cref="SnapHookMovement"/>): the pull starts on its first tick, then steps
    /// towards its target until an end releases the target. The client's reports give the position, as the simulated
    /// pull's path depends on a target the server only approximates; without a report the simulated step moves the
    /// character. The action layer shows the pull's stance and running.
    /// </summary>
    /// <param name="input">Character button claims.</param>
    /// <param name="movement">Movement axes and buttons from the same frame.</param>
    /// <param name="yaw">Control heading in radians.</param>
    /// <param name="seconds">Simulation step duration in seconds.</param>
    /// <param name="secondaryPressed">Whether secondary use went down with this frame.</param>
    /// <param name="reported">Position the client reports after the tick, if known.</param>
    /// <param name="before">Position the client reported before the tick, if known.</param>
    /// <param name="unsettled">Whether the reported positions show the character jumping, falling or landing.</param>
    /// <param name="runScale">The character's running speed multiplier (<see cref="MovementModifiers.RunScale"/>).</param>
    /// <returns>The next character state.</returns>
    public CharacterState StepPulled(CharacterInput input, MovementInput movement, double yaw, double seconds, bool secondaryPressed, Vector3D? reported,
        Vector3D? before, bool unsettled = false, double runScale = 1)
    {
        Vector3D feet = State.Body?.Position ?? State.Position;
        Vector3D location = feet with { Z = feet.Z + PlayerStartCapsule.Group.HalfHeight };
        int time = SnapHookUse.Time(input.Frame);
        SnapHookUse use = State.SnapHook;
        Vector3D direction = FlatGroundMovement.Direction(movement, yaw);
        // While the pull takes over, the ground movement it started from still runs under it.
        Vector3D velocity = ShipWindMovement.OnGround(State.Velocity, direction, FlatGroundMovement.Level, seconds, GroundMovementParameters.Armed, true, true, ShipWindNow);
        CharacterStance stance = State.Stance;
        // Only a pull that is still catching up lands heavily, or one that ends: the ground movement takes over then.
        bool measured = true;
        if (use.Pull is not { } pull)
        {
            // The first tick only starts the pull.
            use = use.Target is { } target ? use with { Pull = SnapHookMovement.Begin(target, location) } : use;
        }
        else
        {
            GroundContact ground = State.Body?.Ground ?? default;
            SnapHookStep step = SnapHookMovement.Step(_data, pull, new SnapHookInput(direction, movement.Buttons.HasFlag(MovementButtons.Jump), secondaryPressed)
            {
                Wind = State.Wind?.Push ?? default,
                ShipWind = ShipWindNow,
            }, location,
                State.Velocity, new SnapHookGround(ground.Supported ? feet.Z - ground.Height : double.MaxValue, ground.Walkable), time, seconds);
            velocity = step.Exit == SnapHookExit.None ? SnapHookMovement.BlendIn(velocity, step.Velocity, step.State.Ticks) : step.Velocity;
            stance = step.ActionLayerWritten ? step.Stance : stance;
            use = use with { Pull = step.Exit == SnapHookExit.None ? step.State : null, Target = step.State.Target };
            measured = step.HeavyLandingQuery || step.Exit != SnapHookExit.None;
        }

        Vector3D position = reported ?? new Vector3D(feet.X + (velocity.X * seconds), feet.Y + (velocity.Y * seconds), feet.Z + (velocity.Z * seconds));
        if (reported is { } after && before is { } start)
        {
            velocity = new Vector3D((after.X - start.X) / seconds, (after.Y - start.Y) / seconds, (after.Z - start.Z) / seconds);
        }

        BodyState? body = _world is not null ? BodyMotion.Start(_world, position, velocity) with { Jumping = false } : null;
        HeavyLandingState? landing = measured && body is { } placed ? PutDown(placed, yaw, State.SimulationSeconds + seconds, input.Frame) : null;
        use = landing is null ? use : use with { Pull = null, Target = use.Target is { IsActive: true } reached ? reached.Invalidate(time) : use.Target };
        Step(input, position);
        AdvanceNodes(movement, State.SimulationSeconds + seconds, runScale);
        State = State with
        {
            Position = position,
            Body = body,
            Velocity = velocity,
            Yaw = yaw,
            SimulationSeconds = State.SimulationSeconds + seconds,
            MovementStartedAt = null,
            Stance = stance,
            Locomotion = LocoMode.Running,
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
            CrouchBlockTicks = Math.Max(0, State.CrouchBlockTicks - 1),
            Vault = null,
            VaultFinished = false,
            VaultMissed = false,
            VaultFollowedTicks = 0,
            WallRun = null,
            WallRunExitTicks = 0,
            Unsettled = unsettled || landing is not null,
            SnapHook = use,
        };
        return State;
    }

    /// <summary>
    /// Follows a character through a vault along a path the simulation does not know: its position is the one its client
    /// reports. The action layer shows the vault; the movement state under it is left as it was.
    /// </summary>
    /// <param name="input">Character button claims.</param>
    /// <param name="movement">Movement axes and buttons from the same frame.</param>
    /// <param name="seconds">Simulation step duration in seconds.</param>
    /// <param name="reported">Position the client reports after the tick.</param>
    /// <param name="before">Position the client reported before the tick, if known.</param>
    /// <param name="yaw">Control heading in radians.</param>
    /// <param name="unsettled">Whether the reported positions show the character jumping, falling or landing.</param>
    /// <param name="electrified">Whether electrification disables the flashlight.</param>
    /// <param name="runScale">The character's running speed multiplier (<see cref="MovementModifiers.RunScale"/>).</param>
    /// <returns>The next character state.</returns>
    public CharacterState StepFollowingVault(CharacterInput input, MovementInput movement, double seconds, Vector3D reported, Vector3D? before, double yaw,
        bool unsettled = false, bool electrified = false, double runScale = 1)
    {
        int followed = State.VaultFollowedTicks + 1;
        Step(input, reported, electrified);
        AdvanceNodes(movement, State.SimulationSeconds + seconds, runScale, State.Nodes.VaultRunning ? VaultNodeStep.Vaulting : VaultNodeStep.None);
        return Follow(seconds, reported, before, yaw, unsettled, State.SimulationSeconds + seconds, followed, 0);
    }

    // A tick, ending at a simulation time, the ground movement does not run: running transitions go on, a slide it cut short
    // ends, and the ground node starts again where that left it without one, going on with a sprint (SprintedFor) unless a
    // vault takes over at once; a vault's node takes the tick's vault step. Returns whether a sprint goes on.
    private bool AdvanceNodes(MovementInput movement, double time, double runScale, VaultNodeStep vault = VaultNodeStep.None, VaultNode? vaulted = null,
        WallRunNodeStep wallRun = WallRunNodeStep.None, WallRunNode? ran = null, VaultJumpNode? jumped = null)
    {
        NodeLayout nodes = State.Nodes.Next(movement.Frame, null, 0, vault: vault, vaulted: vaulted, wallRun: wallRun, ran: ran, jumped: jumped);
        double? sprintedFor = nodes.GroundAdded && vault != VaultNodeStep.Start ? SprintedFor(movement, runScale) : null;
        State = State with
        {
            Nodes = nodes,
            GroundNode = nodes.GroundAdded ? GroundNodeState.Fresh(movement.Frame, new MovementInput(movement.Frame, 0, 0, default), sprintedFor) : State.GroundNode,
            SprintStartedAt = sprintedFor is { } sprinted ? time - sprinted : State.SprintStartedAt,
            MovementLocomotion = sprintedFor is null ? State.MovementLocomotion : LocoMode.Sprinting,
        };
        return sprintedFor is not null;
    }

    /// <summary>
    /// Turns the latest tick into the first one of a vault followed from the client's reports: the vault it asked for was
    /// not found, or the client left the simulated vault's path.
    /// </summary>
    /// <param name="seconds">Simulation step duration in seconds.</param>
    /// <param name="reported">Position the client reports after the tick.</param>
    /// <param name="before">Position the client reported before the tick, if known.</param>
    /// <param name="unsettled">Whether the reported positions show the character jumping, falling or landing.</param>
    /// <returns>The resulting character state.</returns>
    public CharacterState FollowVault(double seconds, Vector3D reported, Vector3D? before, bool unsettled = false) =>
        Follow(seconds, reported, before, State.Yaw, unsettled, State.SimulationSeconds, 1, 0);

    // The state of a tick whose position is the one the client reports: a followed vault, or a ladder phase played by an
    // animation.
    private CharacterState Follow(double seconds, Vector3D reported, Vector3D? before, double yaw, bool unsettled, double time, int vaultTicks, int ladderTicks)
    {
        Vector3D velocity = before is { } start
            ? new Vector3D((reported.X - start.X) / seconds, (reported.Y - start.Y) / seconds, (reported.Z - start.Z) / seconds)
            : default;
        BodyState? body = _world is not null ? BodyMotion.Start(_world, reported, velocity) with { Jumping = false } : null;
        bool vault = vaultTicks > 0;
        State = State with
        {
            Position = reported,
            Body = body,
            Velocity = velocity,
            Yaw = yaw,
            SimulationSeconds = time,
            MovementStartedAt = null,
            Stance = vault ? VaultParameters.ActionStance : CharacterStance.Uncontrolled,
            Locomotion = vault ? VaultParameters.ActionLocomotion : LocoMode.Still,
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
            JumpAirTicks = 0,
            CrouchLatched = false,
            Ladder = null,
            LadderFlags = 0,
            LadderFollowedTicks = ladderTicks,
            CrouchBlockTicks = Math.Max(0, State.CrouchBlockTicks - 1),
            Vault = null,
            VaultFinished = false,
            VaultMissed = false,
            VaultFollowedTicks = vaultTicks,
            WallRun = null,
            WallRunExitTicks = 0,
            Unsettled = unsettled,
        };
        return State;
    }

    // A vault step: the search on the tick the client asks for a vault, then the vault's path until its last step.
    private CharacterState? StepVault(CharacterInput input, MovementInput movement, double yaw, double pitch, double seconds,
        VaultDefinitionSet? vaults, bool electrified, double runScale, out bool missed)
    {
        missed = false;
        if (_world is null || State.Body is not { } body)
        {
            return null;
        }

        if (State is { Vault: { } running, VaultFinished: false })
        {
            return JumpsOffVault(running, yaw)
                ? StepVaultJump(input, movement, running, body, yaw, seconds, electrified, runScale)
                : StepVaultPath(input, movement, running, null, body, yaw, seconds, electrified, runScale);
        }

        if (vaults is null || State.Vault is not null || State.Roll is not null || State.Ram is not null || State.Slide is not null || State.HeavyLandingTicks > 0
            || State.MeleeAttacking || State.DescenderBlocksVaults || !VaultDetection.Requested(input) || !VaultDetection.FallSlowEnough(State.Velocity))
        {
            return null;
        }

        if (FindVault(vaults, body, DodgeRollMovement.Direction(movement), yaw, pitch) is { } found)
        {
            return StepVaultPath(input, movement, found, VaultNode.Of(_data, _world, found, vaults), body, yaw, seconds, electrified, runScale);
        }

        missed = true;
        return null;
    }

    // The vault a body at an obstacle would play, before its first step.
    private VaultState? FindVault(VaultDefinitionSet vaults, BodyState body, InputDirection direction, double yaw, double pitch)
    {
        VaultQuery query = new(body.Position with { Z = body.Position.Z + _vaultCapsule.HalfHeight }, yaw, yaw, pitch, direction,
            State.Velocity, body.Ground.Supported ? body.Ground.Normal : Vector3.UnitZ, body.Ground.Carries, body.Airborne, _vaultCapsule);
        return _world is null || VaultDetection.FallCatch(body.Airborne, State.Velocity) || VaultDetection.Trace(_world, query) is not { } trace
            || VaultDetection.Select(vaults, trace, body.Airborne, State.Velocity) is not { } clip || !VaultMovement.CanPlay(clip)
                ? null
                : VaultMovement.Begin(clip, vaults, trace, body.Position, State.Velocity, !body.Airborne, _skills.ClimbSpeedMultiplier);
    }

    // A tick of a vault, the first one with the node it starts: it places the feet along its path; over an obstacle the
    // character is in the air, onto one on the ground.
    private CharacterState StepVaultPath(CharacterInput input, MovementInput movement, VaultState vault, VaultNode? started, BodyState body, double yaw,
        double seconds, bool electrified, double runScale)
    {
        CollisionWorld world = _world ?? throw new InvalidOperationException("A vault needs the level's collision.");
        double flow = FlowState.Drained(State);
        flow = started is not null && _skills.KeepsFlow ? FlowState.Chained(flow) : flow;
        VaultStep step = VaultMovement.Step(vault with { FlowMultiplier = FlowState.SpeedMultiplier(flow) }, body.Position, seconds);
        bool over = step.Mode == RoughMovementMode.Air;
        BodyState moved = BodyMotion.Start(world, step.Position, step.Velocity) with { Airborne = over, Jumping = false, JumpRequestedAt = null, Landing = false };
        Step(input, step.Position, electrified);
        bool sprintsOn = AdvanceNodes(movement, State.SimulationSeconds + seconds, runScale,
            started is not null ? VaultNodeStep.Start : step.Finished ? VaultNodeStep.Exit : VaultNodeStep.Vaulting, started);
        VaultJumpRequest? asked = AskedOff(step.State, movement, yaw);
        ScrambleStatus? held = ScrambleInVault(movement, over, seconds);
        State = WithoutOtherMoves(State) with
        {
            LastScramble = held is { } scramble ? (scramble, input.Frame) : State.LastScramble,
            Body = moved,
            Velocity = step.Velocity,
            Yaw = yaw,
            SimulationSeconds = State.SimulationSeconds + seconds,
            Stance = step.ActionStance,
            Locomotion = held is { Active: true } ? State.Locomotion : step.ActionLocomotion,
            MovementStance = over ? CharacterStance.InAir : CharacterStance.Crouch,
            MovementLocomotion = sprintsOn ? LocoMode.Sprinting : over ? VaultParameters.ActionLocomotion : State.MovementLocomotion,
            CrouchBlockTicks = vault.Asked is null && asked is { Drops: true } ? s_dropBlockTicks : Math.Max(0, State.CrouchBlockTicks - 1),
            CrouchLatched = !over,
            Vault = step.State with { Asked = asked },
            VaultFinished = step.Finished,
        };
        return State;
    }

    // When the character last pressed for a recovery roll, on a tick that ends at a simulation time: presses right after one do not count.
    private double? RecoveryPressedAt(MovementInput movement, double time) =>
        (movement.DodgeRollPressed || movement.CrouchPressed)
            && (State.RecoveryPressedAt is not { } counted || time - counted > HeavyLandingParameters.RecoveryRollPressRepeatSeconds)
                ? time
                : State.RecoveryPressedAt;

    // The heavy landing of a body that falls onto the ground: its level from the fall height, its animation from the impact
    // direction against the heading (the control heading stands in for the game's smoothed steering angle). Its fall height,
    // impact speed and first tick stay with it for the fall damage the raid applies.
    private HeavyLandingState BeginLanding(BodyState falling, double heading, bool pressed, bool blocked, uint frame)
    {
        double height = HeavyLandingParameters.FallHeight(falling.Position.Z - falling.Ground.Height, falling.FallVelocity.Z, AirMovementParameters.FallAcceleration);
        Vector3D impact = new(Math.Round(falling.FallVelocity.X), Math.Round(falling.FallVelocity.Y), Math.Round(falling.FallVelocity.Z));
        return HeavyLandingMovement.Begin(_data, height, impact, falling.Velocity, heading, HeavyLandingMovement.IsRecoveryRoll(height, pressed, blocked, _skills.RecoveryRollHeightAddend)) with
        {
            StartFrame = frame,
            Impact = impact,
            FastRecovery = _skills.FastLandingRecovery,
        };
    }

    /// <summary>The client attached its character to a zipline: from this tick it rides the line (<see cref="ZiplineRide"/>).</summary>
    /// <param name="line">The line.</param>
    public void AttachZipline(ZiplineLine line) => State = State with { Zipline = new ZiplineRide(line) };

    /// <summary>A ride goes on by a tick while the client's reported position after it keeps its hands on the line, else it ends.</summary>
    /// <param name="before">The reported position before the tick, if known.</param>
    /// <param name="reported">The reported position after the tick.</param>
    /// <param name="jumped">Whether the player pressed jump in the tick.</param>
    public void FollowZipline(Vector3D? before, Vector3D reported, bool jumped)
    {
        if (State.Zipline is { } ride)
        {
            State = State with { Zipline = ride.After(_data, before, reported, jumped) };
        }
    }

    /// <summary>Ends the current zipline ride (for example when its anchor is destroyed), leaving the character airborne.</summary>
    /// <returns>Whether a ride was active and ended.</returns>
    public bool DetachZipline()
    {
        if (State.Zipline is null)
        {
            return false;
        }

        State = State with { Zipline = null };
        return true;
    }

    /// <summary>Whether the character is in a heavy landing that has not finished, the one a fatal fall plays out.</summary>
    private bool InHeavyLanding => State is { Landing: not null, LandingFinished: false, LandingBlend.Total: 0 };

    /// <summary>
    /// The fall of the heavy landing under way downed the character: the landing plays out fatally (see
    /// <see cref="HeavyLandingState.Fatal"/>). It ends a use of the Snap Hook.
    /// </summary>
    /// <returns>The resulting character state, or null when no heavy landing runs.</returns>
    public CharacterState? LandFatally()
    {
        if (State.Landing is { Fatal: true })
        {
            State = State with { SnapHook = SnapHookUse.None };
            return State;
        }

        if (!InHeavyLanding)
        {
            return null;
        }

        State = State with { Landing = Fatal(State.Landing!.Value), Stance = CharacterStance.Dbno, SnapHook = SnapHookUse.None };
        return State;
    }

    // A heavy landing whose fall downed the character: the highest level's animation for the landing's direction, from where
    // the landing has got to, played with the character down.
    private HeavyLandingState Fatal(HeavyLandingState landing) =>
        HeavyLandingMovement.Begin(_data, FallDamageParameters.FatalLevelHeight, landing.Impact, State.Velocity, landing.Heading) with
        {
            Ticks = landing.Ticks,
            FallHeight = landing.FallHeight,
            ImpactVerticalSpeed = landing.ImpactVerticalSpeed,
            StartFrame = landing.StartFrame,
            Impact = landing.Impact,
            FastRecovery = landing.FastRecovery,
            Fatal = true,
        };

    // Whether a landing this tick is measured: always, except while riding a zipline past its catch.
    private bool MeasuresLandings => State.Zipline is not { Catching: false };

    // Whether a body falling onto the ground lands heavily: it comes down fast enough, from high enough.
    private static bool LandsHeavily(BodyState falling) =>
        falling.FallVelocity.Z < HeavyLandingParameters.DetectionVerticalSpeed
        && HeavyLandingParameters.FallHeight(falling.Position.Z - falling.Ground.Height, falling.FallVelocity.Z, AirMovementParameters.FallAcceleration)
        > HeavyLandingParameters.Height;

    // Whether the character, crouched where it is, has room to stand up. The client decides that where it says the character
    // is, which can be slightly deeper in a wall than the simulated body.
    private bool CanStand(Vector3D? reported) => _world is null || State.Body is not { } body || BodyMotion.CanStand(_world, reported ?? body.Position);

    // A sprint only counts above the walking speed, which whatever slows the character down lowers too.
    private LocoMode Locomotion(double expected, double current, bool sprinting, bool shuffling, double walkingSpeed)
    {
        bool expectingMovement = Math.Abs(expected) > GroundMovementParameters.NearlyZeroSpeed;
        if (!expectingMovement && Math.Abs(current) <= GroundMovementParameters.NearlyZeroSpeed)
        {
            return LocoMode.Still;
        }

        if (sprinting && expected > walkingSpeed)
        {
            return LocoMode.Sprinting;
        }

        if (shuffling || (expectingMovement && expected < GroundMovementParameters.WalkingModeSpeedThreshold))
        {
            return LocoMode.Walking;
        }

        return expectingMovement ? LocoMode.Running : State.MovementLocomotion;
    }

    // The velocity a share of the way from one movement's to another's.
    private static Vector3D Blend(Vector3D from, Vector3D to, double share) =>
        new(from.X + ((to.X - from.X) * share), from.Y + ((to.Y - from.Y) * share), 0);
}
