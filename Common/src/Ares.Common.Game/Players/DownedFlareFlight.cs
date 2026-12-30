namespace Ares.Common.Game.Players;

/// <summary>
/// How a downed raider's flare flies, loaded from <c>downed-flare.json</c>: the flight runs on the server only, so the game
/// files do not hold it. The flare climbs at the sampled vertical speeds and drifts sideways (in a random direction) at
/// the sampled shares of a random peak sideways speed; speeds change linearly between samples. After the last sample it
/// falls straight down at <see cref="FallSpeed"/> until its lifetime ends.
/// </summary>
/// <param name="LifetimeSeconds">Seconds from the flare's launch to its destruction.</param>
/// <param name="UpdatesPerSecond">How often clients get the flare's movement.</param>
/// <param name="SampleSeconds">Seconds between two samples; the first sample is at the launch.</param>
/// <param name="VerticalSpeeds">Vertical speed at each sample, in centimetres per second, positive up.</param>
/// <param name="SideSpeedShares">Sideways speed at each sample, as a share of the flare's peak sideways speed (0 to 1).</param>
/// <param name="MinPeakSideSpeed">Least peak sideways speed a flare draws, in centimetres per second.</param>
/// <param name="MaxPeakSideSpeed">Greatest peak sideways speed a flare draws, in centimetres per second.</param>
/// <param name="FallSpeed">Speed of the fall after the last sample, in centimetres per second.</param>
public sealed record DownedFlareFlight(
    double LifetimeSeconds,
    double UpdatesPerSecond,
    double SampleSeconds,
    IReadOnlyList<double> VerticalSpeeds,
    IReadOnlyList<double> SideSpeedShares,
    double MinPeakSideSpeed,
    double MaxPeakSideSpeed,
    double FallSpeed)
{
    /// <summary>
    /// Distance within which a launcher or flare is relevant to a player, in centimetres; null (the default) makes both
    /// relevant to every player of the raid, wherever they are. The flare classes' own net cull distance is 173205 cm.
    /// </summary>
    public double? CullDistance { get; init; }

    /// <summary>Seconds from the launch to the last sample: the end of the sampled flight.</summary>
    public double SampledSeconds => (VerticalSpeeds.Count - 1) * SampleSeconds;

    /// <summary>Highest point of the flight above its launch point, in centimetres.</summary>
    public double Apex
    {
        get
        {
            double best = 0;
            for (int sample = 1; sample < VerticalSpeeds.Count; sample++)
            {
                best = Math.Max(best, Height(sample * SampleSeconds));
            }

            // A climb that ends between two samples peaks where its speed crosses zero.
            for (int sample = 1; sample < VerticalSpeeds.Count; sample++)
            {
                if (VerticalSpeeds[sample - 1] <= 0 || VerticalSpeeds[sample] >= 0)
                {
                    continue;
                }

                double share = VerticalSpeeds[sample - 1] / (VerticalSpeeds[sample - 1] - VerticalSpeeds[sample]);
                best = Math.Max(best, Height((sample - 1 + share) * SampleSeconds));
            }

            return best;
        }
    }

    /// <summary>Height above the launch point at a time of the flight, in centimetres.</summary>
    /// <param name="seconds">Seconds since the launch.</param>
    /// <returns>The height.</returns>
    public double Height(double seconds) => Integral(VerticalSpeeds, seconds) - (Math.Max(0, seconds - SampledSeconds) * FallSpeed);

    /// <summary>Vertical speed at a time of the flight, in centimetres per second, positive up.</summary>
    /// <param name="seconds">Seconds since the launch.</param>
    /// <returns>The speed.</returns>
    public double VerticalSpeed(double seconds) => seconds >= SampledSeconds ? -FallSpeed : Sample(VerticalSpeeds, seconds);

    /// <summary>Sideways distance covered at a time of the flight, for a peak sideways speed of 1 (multiply by the flare's peak).</summary>
    /// <param name="seconds">Seconds since the launch.</param>
    /// <returns>The distance per unit of peak sideways speed.</returns>
    public double SideDistanceShare(double seconds) => Integral(SideSpeedShares, seconds);

    /// <summary>Sideways speed at a time of the flight, as a share of the flare's peak sideways speed.</summary>
    /// <param name="seconds">Seconds since the launch.</param>
    /// <returns>The share.</returns>
    public double SideSpeedShare(double seconds) => seconds >= SampledSeconds ? 0 : Sample(SideSpeedShares, seconds);

    /// <summary>The first time the flight reaches a height above its launch point.</summary>
    /// <param name="height">Height in centimetres.</param>
    /// <returns>Seconds since the launch, or null when the flight never gets that high.</returns>
    public double? TimeAtHeight(double height)
    {
        if (double.IsNaN(height))
        {
            return null;
        }

        if (height <= 0)
        {
            return 0;
        }

        for (int sample = 1; sample < VerticalSpeeds.Count; sample++)
        {
            double start = (sample - 1) * SampleSeconds;
            double end = sample * SampleSeconds;
            // A climb that turns into a fall peaks between samples, so check the segment's peak rather than only its end.
            double high = VerticalSpeeds[sample - 1] > 0 && VerticalSpeeds[sample] < 0
                ? (sample - 1 + (VerticalSpeeds[sample - 1] / (VerticalSpeeds[sample - 1] - VerticalSpeeds[sample]))) * SampleSeconds
                : end;
            if (Height(high) < height)
            {
                continue;
            }

            // Bisect the rising part of the segment up to its peak.
            double low = start;
            for (int step = 0; step < 40; step++)
            {
                double middle = (low + high) / 2;
                (low, high) = Height(middle) < height ? (middle, high) : (low, middle);
            }

            return high;
        }

        return null;
    }

    // A sampled value at a time: linear between samples, the first before them and the last after them.
    private double Sample(IReadOnlyList<double> samples, double seconds)
    {
        double position = Math.Clamp(seconds / SampleSeconds, 0, samples.Count - 1);
        int index = Math.Min((int)position, samples.Count - 2);
        double share = position - index;
        return samples[index] + ((samples[index + 1] - samples[index]) * share);
    }

    // The integral of the sampled (piecewise linear) values from the launch to a time, up to the last sample.
    private double Integral(IReadOnlyList<double> samples, double seconds)
    {
        double end = Math.Clamp(seconds, 0, SampledSeconds);
        double total = 0;
        for (int index = 0; index < samples.Count - 1 && index * SampleSeconds < end; index++)
        {
            double start = index * SampleSeconds;
            double stop = Math.Min(end, start + SampleSeconds);
            total += (samples[index] + Sample(samples, stop)) / 2 * (stop - start);
        }

        return total;
    }
}
