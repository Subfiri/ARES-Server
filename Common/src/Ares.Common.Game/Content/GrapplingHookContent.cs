using System.Text.Json.Serialization;
using Ares.Common.Game.Players;

namespace Ares.Common.Game.Content;

/// <summary><c>grappling-hook.json</c> (see <see cref="GrapplingHookRules"/>).</summary>
internal sealed record GrapplingHookDocument(
    [property: JsonPropertyName("durabilityPerHook")] double DurabilityPerHook);

/// <summary>Turns <c>grappling-hook.json</c> into the item's rules.</summary>
internal static class GrapplingHookContent
{
    /// <summary>Checks the file: the wear is a fraction of the item's durability.</summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The rules.</returns>
    public static GrapplingHookRules Rules(GrapplingHookDocument document, Func<string, AresContentException> invalid)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(invalid);
        return document.DurabilityPerHook is >= 0 and <= 1
            ? new GrapplingHookRules(document.DurabilityPerHook)
            : throw invalid("durabilityPerHook must be from 0 to 1");
    }
}
