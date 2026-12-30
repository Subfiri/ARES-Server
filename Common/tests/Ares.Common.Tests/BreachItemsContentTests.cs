using Ares.Common.Game.Content;
using Ares.Common.Game.Loot;
using Ares.Common.Testing;
using Ares.Structs.Game.Loot;

namespace Ares.Common.Tests;

/// <summary><c>breach-items.json</c>: how many stacks a breach gives, and where they go.</summary>
public sealed class BreachItemsContentTests
{
    [Fact]
    public void The_shipped_file_drops_one_stack_on_the_ground()
    {
        Assert.Contains(AresContent.BreachItemsFile, AresContent.FileNames);
        Assert.Equal(new BreachItemSettings(new LootRange(1, 1), BreachItemPlacement.Ground), ShippedContent.Value.BreachItems);
    }

    [Theory]
    [InlineData(0, 10, "backpack", null)]
    [InlineData(-1, 1, "ground", "draws must have 0 <= min <= max <= 10")]
    [InlineData(2, 1, "ground", "draws must have 0 <= min <= max <= 10")]
    [InlineData(1, 11, "ground", "draws must have 0 <= min <= max <= 10")]
    [InlineData(1, 1, "Pocket", "placement must be ground or backpack")]
    public void Settings_out_of_range_are_refused(int min, int max, string placement, string? problem)
    {
        BreachItemsDocument document = new(new LootCountDocument(min, max), placement);
        if (problem is null)
        {
            Assert.Equal(new BreachItemSettings(new LootRange(min, max), BreachItemPlacement.Backpack), Settings());
        }
        else
        {
            Assert.Equal(problem, Assert.Throws<AresContentException>(Settings).Message);
        }

        return;

        BreachItemSettings Settings() => BreachItemsContent.Settings(document, message => new AresContentException(message));
    }

    [Fact]
    public void Null_document_invalid_callback_or_draws_are_refused()
    {
        Assert.Throws<ArgumentNullException>(() => BreachItemsContent.Settings(null!, message => new AresContentException(message)));
        Assert.Throws<ArgumentNullException>(() => BreachItemsContent.Settings(new BreachItemsDocument(new LootCountDocument(1, 1), "ground"), null!));
        Assert.Equal("draws must have 0 <= min <= max <= 10",
            Assert.Throws<AresContentException>(() => BreachItemsContent.Settings(new BreachItemsDocument(null!, "ground"), message => new AresContentException(message))).Message);
    }
}
