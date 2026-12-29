using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>The knockback node of the character simulation.</summary>
public sealed partial class CharacterSimulation
{
    // Whether the character's fall ends on the coming tick, and hard enough for a heavy landing.
    private bool AboutToLandHeavily(uint frame) =>
        State.Body is { Airborne: true } falling && MeasuresLandings && LandsHeavily(falling) && BodyMotion.Begin(falling, frame, false) is { Airborne: false };

    /// <summary>
    /// The knockback that moves the character on the coming tick: the one that runs, or the one a push starts. A character
    /// that is being pushed ignores another push, and a heavy landing takes over from either.
    /// </summary>
    /// <param name="frame">The tick's input frame.</param>
    /// <param name="yaw">Control heading in radians, which stands in for the game's smoothed steering angle.</param>
    /// <param name="push">The push of the tick, or <see cref="Push.None"/>.</param>
    /// <returns>The knockback before the tick's step, or null when the character moves on its own.</returns>
    public KnockbackState? KnockbackOn(uint frame, double yaw, Push push) => State.Knockback switch
    {
        _ when AboutToLandHeavily(frame) => null,
        { Running: true, Finished: var finished } running => finished ? null : running,
        _ => KnockbackMovement.Begin(_data, push, yaw, frame),
    };

    /// <summary>
    /// A tick of a pushed character: the animation's root motion along its heading moves it, taking over from the movement it
    /// leaves during the first ticks, and the movement input does nothing. A throw launches it into the air instead, where it
    /// falls until it lands. A push ends every other move, also a jump that was pressed but has not taken off: only the
    /// character's ordinary movement takes off.
    /// </summary>
    /// <param name="input">Character button claims.</param>
    /// <param name="yaw">Control heading in radians.</param>
    /// <param name="seconds">Simulation step duration in seconds.</param>
    /// <param name="knockback">The knockback before the step (<see cref="KnockbackOn"/>).</param>
    /// <param name="position">Reported position, used when the body is not simulated.</param>
    /// <param name="electrified">Whether electrification disables the flashlight.</param>
    /// <returns>The next character state.</returns>
    public CharacterState StepKnockback(CharacterInput input, double yaw, double seconds, KnockbackState knockback, Vector3D? position = null, bool electrified = false)
    {
        bool starts = knockback.Ticks == 0;
        int step = knockback.Ticks + 1;
        BodyState? body = _world is not null && State.Body is { } standing ? BodyMotion.Begin(standing with { JumpRequestedAt = null }, input.Frame, false) : null;
        bool airborne = knockback.Push.Throws || body is { Airborne: true };
        double? groundHeight = knockback.Push.Throws ? null : starts ? ReportedGround() : knockback.GroundHeight;
        Vector3D velocity;
        bool finished;
        if (knockback.Push.Throws)
        {
            (body, velocity) = Thrown(knockback, body, seconds);
            position = body?.Position ?? position;
            finished = step > KnockbackParameters.MostThrownTicks || (step > KnockbackParameters.LeastThrownTicks && body is { } flown && BodyMotion.Supported(flown));
        }
        else
        {
            KnockbackLevel level = _data.Movement.KnockbackLevels[knockback.Level];
            finished = step >= KnockbackMovement.FinishStep(level, knockback.Side);
            velocity = Blend(State.Velocity, InShipWind(KnockbackMovement.Velocity(level, knockback, step, seconds), airborne, seconds),
                Math.Min(1, knockback.Ticks / (double)KnockbackParameters.EntryTicks));
            if (_world is not null && body is { } begun)
            {
                BodyState moved = BodyMotion.Move(_world, begun, velocity, seconds);
                groundHeight = moved.Airborne || BodyMotion.Supported(moved) ? null : groundHeight;
                moved = groundHeight is { } height ? BodyMotion.StandAt(moved, moved.Position with { Z = height }) : moved;
                (body, position, velocity) = (moved, moved.Position, moved.Velocity);
            }
        }

        KnockbackNode? started = starts
            ? new KnockbackNode(knockback.Push.Throws ? 0 : _data.Movement.KnockbackClipId(knockback.Level, knockback.Side) ?? 0, knockback.Heading, knockback.Push)
            : null;
        NodeLayout nodes = State.Nodes.NextKnockback(input.Frame, started, State is { Ladder: not null } or { LadderFollowedTicks: > 0 },
            State.Zipline is not null, State.SnapHook.Pull is not null, DeathNodeStep.Of(State));
        CharacterStance stance = starts ? State.MovementStance : CharacterStance.Stand;
        Step(input, position, electrified);
        State = State with
        {
            Body = body,
            Velocity = velocity,
            Yaw = yaw,
            SimulationSeconds = State.SimulationSeconds + seconds,
            Knockback = knockback with { Ticks = step, Finished = finished, GroundHeight = groundHeight },
            MovementStartedAt = null,
            Stance = airborne ? CharacterStance.InAir : CharacterStance.Uncontrolled,
            Locomotion = LocoMode.Still,
            MovementStance = stance,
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
            CrouchBlockTicks = Math.Max(0, State.CrouchBlockTicks - 1),
            Ladder = null,
            LadderFlags = 0,
            LadderFollowedTicks = 0,
            Zipline = null,
            Vault = null,
            VaultFinished = false,
            VaultMissed = false,
            VaultFollowedTicks = 0,
            WallRun = null,
            WallRunExitTicks = 0,
            SnapHook = SnapHookUse.None,
            GrapplingHook = State.GrapplingHook.End(),
            Unsettled = true,
            Downed = null,
            Nodes = nodes,
        };
        return State;
    }

