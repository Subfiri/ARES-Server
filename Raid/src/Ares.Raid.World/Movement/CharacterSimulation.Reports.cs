using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>What the client's reports of its place do to the character simulation.</summary>
public sealed partial class CharacterSimulation
{
    /// <summary>
    /// Continues the running ladder climb, heavy landing, knockback or ram from a body the client reported, for the rest of that
    /// move: its path has left the client's.
    /// </summary>
    /// <param name="body">The body at the reported position.</param>
    /// <param name="stands">Whether the client's character hardly moved on the tick.</param>
    /// <returns>The resulting character state.</returns>
    public CharacterState FollowReport(BodyState body, bool stands)
    {
        State = State with
        {
            Body = State.Ladder is not null ? body with { Airborne = false } : body,
            Position = body.Position,
            Velocity = body.Velocity,
            LadderDiverged = State.Ladder is not null || State.LadderDiverged,
            LandingFollowed = State.Landing is not null,
            Knockback = State.Knockback is { Running: true } running ? running with { Followed = true } : State.Knockback,
            Ram = State is { Ramming: true, Ram: { } ram } ? RamMovement.Follow(ram, stands) : State.Ram,
        };
        return State;
    }

    /// <summary>Replaces the body, keeping the rest of the state.</summary>
    /// <param name="body">The body to continue from.</param>
    /// <returns>The resulting character state.</returns>
    public CharacterState Reseat(BodyState body)
    {
        HeavyLandingState? landing = State.Landing;
        int ticks = State.HeavyLandingTicks;
        if (landing is null && State.Downed is null && MeasuresLandings && PutDown(body, State.Yaw, State.SimulationSeconds, State.Frame) is { } fallen)
        {
            (landing, ticks) = (fallen, 1);
        }

        State = State with
        {
            Downed = State.Downed is { Stage: DownedStage.Downed } down
                ? down with
                {
                    Lies = down.Lies || !body.Airborne,
                    Fell = down is { Lies: true, Fell: null } ? PutDown(body, State.Yaw, State.SimulationSeconds, State.Frame) : down.Fell,
                }
                : State.Downed,
            Body = body,
            Position = body.Position,
            Velocity = body.Velocity,
            Landing = landing,
            HeavyLandingTicks = ticks,
            LandingRecoveryTag = ticks == 1 && landing is { } started ? started.Recovery : State.LandingRecoveryTag,
            // The re-seated body decides as well: in the air, landing or about to jump, frames wait.
            Unsettled = State.Unsettled || landing is not null || body.Airborne || body.Landing || body.JumpRequestedAt is not null,
        };
        return State;
    }

    // The heavy landing of the body in the air that a tick puts down on the ground, when it fell far enough: the tick counts
    // as the landing's first, and its animation moves the character from the next one. A raider who is down can't roll out of it.
    private HeavyLandingState? PutDown(BodyState body, double yaw, double time, uint frame)
    {
        if (State.Body is not { Airborne: true } falling || body.Airborne || !LandsHeavily(falling))
        {
            return null;
        }

        bool pressed = State is { Downed: null, RecoveryPressedAt: { } at } && time - at <= HeavyLandingParameters.RecoveryRollPressSeconds;
        return BeginLanding(falling, yaw, pressed, blocked: false, frame) with { Ticks = 1 };
    }
}
