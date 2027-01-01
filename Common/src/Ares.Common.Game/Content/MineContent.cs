using System.Text.Json.Serialization;
using Ares.Common.Game.Players;

namespace Ares.Common.Game.Content;

/// <summary><c>mines.json</c> (see <see cref="MineRules"/>).</summary>
internal sealed record MineDocument(
    [property: JsonPropertyName("most")] int Most,
    [property: JsonPropertyName("cullDistance")] double CullDistance,
    [property: JsonPropertyName("jumpSlowing")] double JumpSlowing,
    [property: JsonPropertyName("pushesThroughWalls")] bool PushesThroughWalls,
    [property: JsonPropertyName("arcStunSeconds")] double ArcStunSeconds,
    [property: JsonPropertyName("coilArcStunSeconds")] double CoilArcStunSeconds,
    [property: JsonPropertyName("arcStunThrust")] double ArcStunThrust,
    [property: JsonPropertyName("gasThroughWalls")] bool GasThroughWalls);

/// <summary>Turns <c>mines.json</c> into the rules of the mines raiders put down, refusing values out of range.</summary>
internal static class MineContent
{
    /// <summary>Checks the file: at least one mine, a positive distance, a slowing and a stun that are not negative and a share for its thrust.</summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The rules.</returns>
    public static MineRules Rules(MineDocument document, Func<string, AresContentException> invalid)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(invalid);
        if (document.Most < 1)
        {
            throw invalid("most must be at least 1");
        }

        if (!(document.CullDistance > 0) || !double.IsFinite(document.CullDistance))
        {
            throw invalid("cullDistance must be a finite positive distance");
        }

        if (!(document.JumpSlowing >= 0) || !double.IsFinite(document.JumpSlowing))
        {
            throw invalid("jumpSlowing must be a finite number from 0 up");
        }

        if (!(document.ArcStunSeconds >= 0) || !double.IsFinite(document.ArcStunSeconds))
        {
            throw invalid("arcStunSeconds must be a finite number from 0 up");
        }

        if (!(document.CoilArcStunSeconds >= 0) || !double.IsFinite(document.CoilArcStunSeconds))
        {
            throw invalid("coilArcStunSeconds must be a finite number from 0 up");
        }

        return document.ArcStunThrust is >= 0 and <= 1
            ? new MineRules(document.Most, document.CullDistance, document.JumpSlowing, document.PushesThroughWalls,
                new ArcStunRules(document.ArcStunSeconds, document.CoilArcStunSeconds, document.ArcStunThrust), document.GasThroughWalls)
            : throw invalid("arcStunThrust must be a share from 0 to 1");
    }
}