    /// <summary>Something takes over from a running knockback on the coming tick; nothing changes when none runs.</summary>
    /// <param name="frame">The tick's input frame.</param>
    /// <returns>Whether a knockback ran.</returns>
    public bool LeaveKnockback(uint frame)
    {
        if (State.Knockback is not { Running: true } running)
        {
            return false;
        }

        State = State with { Knockback = running with { LeftAt = frame } };
        return true;
    }

    /// <summary>The character's body strayed too far from the client's reports to set them aside any longer.</summary>
    public void Stray() => State = State with { Knockback = State.Knockback is { } strayed ? strayed with { Strayed = true } : null };

    // A tick of a thrown character: launched at the throw's velocity, also from ground that still holds it shortly after, it
    // falls; on the ground it slides on. Whether the game gives it less than the full speed while it blends in is not known.
    private (BodyState? Body, Vector3D Velocity) Thrown(KnockbackState knockback, BodyState? begun, double seconds)
    {
        Vector3D launch = KnockbackMovement.Launch(knockback.Push);
        if (_world is null || begun is not { } body)
        {
            return (begun, launch);
        }

        if (knockback.Ticks == 0 || (!body.Airborne && knockback.Ticks < KnockbackParameters.LaunchTicks))
        {
            // The first tick moves at the launch speed; the fall's share of it is taken off again.
            Vector3D velocity = launch with { Z = launch.Z + (AirMovementParameters.FallAcceleration * seconds) };
            body = body with { Airborne = true, Jumping = false, Landing = false, LandingTicks = 0, Velocity = velocity };
        }

        BodyState moved = BodyMotion.Move(_world, body, ShipWindMovement.Thrown(body.Velocity, ShipWindNow, begun is { Airborne: true }, seconds), seconds);
        return (moved, moved.Velocity);
    }

    // Height of the ground the body stands on when the level's collision holds none there (something the raid spawned, such as a
    // raider hatch). The reports showed it, and they are set aside while the push starts.
    private double? ReportedGround() =>
        _world is not null && State.Body is { Airborne: false, Ground: { Carries: true, Height: var height } } standing
        && !BodyMotion.Supported(BodyMotion.Start(_world, standing.Position) with { Airborne = false })
            ? height
            : null;

    // Whether a tick blends out of a knockback into ground movement.
    private bool BlendsOutOfKnockback(uint frame) => State.Knockback is { LeftAt: { } left } && frame - left < KnockbackParameters.ExitTicks;

    // The velocity of a tick of ground movement: after a knockback's last step it takes over from the animation's in equal
    // steps, while the animation plays on.
    private Vector3D AfterKnockback(Vector3D velocity, uint frame, double seconds)
    {
        if (!BlendsOutOfKnockback(frame) || State.Knockback is not { LeftAt: { } left } knockback)
        {
            return velocity;
        }

        int since = (int)(frame - left);
        Vector3D animated = knockback.Push.Throws
            ? KnockbackMovement.Launch(knockback.Push) with { Z = 0 }
            : InShipWind(KnockbackMovement.Velocity(_data.Movement.KnockbackLevels[knockback.Level], knockback, knockback.Ticks + 1 + since, seconds),
                State.Body is { Airborne: true }, seconds);
        return Blend(animated, velocity, since / (double)KnockbackParameters.ExitTicks);
    }
}
