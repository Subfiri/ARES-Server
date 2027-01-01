using Ares.Common.Game.Content;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary><c>onboarding.json</c> in a content folder.</summary>
public sealed class OnboardingContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-onboarding-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_raider_on_the_roof_shoots_as_fast_as_their_gun()
    {
        Assert.Contains(AresContent.OnboardingFile, AresContent.FileNames);
        Assert.Equal(1, ShippedContent.Value.Onboarding.RaiderShotSeconds);
    }

    [Fact]
    public void An_operator_changes_how_fast_the_raider_shoots() => Assert.Equal(2.5, With("\"raiderShotSeconds\": 1", "\"raiderShotSeconds\": 2.5").Onboarding.RaiderShotSeconds);

    [Fact]
    public void An_operator_keeps_the_arcs_out_of_the_first_raid()
    {
        Assert.True(ShippedContent.Value.Onboarding.Waves.Enabled);
        Assert.False(With("\"enabled\": true", "\"enabled\": false").Onboarding.Waves.Enabled);
    }

    [Theory]
    [InlineData("\"raiderShotSeconds\": 1", "\"raiderShotSeconds\": 0", "raiderShotSeconds")]
    [InlineData("\"raiderShotSeconds\": 1", "\"raiderShotSeconds\": 61", "raiderShotSeconds")]
    [InlineData("\"raiderShotSeconds\": 1", "\"raiderShotSeconds\": 1, \"extra\": 1", "")]
    [InlineData("\"awareness\": 204", "\"awareness\": 256", "waves.awareness")]
    public void Values_out_of_range_are_refused(string find, string replacement, string message)
    {
        AresContentException error = Assert.Throws<AresContentException>(() => With(find, replacement));
        Assert.Contains(AresContent.OnboardingFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    // The shipped content with a change in the file.
    private AresContent With(string find, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.OnboardingFile);
        string text = File.ReadAllText(path);
        Assert.Contains(find, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(find, replacement, StringComparison.Ordinal));
        return AresContent.Load(_directory);
    }
}
