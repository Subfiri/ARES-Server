using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;

namespace Ares.Common.Tests;

public sealed class RaidResultQuestTests
{
    private static readonly RaidResult s_result = new("a5b8d0b4-6e0a-4b32-9a40-0c6d4a0d3c11", 42, 0, RaidOutcomes.Lost, []);

    [Fact]
    public void Progress_on_several_goals_is_accepted() =>
        RaidResults.Validate(s_result with { Quests = [new QuestProgress(1, 11, 2), new QuestProgress(1, 12, 1), new QuestProgress(2, 21, 5)] });

    [Fact]
    public void Broken_progress_is_refused()
    {
        RaidResult[] broken =
        [
            s_result with { Quests = null! },
            s_result with { Quests = [null!] },
            s_result with { Quests = [new QuestProgress(1, 11, 0)] },
            s_result with { Quests = [new QuestProgress(1, 11, 1), new QuestProgress(1, 11, 2)] },
        ];
        Assert.All(broken, result => Assert.Throws<InvalidDataException>(() => RaidResults.Validate(result)));
    }
}
