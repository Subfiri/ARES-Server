using System.Text.Json.Serialization;
using Ares.Common.Game.Players;

namespace Ares.Common.Game.Content;

/// <summary><c>thrown-missiles.json</c> (see <see cref="ThrownMissileRules"/>).</summary>
internal sealed record ThrownMissileDocument(
    [property: JsonPropertyName("lifetimeSeconds")] double LifetimeSeconds,
    [property: JsonPropertyName("seekerAimsAfterSeconds")] double SeekerAimsAfterSeconds,
    [property: JsonPropertyName("wolfpackSpeed")] double WolfpackSpeed);

/// <summary>Turns <c>thrown-missiles.json</c> into the rules of the missiles throwables send.</summary>
internal static class ThrownMissileContent
{
    private const double MostSpeed = 20000;

    /// <summary>Checks the file: a missile lives for a while and flies, and no wait is negative.</summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The rules.</returns>
    public static ThrownMissileRules Rules(ThrownMissileDocument document, Func<string, AresContentException> invalid)
    {
        if (document.LifetimeSeconds is not (> 0 and <= 300))
        {
            throw invalid("lifetimeSeconds must be more than 0 and at most 300");
        }

        if (document.SeekerAimsAfterSeconds is not (>= 0 and <= 300))
        {
            throw invalid("seekerAimsAfterSeconds must be from 0 to 300");
        }

        return document.WolfpackSpeed is > 0 and <= MostSpeed
            ? new ThrownMissileRules(document.LifetimeSeconds, document.SeekerAimsAfterSeconds, document.WolfpackSpeed)
            : throw invalid("wolfpackSpeed must be more than 0 and at most 20000");
    }
}
