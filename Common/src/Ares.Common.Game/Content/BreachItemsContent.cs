using System.Globalization;
using System.Text.Json.Serialization;
using Ares.Common.Game.Loot;
using Ares.Structs.Game.Loot;

namespace Ares.Common.Game.Content;

/// <summary><c>breach-items.json</c>: the items breaches give raiders with the skill for it.</summary>
/// <param name="Draws">How many stacks a breach draws from its list.</param>
/// <param name="Placement"><c>ground</c> or <c>backpack</c>.</param>
internal sealed record BreachItemsDocument(
    [property: JsonPropertyName("draws")] LootCountDocument Draws,
    [property: JsonPropertyName("placement")] string Placement);

/// <summary>Turns <c>breach-items.json</c> into <see cref="BreachItemSettings"/>.</summary>
internal static class BreachItemsContent
{
    private const string Ground = "ground";
    private const string Backpack = "backpack";

    /// <summary>Checks the file.</summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The settings.</returns>
    public static BreachItemSettings Settings(BreachItemsDocument document, Func<string, AresContentException> invalid)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(invalid);
        if (document.Draws is null)
        {
            throw invalid(string.Create(CultureInfo.InvariantCulture, $"draws must have 0 <= min <= max <= {BreachItemSettings.MaxDraws}"));
        }

        LootRange draws = new(document.Draws.Min, document.Draws.Max);
        if (draws.Min < 0 || draws.Max < draws.Min || draws.Max > BreachItemSettings.MaxDraws)
        {
            throw invalid(string.Create(CultureInfo.InvariantCulture, $"draws must have 0 <= min <= max <= {BreachItemSettings.MaxDraws}"));
        }

        return new BreachItemSettings(draws, document.Placement switch
        {
            Ground => BreachItemPlacement.Ground,
            Backpack => BreachItemPlacement.Backpack,
            _ => throw invalid($"placement must be {Ground} or {Backpack}"),
        });
    }
}
