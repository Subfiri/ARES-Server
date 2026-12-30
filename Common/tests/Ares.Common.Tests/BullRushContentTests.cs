using Ares.Common.Game.Content;
using Ares.Common.Game.Players;
using Ares.Common.Testing;
using Ares.Structs.Game.Physics;

namespace Ares.Common.Tests;

/// <summary><c>bull-rush.json</c> in a content folder.</summary>
public sealed class BullRushContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-bull-rush-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_weak_rush_pushes_less_than_a_full_one()
    {
        Assert.Contains(AresContent.BullRushFile, AresContent.FileNames);
        BullRushRules rules = ShippedContent.Value.BullRush;
        Assert.All([rules.Raider, rules.Arc], force => Assert.Equal((ForceMagnitude.Medium, ForceMagnitude.Small), (force.Of(weak: false), force.Of(weak: true))));
    }

    [Theory]
    [InlineData("\"weak\": \"small\"", "\"weak\": \"tiny\"", "raider.weak: tiny is not a force class")]
    [InlineData("\"full\": \"medium\",", "", "")]
    [InlineData("\"arc\"", "\"arcs\"", "")]
    public void An_unknown_or_missing_force_is_refused(string find, string replacement, string message)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.BullRushFile);
        string text = File.ReadAllText(path);
        int at = text.IndexOf(find, StringComparison.Ordinal);
        Assert.True(at >= 0);
        File.WriteAllText(path, string.Concat(text.AsSpan(0, at), replacement, text.AsSpan(at + find.Length)));

        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.BullRushFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Null_document_or_invalid_callback_is_refused()
    {
        BullRushDocument valid = new(new BullRushForceDocument("medium", "small"), new BullRushForceDocument("medium", "small"));
        Assert.Throws<ArgumentNullException>(() => BullRushContent.Rules(null!, message => new AresContentException(message)));
        Assert.Throws<ArgumentNullException>(() => BullRushContent.Rules(valid, null!));
    }
}
