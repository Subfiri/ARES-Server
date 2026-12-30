using System.Text.Json.Serialization;
using Ares.Common.Game.Raids;

namespace Ares.Common.Game.Content;

/// <summary><c>flash-freezes.json</c> (see <see cref="FlashFreezeRules"/>).</summary>
internal sealed record FlashFreezeDocument(
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("warningSeconds")] double WarningSeconds);

/// <summary>Turns <c>flash-freezes.json</c> into the raid's rules, refusing values out of range.</summary>
internal static class FlashFreezeContent
{
    // The longest warning, in seconds: about as long as the first flash freeze takes to come.
    private const int LongestWarning = 120;

    /// <summary>Checks the file.</summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The rules.</returns>
    public static FlashFreezeRules Rules(FlashFreezeDocument document, Func<string, AresContentException> invalid)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(invalid);
        return document.WarningSeconds is >= 0 and <= LongestWarning
            ? new FlashFreezeRules(document.Enabled, document.WarningSeconds)
            : throw invalid($"warningSeconds must be from 0 to {LongestWarning}");
    }
}
