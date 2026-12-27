using System.Text.Json.Serialization;
using Ares.Common.Game.Raids;

namespace Ares.Common.Game.Content;

/// <summary><c>arc-probes.json</c> (see <see cref="ArcProbeRules"/>).</summary>
internal sealed record ArcProbeDocument(
    [property: JsonPropertyName("landings")] bool Landings,
    [property: JsonPropertyName("noise")] bool Noise,
    [property: JsonPropertyName("waves")] ArcWavesDocument Waves,
    [property: JsonPropertyName("waveDistance")] ProbeWaveDistanceDocument WaveDistance);

/// <summary>How far from a probe the ARCs it calls arrive, in centimetres.</summary>
internal sealed record ProbeWaveDistanceDocument([property: JsonPropertyName("min")] double Min, [property: JsonPropertyName("max")] double Max);

/// <summary>Turns <c>arc-probes.json</c> into the raid's rules, refusing values out of range.</summary>
internal static class ArcProbeContent
{
    /// <summary>Checks the file.</summary>
    /// <param name="document">The file.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The rules.</returns>
    public static ArcProbeRules Rules(ArcProbeDocument document, Func<string, AresContentException> invalid) =>
        document.WaveDistance is { Min: >= 0 } distance && double.IsFinite(distance.Max) && distance.Max >= distance.Min
            ? new ArcProbeRules(document.Landings, document.Noise, ArcWaveContent.Rules(document.Waves, invalid), distance.Min, distance.Max)
            : throw invalid("waveDistance must be zero or more, with max at least min");
}
