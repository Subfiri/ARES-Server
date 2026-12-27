namespace Ares.Structs.Game.Characters;

/// <summary>
/// How the health of a raider whose augment brings Health Regen or Health Regen++ comes back on its own: the script values of
/// the ability <c>UCharacterAbilityHealthRegenSkill</c> and its effect <c>UHealthRegenEffect</c>. The skill holds how much each
/// execution gives; the better one of two counts. It goes on to full health and waits like
/// <see cref="CriticalHealthRegeneration"/> before it starts.
/// </summary>
public static class AugmentHealthRegeneration
{
    /// <summary>Seconds between two executions; the first comes as the effect is applied.</summary>
    public const double PeriodSeconds = 5;
}

/// <summary>
/// How a downed raider whose augment brings Emergency Tourniquet recovers while they lie still: the script values of
/// <c>UHealthComponent</c>. The bleed stops meanwhile.
/// </summary>
public static class FullBodyTourniquet
{
    /// <summary>The share of the full downed health it goes up to (<c>FullBodyTourniquetHealToFraction</c>).</summary>
    public const double HealToFraction = 0.75;

    /// <summary>Downed health that comes back each second (<c>FullBodyTourniquetHealPerSecond</c>).</summary>
    public const double HealthPerSecond = 1;

    /// <summary>Seconds between two steps (<c>FullBodyTourniquetHealPeriod</c>).</summary>
    public const double PeriodSeconds = 1;
}
