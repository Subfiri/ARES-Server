using System.Text.Json.Serialization;
using Ares.Common.Game.Raids;

namespace Ares.Common.Game.Content;

/// <summary><c>onboarding.json</c> (see <see cref="OnboardingRules"/>).</summary>
internal sealed record OnboardingDocument(
    [property: JsonPropertyName("raiderShotSeconds")] double RaiderShotSeconds,
    [property: JsonPropertyName("waves")] ArcWavesDocument Waves);

/// <summary>Turns <c>onboarding.json</c> into the raid's rules, refusing values out of range.</summary>
internal static class OnboardingContent
{
    // The shortest and the longest time between two shots, in seconds.
    private const double ShortestShot = 0.1;
    private const double LongestShot = 60;

    /// <summary>Checks the file.</summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The rules.</returns>
    public static OnboardingRules Rules(OnboardingDocument document, Func<string, AresContentException> invalid) =>
        document.RaiderShotSeconds is >= ShortestShot and <= LongestShot
            ? new OnboardingRules(document.RaiderShotSeconds, ArcWaveContent.Rules(document.Waves, invalid))
            : throw invalid(FormattableString.Invariant($"raiderShotSeconds must be from {ShortestShot} to {LongestShot}"));
}
