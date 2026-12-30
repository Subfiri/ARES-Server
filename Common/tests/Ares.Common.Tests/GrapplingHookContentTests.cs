using Ares.Common.Game.Content;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary><c>grappling-hook.json</c> in a content folder.</summary>
public sealed class GrapplingHookContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-grappling-hook-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_hook_that_held_on_costs_a_small_share_of_the_items_durability()
    {
        Assert.Contains(AresContent.GrapplingHookFile, AresContent.FileNames);
        Assert.Equal(0.02, ShippedContent.Value.GrapplingHook.DurabilityPerHook);
    }

    [Theory]
    [InlineData("{ \"durabilityPerHook\": -0.1 }", "durabilityPerHook must be from 0 to 1")]
    [InlineData("{ \"durabilityPerHook\": 1.1 }", "durabilityPerHook must be from 0 to 1")]
    [InlineData("{ }", "durabilityPerHook")]
    public void A_wear_that_is_no_share_is_refused(string text, string message)
    {
        ShippedContent.CopyTo(_directory);
        File.WriteAllText(Path.Combine(_directory, AresContent.GrapplingHookFile), text);

        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.GrapplingHookFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Null_document_or_invalid_callback_is_refused()
    {
        GrapplingHookDocument valid = new(0.02);
        Assert.Throws<ArgumentNullException>(() => GrapplingHookContent.Rules(null!, message => new AresContentException(message)));
        Assert.Throws<ArgumentNullException>(() => GrapplingHookContent.Rules(valid, null!));
    }
}
