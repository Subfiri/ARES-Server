namespace Ares.Common.Game.Players;

/// <summary>What the skills of augments do where the game data does not say (<c>content/augment-skills.json</c>).</summary>
/// <param name="AntiTickDetachDelaySeconds">Seconds until Anti-Tick Field throws off the ARCs that hold on to a raider.</param>
/// <param name="EmergencyAdrenalineStamina">Stamina Emergency Adrenaline gives in all when a raider's shield breaks.</param>
/// <param name="EmergencyAdrenalineSeconds">Seconds over which it gives that stamina.</param>
/// <param name="EmergencyAdrenalineCooldownSeconds">Seconds before another break of the shield gives any.</param>
/// <param name="EmergencySmokeCooldownSeconds">Seconds before another break of the shield drops a Li'l Smoke Grenade again (Emergency Smoke).</param>
/// <param name="RevivalTopUpDurationSeconds">Seconds Cloud of Renewal heals after a revive (45 HP over 3 s).</param>
/// <param name="RevivalTopUpMaxEffectDurationSeconds">Seconds the Cloud of Renewal world item lasts (<c>BP_WItem_HealthCloud.MaxEffectDuration</c>).</param>
/// <param name="RevivalTopUpHealthPerSecond">Health per second Cloud of Renewal restores (<c>DamagePerApplication = -1.5</c> per 0.1 s).</param>
/// <param name="RevivalTopUpPeriodSeconds">Seconds between two healing steps of Cloud of Renewal (<c>ApplyGameplayEffectInterval</c>).</param>
/// <param name="RevivalTopUpRadiusCm">Radius in cm of the Cloud of Renewal healing cloud (<c>GasGameplayEffectRadius</c>).</param>
/// <param name="RevivalTopUpCooldownSeconds">Seconds before another revive deploys Cloud of Renewal (<c>ThirdModifierValue</c>).</param>
public sealed record AugmentSkillRules(
    double AntiTickDetachDelaySeconds,
    double EmergencyAdrenalineStamina,
    double EmergencyAdrenalineSeconds,
    double EmergencyAdrenalineCooldownSeconds,
    double EmergencySmokeCooldownSeconds,
    double RevivalTopUpDurationSeconds,
    double RevivalTopUpMaxEffectDurationSeconds,
    double RevivalTopUpHealthPerSecond,
    double RevivalTopUpPeriodSeconds,
    double RevivalTopUpRadiusCm,
    double RevivalTopUpCooldownSeconds);
