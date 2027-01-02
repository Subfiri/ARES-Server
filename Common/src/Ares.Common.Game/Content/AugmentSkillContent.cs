using System.Text.Json.Serialization;
using Ares.Common.Game.Players;

namespace Ares.Common.Game.Content;

/// <summary><c>augment-skills.json</c> (see <see cref="AugmentSkillRules"/>).</summary>
internal sealed record AugmentSkillDocument(
    [property: JsonPropertyName("antiTickDetachDelaySeconds")] double? AntiTickDetachDelaySeconds,
    [property: JsonPropertyName("emergencyAdrenalineStamina")] double? EmergencyAdrenalineStamina,
    [property: JsonPropertyName("emergencyAdrenalineSeconds")] double? EmergencyAdrenalineSeconds,
    [property: JsonPropertyName("emergencyAdrenalineCooldownSeconds")] double? EmergencyAdrenalineCooldownSeconds,
    [property: JsonPropertyName("emergencySmokeCooldownSeconds")] double? EmergencySmokeCooldownSeconds,
    [property: JsonPropertyName("revivalTopUpDurationSeconds")] double? RevivalTopUpDurationSeconds,
    [property: JsonPropertyName("revivalTopUpMaxEffectDurationSeconds")] double? RevivalTopUpMaxEffectDurationSeconds,
    [property: JsonPropertyName("revivalTopUpHealthPerSecond")] double? RevivalTopUpHealthPerSecond,
    [property: JsonPropertyName("revivalTopUpPeriodSeconds")] double? RevivalTopUpPeriodSeconds,
    [property: JsonPropertyName("revivalTopUpRadiusCm")] double? RevivalTopUpRadiusCm,
    [property: JsonPropertyName("revivalTopUpCooldownSeconds")] double? RevivalTopUpCooldownSeconds);

/// <summary>Turns <c>augment-skills.json</c> into <see cref="AugmentSkillRules"/>.</summary>
internal static class AugmentSkillContent
{
    public static AugmentSkillRules Rules(AugmentSkillDocument document, Func<string, AresContentException> invalid)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(invalid);
        return new AugmentSkillRules(
            Positive("antiTickDetachDelaySeconds", document.AntiTickDetachDelaySeconds, invalid),
            Positive("emergencyAdrenalineStamina", document.EmergencyAdrenalineStamina, invalid),
            Positive("emergencyAdrenalineSeconds", document.EmergencyAdrenalineSeconds, invalid),
            Positive("emergencyAdrenalineCooldownSeconds", document.EmergencyAdrenalineCooldownSeconds, invalid),
            Positive("emergencySmokeCooldownSeconds", document.EmergencySmokeCooldownSeconds, invalid),
            Positive("revivalTopUpDurationSeconds", document.RevivalTopUpDurationSeconds, invalid),
            Positive("revivalTopUpMaxEffectDurationSeconds", document.RevivalTopUpMaxEffectDurationSeconds, invalid),
            Positive("revivalTopUpHealthPerSecond", document.RevivalTopUpHealthPerSecond, invalid),
            Positive("revivalTopUpPeriodSeconds", document.RevivalTopUpPeriodSeconds, invalid),
            Positive("revivalTopUpRadiusCm", document.RevivalTopUpRadiusCm, invalid),
            Positive("revivalTopUpCooldownSeconds", document.RevivalTopUpCooldownSeconds, invalid));
    }

    private static double Positive(string name, double? value, Func<string, AresContentException> invalid) =>
        value is { } number && double.IsFinite(number) && number > 0
            ? number
            : throw invalid($"{name}: must be a positive number");
}
