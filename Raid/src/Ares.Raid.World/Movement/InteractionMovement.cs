using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>The movement input an interaction allows.</summary>
public static class InteractionMovement
{
    /// <summary>
    /// The movement input that may go on during an interaction that immobilizes the character: the direction held when it
    /// began, until the player lets go of it. Any other firm input ends the interaction.
    /// </summary>
    /// <param name="acceptable">The direction that could go on until this tick.</param>
    /// <param name="direction">Eight-way direction of the tick's movement input.</param>
    /// <param name="strength">Its strength, 0 to 1.</param>
    /// <returns>The direction that can go on from this tick, or null when the input ends the interaction.</returns>
    public static InputDirection? StillAcceptable(InputDirection acceptable, InputDirection direction, double strength) =>
        !double.IsFinite(strength) ? null
            : strength < InteractionMovementParameters.CancelInputStrength ? InputDirection.None
            : direction == acceptable ? acceptable
            : null;
}
