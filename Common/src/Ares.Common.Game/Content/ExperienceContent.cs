using System.Collections.Frozen;
using System.Text.Json.Serialization;
using Ares.Common.Game.Experience;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Game.Content;

/// <summary><c>experience.json</c> (see <see cref="ExperienceRules"/>).</summary>
internal sealed record ExperienceDocument(
    [property: JsonPropertyName("levels")] IReadOnlyList<long> Levels,
    [property: JsonPropertyName("survivalPerSecond")] double SurvivalPerSecond,
    [property: JsonPropertyName("extractionBonus")] double ExtractionBonus,
    [property: JsonPropertyName("raiders")] RaiderExperienceDocument Raiders,
    [property: JsonPropertyName("arcs")] IReadOnlyDictionary<string, ArcExperienceDocument> Arcs,
    [property: JsonPropertyName("interactions")] IReadOnlyDictionary<string, InteractionExperienceDocument> Interactions);

/// <summary>Experience for fighting raiders (see <see cref="RaiderExperience"/>).</summary>
internal sealed record RaiderExperienceDocument(
    [property: JsonPropertyName("damagePerPoint")] double DamagePerPoint,
    [property: JsonPropertyName("knockdown")] int Knockdown,
    [property: JsonPropertyName("knockdownAssist")] int KnockdownAssist,
    [property: JsonPropertyName("repeatKnockdownSeconds")] double RepeatKnockdownSeconds);

/// <summary>Experience for fighting one ARC (see <see cref="ArcExperience"/>).</summary>
internal sealed record ArcExperienceDocument(
    [property: JsonPropertyName("damagePerPoint")] double DamagePerPoint,
    [property: JsonPropertyName("kill")] int Kill,
    [property: JsonPropertyName("killAssist")] int KillAssist);

/// <summary>Experience for one interaction (see <see cref="InteractionExperience"/>).</summary>
internal sealed record InteractionExperienceDocument(
    [property: JsonPropertyName("amount")] int Amount,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("firstOnly")] bool FirstOnly = false,
    [property: JsonPropertyName("repeats")] bool Repeats = false);

/// <summary>Turns <c>experience.json</c> into the experience rules, refusing values out of range.</summary>
internal static class ExperienceContent
{
    private static readonly FrozenDictionary<string, ExperienceCategory> s_categories = new Dictionary<string, ExperienceCategory>
    {
        ["explore"] = ExperienceCategory.Explore,
        ["scavenge"] = ExperienceCategory.Scavenge,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// Checks the file: at least one level, each needing more experience than the one before; no negative or infinite
    /// amount; every ARC the servers spawn; known interaction categories.
    /// </summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The rules.</returns>
    public static ExperienceRules Rules(ExperienceDocument document, Func<string, AresContentException> invalid)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(invalid);
        if (document.Levels is null || document.Levels.Count == 0 || document.Levels[0] <= 0 || document.Levels.Zip(document.Levels.Skip(1)).Any(pair => pair.Second <= pair.First))
        {
            throw invalid("levels needs at least one total, each positive and above the one before");
        }

        if (!ZeroOrMore(document.SurvivalPerSecond) || !ZeroOrMore(document.ExtractionBonus))
        {
            throw invalid("survivalPerSecond and extractionBonus must be finite and zero or more");
        }

        if (document.Raiders is not { } raiders || !ZeroOrMore(raiders.DamagePerPoint) || raiders.Knockdown < 0 || raiders.KnockdownAssist < 0 || !ZeroOrMore(raiders.RepeatKnockdownSeconds))
        {
            throw invalid("raiders needs finite values of zero or more");
        }

        if (document.Arcs is null)
        {
            throw invalid("arcs must be an object");
        }

        Dictionary<string, ArcExperience> arcs = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, ArcExperienceDocument? arc) in document.Arcs)
        {
            if (arc is null || !ZeroOrMore(arc.DamagePerPoint) || arc.Kill < 0 || arc.KillAssist < 0)
            {
                throw invalid($"arcs.{name} needs finite values of zero or more");
            }

            if (!arcs.TryAdd(name, new ArcExperience(arc.DamagePerPoint, arc.Kill, arc.KillAssist)))
            {
                throw invalid($"arcs lists {name} twice");
            }
        }

        if (Arcs.All.FirstOrDefault(arc => !arcs.ContainsKey(arc.Name)) is { } missing)
        {
            throw invalid($"arcs needs {missing.Name}");
        }

        if (document.Interactions is null)
        {
            throw invalid("interactions must be an object");
        }

        Dictionary<string, InteractionExperience> interactions = new(StringComparer.Ordinal);
        foreach ((string name, InteractionExperienceDocument? interaction) in document.Interactions)
        {
            if (interaction is null || interaction.Amount < 0)
            {
                throw invalid($"interactions.{name} needs an amount of zero or more");
            }

            if (!s_categories.TryGetValue(interaction.Category, out ExperienceCategory category))
            {
                throw invalid($"interactions.{name}.category must be one of: {string.Join(", ", s_categories.Keys.Order(StringComparer.Ordinal))}");
            }

            interactions.Add(name, new InteractionExperience(interaction.Amount, category, interaction.FirstOnly, interaction.Repeats));
        }

        return new ExperienceRules(new ExperienceLevels([.. document.Levels]), document.SurvivalPerSecond, document.ExtractionBonus,
            new RaiderExperience(raiders.DamagePerPoint, raiders.Knockdown, raiders.KnockdownAssist, raiders.RepeatKnockdownSeconds),
            arcs.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase), interactions.ToFrozenDictionary(StringComparer.Ordinal));
    }

    private static bool ZeroOrMore(double value) => value >= 0 && double.IsFinite(value);
}
