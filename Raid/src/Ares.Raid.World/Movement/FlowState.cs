using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>
/// The flow meter of a character with the skill In The Flow: chained moves fill it, time empties it, and exhaustion or
/// damage ends it. While it is not empty, moves cost less stamina and vaults play faster. Without the skill it stays empty.
/// </summary>
public static class FlowState
{
    /// <summary>What a tick starts with: the meter of the tick before, less what the tick empties.</summary>
    /// <param name="before">The character before the tick.</param>
    /// <returns>The meter, from 0 to 1.</returns>
    public static double Drained(CharacterState before)
    {
        if (!double.IsFinite(before.FlowMeter) || before.FlowMeter <= 0 || before.Exhausted)
        {
            return 0;
        }

        bool onFeet = before.Nodes.GroundSlot >= 0 && before.Nodes.ActiveSlot == before.Nodes.GroundSlot;
        double speed = onFeet && before.Locomotion != LocoMode.Sprinting ? FlowStateParameters.NoSprintDrainMultiplier : 1;
        double start = Math.Min(before.FlowMeter, 1);
        return Math.Max(0, start - (PawnBlackboard.TickSeconds * speed / FlowStateParameters.FullDrainSeconds));
    }

    /// <summary>The meter after one more chained move.</summary>
    /// <param name="meter">The meter before it.</param>
    /// <returns>The meter, from 0 to 1.</returns>
    public static double Chained(double meter)
    {
        double start = double.IsFinite(meter) ? Math.Clamp(meter, 0, 1) : 0;
        return Math.Min(start + FlowStateParameters.ChainGain, 1);
    }

    /// <summary>What the meter multiplies stamina costs by.</summary>
    /// <param name="meter">The meter.</param>
    /// <returns>The multiplier.</returns>
    public static double CostMultiplier(double meter) =>
        double.Lerp(1, FlowStateParameters.StaminaCostMultiplierAtMaximum, double.IsFinite(meter) ? Math.Clamp(meter, 0, 1) : 0);

    /// <summary>What the meter multiplies the speed of vaults by.</summary>
    /// <param name="meter">The meter.</param>
    /// <returns>The multiplier.</returns>
    public static double SpeedMultiplier(double meter) =>
        double.Lerp(1, FlowStateParameters.SpeedMultiplierAtMaximum, double.IsFinite(meter) ? Math.Clamp(meter, 0, 1) : 0);
}
