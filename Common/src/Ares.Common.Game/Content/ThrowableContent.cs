using System.Text.Json.Serialization;
using Ares.Common.Game.Players;

namespace Ares.Common.Game.Content;

/// <summary><c>throwables.json</c> (see <see cref="ThrowableRules"/>).</summary>
internal sealed record ThrowableDocument(
    [property: JsonPropertyName("maxLive")] int MaxLive,
    [property: JsonPropertyName("radius")] double Radius,
    [property: JsonPropertyName("bounciness")] double Bounciness,
    [property: JsonPropertyName("friction")] double Friction);

/// <summary>Turns <c>throwables.json</c> into the rules of throwables, refusing values out of range.</summary>
internal static class ThrowableContent
{
    /// <summary>Checks the file: at least one live throwable, a positive radius, a bounciness share, and non-negative friction.</summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The rules.</returns>
    public static ThrowableRules Rules(ThrowableDocument document, Func<string, AresContentException> invalid)
    {
        if (document.MaxLive < 1)
        {
            throw invalid("maxLive must be at least 1");
        }

        if (!(document.Radius > 0) || !double.IsFinite(document.Radius))
        {
            throw invalid("radius must be a finite positive distance");
        }

        if (document.Bounciness is not (>= 0 and <= 1))
        {
            throw invalid("bounciness must be a share from 0 to 1");
        }

        return document.Friction >= 0 && double.IsFinite(document.Friction)
            ? new ThrowableRules(document.MaxLive, document.Radius, document.Bounciness, document.Friction)
            : throw invalid("friction must be a finite number from 0 up");
    }
}
