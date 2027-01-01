using System.Text.Json.Serialization;
using Ares.Common.Game.Players;

namespace Ares.Common.Game.Content;

/// <summary><c>downed-flare.json</c> (see <see cref="DownedFlareFlight"/>).</summary>
internal sealed record DownedFlareDocument(
    [property: JsonPropertyName("lifetimeSeconds")] double LifetimeSeconds,
    [property: JsonPropertyName("updatesPerSecond")] double UpdatesPerSecond,
    [property: JsonPropertyName("sampleSeconds")] double SampleSeconds,
    [property: JsonPropertyName("verticalSpeeds")] IReadOnlyList<double> VerticalSpeeds,
    [property: JsonPropertyName("sideSpeedShares")] IReadOnlyList<double> SideSpeedShares,
    [property: JsonPropertyName("peakSideSpeed")] DownedFlareRangeDocument PeakSideSpeed,
    [property: JsonPropertyName("fallSpeed")] double FallSpeed,
    [property: JsonPropertyName("cullDistance")] double? CullDistance);

/// <summary>A range a flare draws a value from.</summary>
internal sealed record DownedFlareRangeDocument(
    [property: JsonPropertyName("min")] double Min,
    [property: JsonPropertyName("max")] double Max);

/// <summary>Turns <c>downed-flare.json</c> into the flare's flight, refusing values out of range.</summary>
internal static class DownedFlareContent
{
    /// <summary>
    /// Checks the file: a positive lifetime, update rate and sample interval; at least two samples, as many vertical speeds
    /// as sideways shares, every speed finite, every share from 0 to 1; a peak sideways speed range from 0 up; a fall speed
    /// of zero or more; a cull distance that is null or positive.
    /// </summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The flight.</returns>
    public static DownedFlareFlight Flight(DownedFlareDocument document, Func<string, AresContentException> invalid)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(invalid);
        if (!Positive(document.LifetimeSeconds) || !Positive(document.UpdatesPerSecond) || !Positive(document.SampleSeconds))
        {
            throw invalid("lifetimeSeconds, updatesPerSecond and sampleSeconds must be finite and positive");
        }

        if (document.VerticalSpeeds is not { Count: >= 2 } vertical || document.SideSpeedShares is not { } side || side.Count != vertical.Count)
        {
            throw invalid("verticalSpeeds needs at least two samples and sideSpeedShares as many");
        }

        if (!vertical.All(double.IsFinite) || !side.All(share => share is >= 0 and <= 1))
        {
            throw invalid("verticalSpeeds must be finite and sideSpeedShares from 0 to 1");
        }

        DownedFlareRangeDocument peak = document.PeakSideSpeed ?? throw invalid("needs peakSideSpeed");
        if (!ZeroOrMore(peak.Min) || !ZeroOrMore(peak.Max) || peak.Min > peak.Max || !ZeroOrMore(document.FallSpeed))
        {
            throw invalid("peakSideSpeed needs a min and max of zero or more, min at most max, and fallSpeed must be zero or more");
        }

        if (document.CullDistance is { } cull && !Positive(cull))
        {
            throw invalid("cullDistance must be null (always relevant) or a finite positive distance");
        }

        return new DownedFlareFlight(document.LifetimeSeconds, document.UpdatesPerSecond, document.SampleSeconds, [.. vertical], [.. side], peak.Min, peak.Max,
            document.FallSpeed)
        {
            CullDistance = document.CullDistance,
        };
    }

    private static bool Positive(double value) => value > 0 && double.IsFinite(value);

    private static bool ZeroOrMore(double value) => value >= 0 && double.IsFinite(value);
}
