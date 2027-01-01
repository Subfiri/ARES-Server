using System.Collections.ObjectModel;
using Ares.Common.Game.Content;
using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Trials;

/// <summary>The Trials (<see cref="AresContent.TrialsFile"/>): what there is to do each week, the ranks and the seasons.</summary>
public sealed class TrialContent
{
    /// <summary>The most a raid can count of a Trial: the client gets it as a number of 16 bits.</summary>
    public const int Most = ushort.MaxValue;

    private const double Tolerance = 0.001;

    private readonly Dictionary<int, Trial> _byId;

    internal TrialContent(TrialsDocument file, Func<string, AresContentException> invalid)
    {
        (Enabled, Level, UnlockItem, IdleSteps, SeasonSteps, Rewards, Seasons, Ranks, All) =
            (file.Enabled, file.Level, file.UnlockItem, file.IdleSteps, file.SeasonSteps, file.Rewards, file.Seasons, file.Ranks, file.Trials);
        CheckOnce("Trial", All.Select(trial => (long)trial.Id));
        CheckOnce("rank", Ranks.Select(rank => rank.Id));
        CheckOnce("season", Seasons.Select(season => season.Id));
        CheckOnce("window", Seasons.SelectMany(season => season.Windows).Select(window => window.Id));
        if (Level < 1 || IdleSteps < 0 || SeasonSteps < 0)
        {
            throw invalid("needs a level from 1, and idleSteps and seasonSteps from 0");
        }

        CheckSeasons(invalid);
        if (Rewards.FirstOrDefault(reward => reward.Value.Count == 0 || reward.Value.Any(lot => lot.Amount < 1 || lot.Weight <= 0)) is { Key: { } empty })
        {
            throw invalid($"reward {empty} needs items, each with an amount from 1 and a weight above 0");
        }

        HashSet<long> windows = [.. Seasons.SelectMany(season => season.Windows).Select(window => window.Id)];
        foreach (Trial trial in All)
        {
            if (!windows.Contains(trial.WindowId) || trial.Multiplier <= 0 || trial.Stars.Count == 0 || trial.Stars.Any(star => star.Points < 1 || !Rewards.ContainsKey(star.Reward))
                || trial.Stars.Zip(trial.Stars.Skip(1)).Any(stars => stars.Second.Points <= stars.First.Points))
            {
                throw invalid($"Trial {trial.Id} needs a window that is there, a multiplier above 0, and stars that each take more points than the one before and name a reward");
            }
        }

        if (windows.Except(All.Select(trial => trial.WindowId)).Cast<long?>().FirstOrDefault() is { } idle)
        {
            throw invalid($"window {idle} has no Trial");
        }

        _byId = All.ToDictionary(trial => trial.Id);
        Goals = [.. All.Select(trial => Goal(trial, problem => invalid($"Trial {trial.Id} {problem}")))];
        return;

        void CheckOnce(string what, IEnumerable<long> ids)
        {
            if (ids.GroupBy(id => id).FirstOrDefault(id => id.Key == 0 || id.Count() > 1) is { } twice)
            {
                throw invalid($"defines {what} {twice.Key} twice, or it is 0");
            }
        }
    }

    /// <summary>Whether there are Trials.</summary>
    public bool Enabled { get; }

    /// <summary>The player level that opens them.</summary>
    public int Level { get; }

    /// <summary>The item that level gives, by which the game opens them.</summary>
    public ItemDescription UnlockItem { get; }

    /// <summary>How many ranks a week without points costs.</summary>
    public int IdleSteps { get; }

    /// <summary>How many ranks lower a player begins the next season.</summary>
    public int SeasonSteps { get; }

    /// <summary>What stars draw their reward from, by name.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<TrialLot>> Rewards { get; }

    /// <summary>The seasons.</summary>
    public IReadOnlyList<TrialSeason> Seasons { get; }

    /// <summary>The ranks of every season.</summary>
    public IReadOnlyList<TrialRank> Ranks { get; }

    /// <summary>The Trials of every week.</summary>
    public IReadOnlyList<Trial> All { get; }

    /// <summary>Every Trial as raids count it: a hidden quest with one goal, whose id is the Trial's too, that asks for the most there is.</summary>
    public IReadOnlyList<QuestDefinition> Goals { get; }

    /// <summary>The Trial with an id, or null.</summary>
    public Trial? Find(int id) => _byId.GetValueOrDefault(id);

    private static QuestDefinition Goal(Trial trial, Func<string, AresContentException> invalid)
    {
        QuestAction action = QuestContent.Action(trial.Id, new QuestObjectiveAction(trial.Type, Most, trial.MapIds ?? [],
            [.. trial.Parameters.Select(parameter => new QuestObjectiveParameter(parameter.Key, parameter.Value))]), invalid);
        if (action.CountsOwnedItems)
        {
            throw invalid($"asks for {trial.Type}, which raids don't count");
        }

        QuestGoal goal = new(trial.Id, QuestGoalKind.Atomic, action, [], 0, InOneRaid: false, Hidden: true, Optional: false) { MapCondition = trial.MapCondition };
        return new QuestDefinition(new QuestDescription(trial.Id, 0, trial.Id, [], [], new QuestRewardPackage([]), new QuestRewardPackage([])) { Hidden = true },
            goal, new ReadOnlyDictionary<int, QuestGoal>(new Dictionary<int, QuestGoal> { [trial.Id] = goal }));
    }

    private void CheckSeasons(Func<string, AresContentException> invalid)
    {
        long last = long.MinValue;
        foreach (TrialSeason season in Seasons)
        {
            if (season.StartAt < last || season.StartAt >= season.EndAt || season.Windows.Count == 0
                || season.Windows.Any(window => window.StartAt >= window.EndAt || window.StartAt < season.StartAt || window.EndAt > season.EndAt)
                || season.Windows.Zip(season.Windows.Skip(1)).Any(windows => windows.Second.StartAt < windows.First.EndAt))
            {
                throw invalid($"season {season.Id} must start after the one before it, end later, and have windows within it, one after the other");
            }

            last = season.EndAt;
            TrialRank[] ranks = [.. Ranks.Where(rank => rank.SeasonId == season.Id).OrderBy(rank => rank.Index)];
            if (ranks.Length == 0 || ranks.Index().Any(rank => rank.Index != rank.Item.Index))
            {
                throw invalid($"season {season.Id} needs ranks with the indexes from 0, each once");
            }
        }

        if (Seasons.Count == 0)
        {
            throw invalid("needs a season");
        }

        if (Ranks.FirstOrDefault(rank => Seasons.All(season => season.Id != rank.SeasonId) || rank.Shares.Count == 0 || rank.Shares.Any(share => share.Share < 0)
                || Math.Abs(rank.Shares.Sum(share => share.Share) - 1) > Tolerance || (rank.Rewards ?? []).SelectMany(item => item.All).Any(item => item.Amount < 1)) is { } wrong)
        {
            throw invalid($"rank {wrong.Id} needs a season that is there, shares that are 1 together, and rewards with amounts from 1");
        }
    }
}
