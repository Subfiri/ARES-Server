using System.Text.Json.Serialization;
using Ares.Common.Game.Players;
using Ares.Structs.Game.Physics;

namespace Ares.Common.Game.Content;

/// <summary><c>bull-rush.json</c> (see <see cref="BullRushRules"/>).</summary>
internal sealed record BullRushDocument(
    [property: JsonPropertyName("raider")] BullRushForceDocument? Raider,
    [property: JsonPropertyName("arc")] BullRushForceDocument? Arc);

/// <summary>The force class of an ordinary and of a weak rush.</summary>
internal sealed record BullRushForceDocument(
    [property: JsonPropertyName("full")] string? Full,
    [property: JsonPropertyName("weak")] string? Weak);

/// <summary>Turns <c>bull-rush.json</c> into the rush's rules, refusing force classes the game does not have.</summary>
internal static class BullRushContent
{
    /// <summary>Checks the file: a known force class for a full and a weak rush, for raiders and for ARCs.</summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The rules.</returns>
    public static BullRushRules Rules(BullRushDocument document, Func<string, AresContentException> invalid)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(invalid);
        return new BullRushRules(Force("raider", document.Raider), Force("arc", document.Arc));

        BullRushForce Force(string name, BullRushForceDocument? force) => new(Class($"{name}.full", force?.Full), Class($"{name}.weak", force?.Weak));

        ForceMagnitude Class(string name, string? value) =>
            ArcContent.ForceClass(value) ?? throw invalid($"{name}: {value ?? "nothing"} is not a force class ({ArcContent.ForceClassNames})");
    }
}
