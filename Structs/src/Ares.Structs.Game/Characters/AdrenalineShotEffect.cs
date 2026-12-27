namespace Ares.Structs.Game.Characters;

/// <summary>
/// The stamina that comes in over time with a weak Adrenaline Shot: the script values of the effect
/// <c>UAdrenalineShotGameplayEffect</c>. It gives 0.5 stamina every period for 5 seconds.
/// </summary>
public static class AdrenalineShotEffect
{
    /// <summary>Seconds between two executions; the first comes as the effect is applied.</summary>
    public const double PeriodSeconds = 0.1;
}
