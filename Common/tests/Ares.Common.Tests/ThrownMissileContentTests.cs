using Ares.Common.Game.Content;
using Ares.Common.Game.Players;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary><c>thrown-missiles.json</c> in a content folder.</summary>
public sealed class ThrownMissileContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-thrown-missiles-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_missile_is_gone_after_half_a_minute_and_a_seekers_knows_its_target_at_once()
    {
        Assert.Contains(AresContent.ThrownMissilesFile, AresContent.FileNames);
        Assert.Equal(new ThrownMissileRules(Lifetime: 30, SeekerAimsAfter: 0, WolfpackSpeed: 1000), ShippedContent.Value.ThrownMissiles);
    }

    [Theory]
    [InlineData("{ \"lifetimeSeconds\": 0, \"seekerAimsAfterSeconds\": 0, \"wolfpackSpeed\": 1000 }", "lifetimeSeconds must be more than 0")]
    [InlineData("{ \"lifetimeSeconds\": 30, \"seekerAimsAfterSeconds\": -1, \"wolfpackSpeed\": 1000 }", "seekerAimsAfterSeconds must be from 0")]
    [InlineData("{ \"lifetimeSeconds\": 30, \"seekerAimsAfterSeconds\": 0, \"wolfpackSpeed\": 0 }", "wolfpackSpeed must be more than 0")]
    [InlineData("{ }", "lifetimeSeconds")]
    public void Values_that_make_no_sense_are_refused(string text, string message)
    {
        ShippedContent.CopyTo(_directory);
        File.WriteAllText(Path.Combine(_directory, AresContent.ThrownMissilesFile), text);

        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.ThrownMissilesFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }
}
