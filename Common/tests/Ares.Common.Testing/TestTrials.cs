using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.Trials;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Testing;

/// <summary>Small Trials: two seasons of two weeks, each with one Trial of three stars at 10, 20 and 30 points, and three ranks.</summary>
public static class TestTrials
{
    /// <summary>When the first week begins, in Unix seconds: a Monday.</summary>
    public const long Start = 1_792_368_000;

    /// <summary>The seconds of a week.</summary>
    public const long Week = 7 * 86400;

    /// <summary>The item the level gives that opens the Trials.</summary>
    public const long UnlockItem = 8_100_001;

    /// <summary>Id of the first week's Trial; those of the next weeks follow.</summary>
    public const int Trial = 8_100_010;

    /// <summary>Id of the first week; the next ones follow.</summary>
    public const long Window = 8_100_020;

    /// <summary>Id of the first season; the next one follows. Its lowest rank has ten times this id, and the others follow.</summary>
    public const long Season = 81;

    /// <summary>Replaces the Trials of a content folder.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="reward">The item every star gives.</param>
    /// <param name="level">The level that opens them.</param>
    /// <param name="enabled">Whether there are Trials.</param>
    /// <param name="change">Changes the Trials.</param>
    /// <param name="changeRank">Changes the ranks.</param>
    public static void Write(string directory, long reward, int level = 1, bool enabled = true, Func<Trial, Trial>? change = null, Func<TrialRank, TrialRank>? changeRank = null)
    {
        Trial[] trials = [.. Enumerable.Range(0, 4).Select(week => new Trial(Trial + week, Window + week, 1, QuestActionTypes.Damage, new Dictionary<string, string>(), 2,
            [new TrialStar(10, "star"), new TrialStar(20, "star"), new TrialStar(30, "star")])).Select(trial => change?.Invoke(trial) ?? trial)];
        TrialRank[] ranks = [.. Enumerable.Range(0, 2).SelectMany(season => Enumerable.Range(0, 3).Select(index => new TrialRank((10 * (Season + season)) + index, Season + season, index, "#ffffff", 1, 100,
            [new TrialShare(0.5, index == 2 ? 0 : 1), new TrialShare(0.5, index == 0 ? 0 : -1)], Rewards: index == 0 ? null : [new RewardItem(reward, 7)])))
            .Select(rank => changeRank?.Invoke(rank) ?? rank)];
        File.WriteAllText(Path.Combine(directory, AresContent.TrialsFile), JsonSerializer.Serialize(new
        {
            enabled,
            level,
            unlockItem = new ItemDescription(UnlockItem, "OnlineItem", 1, Stackable: false, Unique: true, [], []),
            idleSteps = 1,
            seasonSteps = 1,
            rewards = new Dictionary<string, TrialLot[]> { ["star"] = [new TrialLot(reward, 1)] },
            seasons = Enumerable.Range(0, 2).Select(season => new TrialSeason(Season + season, Start + (2 * season * Week), Start + (2 * (season + 1) * Week),
                [.. Enumerable.Range(2 * season, 2).Select(week => new TrialWindow(Window + week, Start + (week * Week), Start + ((week + 1) * Week) - 3600))])),
            ranks,
            trials,
        }));
        File.WriteAllText(Path.Combine(directory, AresContent.TrialTextsFile), JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["en"] = new
            {
                trials = trials.DistinctBy(trial => trial.Id).ToDictionary(trial => trial.Id, trial => new { description = $"Trial {trial.Id - Trial + 1}" }),
                ranks = ranks.ToDictionary(rank => rank.Id, rank => new { title = $"Rank {rank.Index + 1}" }),
            },
        }));
    }
}
