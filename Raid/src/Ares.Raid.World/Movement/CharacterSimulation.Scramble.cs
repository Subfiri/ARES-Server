using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>
/// Scrambling up and tumbling down steep ground (<see cref="ScrambleMovement"/>) while the character is on its feet. Ground
/// movement, dodge rolls and heavy landings run it; a slide ends it and a vault holds it. After any other move the state lasts
/// for <see cref="ScrambleParameters.KeptTicks"/>.
/// </summary>
public sealed partial class CharacterSimulation
{
    // How long the character's sprint keeps a scramble up, or null when it does none: it sprints since the tick before, not
    // backwards and without the jump button.
    private double? SustainedScramble(MovementInput movement) =>
        movement.Buttons.HasFlag(MovementButtons.Sprint) && !movement.Buttons.HasFlag(MovementButtons.Jump) && State is
        {
            Locomotion: LocoMode.Sprinting,
            GroundNode.InputDirection: not (InputDirection.Backward or InputDirection.BackwardLeft or InputDirection.BackwardRight),
        }
                ? ScrambleParameters.SustainSeconds + _skills.ScrambleSeconds
                : null;

    // The scramble state of a tick of ground or air movement, after that of the animation it takes over from. The tick a fall
    // ends on still counts as one in the air.
    private ScrambleStatus ScrambleOnGround(MovementInput movement, ScrambleStatus? left) => ScrambleMovement.Update(left ?? State.Scramble, Floor(State.Body).Normal, false,
        State.Velocity, State.Body is { Airborne: true }, State.GroundNode.InputDirection == InputDirection.None, SustainedScramble(movement), again: left is not null);

    // The velocity of the dodge roll or heavy landing that ground movement takes over from after its last tick, or null when
    // there is none. Steep ground makes it tumble until the end.
    private Vector3D? MoveLeftAnimation(bool airborne, double seconds, out ScrambleStatus? scramble)
    {
        scramble = null;
        return State switch
        {
            { Landing: { } landing, LandingBlend.Total: > 0 } => MoveAnimated(
                HeavyLandingMovement.Step(landing, State.Velocity, !airborne, -AirMovementParameters.FallAcceleration, seconds).Velocity, airborne, seconds, rolls: false, out scramble),
            { Roll: { } roll, RollExitTicks: > 0 and < DodgeRollParameters.ExitBlendTicks } => MoveAnimated(
                DodgeRollMovement.Step(_data, roll with { Ticks = roll.Ticks - 1 }, State.Velocity, true, 0, seconds).Velocity, airborne, seconds, rolls: true, out scramble),
            _ => null,
        };
    }

    // A tick of ground movement in the wind on the Frigate, along steep ground with the push of a tumble.
    private Vector3D MoveOnGround(Vector3D input, Vector3D underfoot, double seconds, GroundMovementParameters ground, bool steerAboveMaximum, bool fixBrakingOvershoot,
        ref ScrambleStatus? scramble)
    {
        GroundMovementParameters blown = ShipWindMovement.Grip(ground, ShipWindNow);
        Vector3D velocity = FlatGroundMovement.CalculateVelocity(State.Velocity, input, underfoot, seconds, blown, steerAboveMaximum, fixBrakingOvershoot);
        if (scramble is { Active: true } steep)
        {
            (velocity, scramble) = ScrambleMovement.Push(steep, underfoot, seconds, velocity);
        }

        return FlatGroundMovement.Round(ShipWindMovement.Push(velocity, ShipWindNow, seconds, blown, input, underfoot));
    }

    // The horizontal velocity of a tick that an animation moves the character in (a dodge roll, a heavy landing, a death). Steep ground
    // makes it tumble: a landing or a death then only slides down, a roll adds to the slide without getting faster than it.
    private Vector3D MoveAnimated(Vector3D animated, bool airborne, double seconds, bool rolls, out ScrambleStatus? scramble)
    {
        Vector3D normal = Floor(State.Body).Normal;
        ScrambleStatus status = ScrambleMovement.Update(State.Scramble, normal, true, animated with { Z = State.Velocity.Z }, airborne,
            State.GroundNode.InputDirection == InputDirection.None);
        scramble = status;
        if (!status.Tumbling)
        {
            return InShipWind(animated with { Z = 0 }, airborne, seconds);
        }

        (Vector3D velocity, scramble) = ScrambleMovement.Push(status, normal, seconds, State.Velocity);
        velocity = rolls ? ScrambleMovement.Roll(animated with { Z = State.Velocity.Z }, velocity) : velocity;
        return ShipWindMovement.Thrown(velocity, ShipWindNow, airborne: false, seconds) with { Z = 0 };
    }

    // The scramble state of a tick of a vault: held until the character is over the obstacle, though the ground movement the
    // vault takes over from still runs it for the first ticks. Null when the vault leaves it alone.
    private ScrambleStatus? ScrambleInVault(MovementInput movement, bool over, double seconds)
    {
        if (over)
        {
            return null;
        }

        if (State.Nodes.VaultEntrySlot < 0)
        {
            return State.Scramble.Active ? State.Scramble : null;
        }

        Vector3D normal = Floor(State.Body).Normal;
        ScrambleStatus running = ScrambleMovement.Update(State.Scramble, normal, false, State.Velocity, false, State.GroundNode.InputDirection == InputDirection.None,
            SustainedScramble(movement));
        return ScrambleMovement.Push(running, normal, seconds, State.Velocity).Status;
    }
}
