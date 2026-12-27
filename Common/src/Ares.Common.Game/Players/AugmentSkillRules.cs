namespace Ares.Common.Game.Players;

/// <summary>What the skills of augments do where the game data does not say (<c>content/augment-skills.json</c>).</summary>
/// <param name="AntiTickDetachDelaySeconds">Seconds until Anti-Tick Field throws off the ARCs that hold on to a raider.</param>
/// <param name="EmergencyAdrenalineStamina">Stamina Emergency Adrenaline gives in all when a raider's shield breaks.</param>
/// <param name="EmergencyAdrenalineSeconds">Seconds over which it gives that stamina.</param>
/// <param name="EmergencyAdrenalineCooldownSeconds">Seconds before another break of the shield gives any.</param>
public sealed record AugmentSkillRules(
    double AntiTickDetachDelaySeconds,
    double EmergencyAdrenalineStamina,
    double EmergencyAdrenalineSeconds,
    double EmergencyAdrenalineCooldownSeconds);
