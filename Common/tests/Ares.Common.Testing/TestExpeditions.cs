using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Expeditions;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Testing;

/// <summary>Made-up Expeditions for tests.</summary>
public static class TestExpeditions
{
    /// <summary>The item that opens the Expeditions.</summary>
    public const long UnlockItem = 4_000_090;

    /// <summary>A caravan: a project of the type Expedition whose last step is the departure.</summary>
    /// <param name="id">The project's id. Its phase, its steps and the goal of the last one get the ids after it.</param>
    /// <param name="challenge">The quest of the departure.</param>
    /// <param name="reward">What each part of the quest gives.</param>
    /// <param name="goal">The goal of the step before.</param>
    public static ProjectDescription Caravan(int id, int challenge, QuestRewardPackage reward, ProjectGoal goal) =>
        new(id, 1, ProjectTypes.Expedition, id, 4_000_000_000,
        [
            new ProjectPhase(id + 1,
            [
                TestProjects.Step(id + 2, TestQuests.Reward(), goal),
                TestProjects.Step(id + 3, TestQuests.Reward(), TestProjects.Quests(id + 4, challenge) with { RewardPackage = reward, MaxRewards = 5 }),
            ]),
        ], TestQuests.Reward());

    /// <summary>Replaces the Expeditions of a content folder: open to everybody, a skill point for every 100 coins up to three at once and four in all.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="coins">Asset id of the currency a departure takes; zero for none.</param>
    /// <param name="level">The level that opens them.</param>
    /// <param name="takes">Whether it takes what the official game is not known to take.</param>
    /// <param name="windows">The windows.</param>
    public static void Write(string directory, long coins = 0, int level = 1, bool takes = false, params IReadOnlyList<ExpeditionSeason> windows) =>
        File.WriteAllText(Path.Combine(directory, AresContent.ExpeditionsFile), JsonSerializer.Serialize(new
        {
            currencies = Array.Empty<string>(),
            level,
            unlockItem = new
            {
                gameAssetId = UnlockItem,
                itemType = "OnlineItem",
                maxAmount = 1,
                stackable = false,
                unique = true,
                tags = Array.Empty<string>(),
                groupIDs = Array.Empty<string>(),
                baseGameAssetId = UnlockItem,
                qualityLevel = 0,
            },
            windows,
            skillPoints = new ExpeditionSkillPoints(100, 3, 4),
            buffs = new ExpeditionBuff[] { new(1.5, 1.25, 1.1), new(2, 1.5, 1.2) },
            takes = new ExpeditionTakes(coins == 0 ? [] : [coins], takes, takes, takes),
        }));
}
