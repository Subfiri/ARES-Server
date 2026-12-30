using Ares.Common.Game.Content;
using Ares.Common.Game.Raids;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary><c>flash-freezes.json</c> in a content folder.</summary>
public sealed class FlashFreezeContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-flash-freezes-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_rules_bring_them()
    {
        Assert.Contains(AresContent.FlashFreezesFile, AresContent.FileNames);
        Assert.Equal(new FlashFreezeRules(Enabled: true, WarningSeconds: 10), ShippedContent.Value.FlashFreezes);
    }

    [Fact]
    public void An_operator_turns_them_off() => Assert.False(With("\"enabled\": true", "\"enabled\": false").FlashFreezes.Enabled);

    [Theory]
    [InlineData("\"warningSeconds\": 10", "\"warningSeconds\": -1", "warningSeconds")]
    [InlineData("\"warningSeconds\": 10", "\"warningSeconds\": 121", "warningSeconds")]
    [InlineData("\"enabled\": true", "\"enabled\": true, \"extra\": 1", "")]
    public void Values_out_of_range_are_refused(string find, string replacement, string message)
    {
        AresContentException error = Assert.Throws<AresContentException>(() => With(find, replacement));
        Assert.Contains(AresContent.FlashFreezesFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Null_document_or_invalid_callback_is_refused()
    {
        FlashFreezeDocument valid = new(true, 10);
        Assert.Throws<ArgumentNullException>(() => FlashFreezeContent.Rules(null!, message => new AresContentException(message)));
        Assert.Throws<ArgumentNullException>(() => FlashFreezeContent.Rules(valid, null!));
    }

    // The shipped content with a change in the file.
    private AresContent With(string find, string replacement)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.FlashFreezesFile);
        string text = File.ReadAllText(path);
        Assert.Contains(find, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(find, replacement, StringComparison.Ordinal));
        return AresContent.Load(_directory);
    }
}
