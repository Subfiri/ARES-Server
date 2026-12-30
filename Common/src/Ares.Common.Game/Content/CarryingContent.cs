using System.Collections.Frozen;
using System.Text.Json.Serialization;
using Ares.Common.Game.Players;
using Ares.Common.GameData;

namespace Ares.Common.Game.Content;

/// <summary><c>carrying.json</c> (see <see cref="CarryingRules"/>).</summary>
internal sealed record CarryingDocument(
    [property: JsonPropertyName("lettingGoSeconds")] double LettingGoSeconds,
    [property: JsonPropertyName("cullDistance")] double CullDistance,
    [property: JsonPropertyName("leftOut")] IReadOnlyList<string> LeftOut,
    [property: JsonPropertyName("depotsRefill")] bool DepotsRefill = true);

/// <summary>Turns <c>carrying.json</c> into the rules of carried objects, refusing values out of range.</summary>
internal static class CarryingContent
{
    // A client takes an object out of the hands at least 0.08 s after it is told, and 0.8 s later puts it back into them unless
    // the server says by then that nobody carries it.
    private const double MostLettingGoSeconds = 0.8;

    /// <summary>Checks the file: a time from 0 to 0.8 seconds, a positive distance, and names that are not empty.</summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The rules.</returns>
    public static CarryingRules Rules(CarryingDocument document, Func<string, AresContentException> invalid)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(invalid);
        if (document.LettingGoSeconds is not (>= 0 and <= MostLettingGoSeconds))
        {
            throw invalid("lettingGoSeconds must be from 0 to 0.8");
        }

        if (!(document.CullDistance > 0) || !double.IsFinite(document.CullDistance))
        {
            throw invalid("cullDistance must be a finite positive distance");
        }

        return document.LeftOut is { } names && !names.Any(string.IsNullOrWhiteSpace)
            ? new CarryingRules(document.LettingGoSeconds, document.CullDistance, names.ToFrozenSet(StringComparer.OrdinalIgnoreCase), document.DepotsRefill)
            : throw invalid("leftOut needs a list of names, which may be empty");
    }

    /// <summary>Checks that the game has every object the rules leave out: a misspelt name would leave out none.</summary>
    /// <param name="rules">The rules.</param>
    /// <param name="data">The game data: the classes of objects raiders carry.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    public static void Check(CarryingRules rules, GameDataSet data, Func<string, AresContentException> invalid)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(invalid);
        string[] names = [.. data.Carryables.Select(carryable => CarryingRules.NameOf(carryable.Class))];
        if (rules.LeftOut.Except(names, StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).FirstOrDefault() is { } unknown)
        {
            throw invalid($"leftOut names {unknown}, but the game data has no such carried object");
        }
    }
}
