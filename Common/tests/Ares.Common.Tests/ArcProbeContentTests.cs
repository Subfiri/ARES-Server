using Ares.Common.Game.Content;
using Ares.Common.Game.Raids;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary><c>arc-probes.json</c> in a content folder.</summary>
public sealed class ArcProbeContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-arc-probes-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_rules_land_probes_that_call_ARCs()
    {
        Assert.Contains(AresContent.ArcProbesFile, AresContent.FileNames);
        Assert.Equal(new ArcProbeRules(Landings: true, Noise: true,
                new ArcWaveRules(Enabled: true, MinDelaySeconds: 4, MaxDelaySeconds: 6, Spacing: 200, Height: 300, Awareness: 204, RoamRadius: 2500), MinWaveDistance: 300, MaxWaveDistance: 800),
            ShippedContent.Value.ArcProbes);
    }

    [Fact]
    public void An_operator_turns_each_part_off()
    {
        Assert.False(With("\"landings\": true", "\"landings\": false").ArcProbes.Landings);
        Assert.False(With("\"noise\": true", "\"noise\": false").ArcProbes.Noise);
        Assert.False(With("\"enabled\": true", "\"enabled\": false").ArcProbes.Waves.Enabled);
    }

    [Theory]
    [InlineData("\"min\": 4", "\"min\": -1", "waves.delaySeconds")]
    [InlineData("\"spacing\": 200", "\"spacing\": 0", "waves.spacing")]
    [InlineData("\"min\": 300", "\"min\": -1", "waveDistance")]
    [InlineData("\"max\": 800", "\"max\": 200", "waveDistance")]
    [InlineData("\"enabled\": true", "\"enabled\": true, \"extra\": 1", "")]
    public void Values_out_of_range_are_refused(string find, string replacement, string message)
    {
        AresContentException error = Assert.Throws<AresContentException>(() => With(find, replacement));
        Assert.Contains(AresContent.ArcProbesFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    // The shipped content with a change in the file.
    private AresContent With(string find, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ArcProbesFile);
        string text = File.ReadAllText(path);
        Assert.Contains(find, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(find, replacement, StringComparison.Ordinal));
        return AresContent.Load(_directory);
    }
}
