namespace Ares.Common.Game.Raids;

/// <summary>The operator's choices for the ARC Probes that land during raids and those that lie crashed (<c>arc-probes.json</c>).</summary>
/// <param name="Landings">Whether probes land.</param>
/// <param name="Noise">Whether ARCs hear a probe someone breaches.</param>
/// <param name="Waves">How the ARCs arrive that a probe calls for whoever breaches it.</param>
/// <param name="MinWaveDistance">How far from the probe they arrive at least, in centimetres.</param>
/// <param name="MaxWaveDistance">How far at most, in centimetres.</param>
public sealed record ArcProbeRules(bool Landings, bool Noise, ArcWaveRules Waves, double MinWaveDistance, double MaxWaveDistance);
