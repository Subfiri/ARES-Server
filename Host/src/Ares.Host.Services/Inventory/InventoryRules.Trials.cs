using Ares.Common.Game.Quests;
using Ares.Common.Game.Trials;
using Ares.Host.Services.Plugins;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

internal sealed partial class InventoryRules
{
    // Weeks a player's place is kept for, so that others who look later find it in their table.
    private const int KeptTrialWeeks = 8;

    /// <summary>
    /// Goes on to the week of <paramref name="now"/>. Each week that is over moves the player's rank by its table, or down when they scored
    /// nothing. The end of a season gives what the rank is worth. Every reward is given at once; a currency the wallet has no
    /// room for is set aside (<see cref="PlayerSetAside"/>).
    /// </summary>
    /// <param name="inventory">The player's inventory.</param>
    /// <param name="player">The player's id.</param>
    /// <param name="players">Every player of the Host, asked for only when a week is over.</param>
    /// <param name="etag">The version of what changes.</param>
    /// <param name="updatedAt">The time in Unix milliseconds.</param>
    /// <param name="now">The time in Unix seconds.</param>
    internal PlayerInventory SettleTrials(PlayerInventory inventory, long player, Lazy<IReadOnlyList<TrialPlayer>> players, string etag, long updatedAt, long now)
    {
        TrialBook book = catalog.TrialBook;
        if (inventory.Trials is not { } own || book.Week(now) is not { } current)
        {
            return inventory;
        }

        if (own.Week >= current.StartAt)
        {
            return GiveTrialRewards(inventory, player, etag, updatedAt);
        }

        long from = own.Week;
        TrialWeek[] over = [.. book.Weeks(own.Round).SkipWhile(week => week.StartAt < from).TakeWhile(week => week.StartAt < current.StartAt)];
        foreach ((int index, TrialWeek week) in over.Index())
        {
            own = EndTrialWeek(own with { Week = week.StartAt }, player, players, week, week.StartAt);
            TrialWeek next = index + 1 < over.Length ? over[index + 1] : current;
            if (next.SeasonId != week.SeasonId || next.Round != week.Round)
            {
                own = EndTrialSeason(own, week);
            }
        }

        if (own.Round != current.Round)
        {
            inventory = GiveTrialRewards(inventory with { Trials = own }, player, etag, updatedAt);
            own = inventory.Trials! with { Trials = [], Seasons = [] };
        }

        own = own with { Round = current.Round, Week = current.StartAt };
        return GiveTrialRewards(inventory with { Trials = own }, player, etag, updatedAt);
    }

    /// <summary>The Trials of the week, which the player takes into a raid once they have the level for them. Each raid counts from nothing.</summary>
    internal IReadOnlyList<AcceptedQuest> OpenTrials(PlayerInventory inventory, long now) =>
        catalog.TrialBook.Week(now) is { } week && now < week.EndAt && catalog.OpensTrials(inventory) ? [.. catalog.TrialBook.Of(week.WindowId).Select(trial => new AcceptedQuest(trial.Id, []))] : [];

    /// <summary>
    /// Takes over what a raid counted of the Trials when the player extracted: the best raid of the week stands. It counts for the week the
    /// player set out in, unless the week is over for them by now.
    /// </summary>
    internal PlayerInventory WithTrialProgress(PlayerInventory inventory, long player, Lazy<IReadOnlyList<TrialPlayer>> players, IReadOnlyList<QuestProgress> progress,
        string etag, long updatedAt, long now)
    {
        (Trial Trial, int Amount)[] counted =
            [.. progress.Where(goal => goal.QuestId == goal.GoalId).Select(goal => (Trial: catalog.Trials.Find(goal.QuestId)!, goal.Amount)).Where(goal => goal.Trial is not null)];
        if (counted.Length == 0 || catalog.TrialBook.LastWith(counted[0].Trial.WindowId, now) is not { } week)
        {
            return inventory;
        }

        PlayerInventory settled = SettleTrials(inventory with { Trials = inventory.Trials ?? NewTrials(week) }, player, players, etag, updatedAt, week.StartAt);
        PlayerTrials own = settled.Trials!;
        if (own.Week != week.StartAt)
        {
            return inventory;
        }

        foreach ((Trial trial, int amount) in counted.Where(goal => goal.Trial.WindowId == week.WindowId))
        {
            PlayerTrial had = own.Of(trial.Id) ?? new PlayerTrial(trial.Id, 0, []);
            own = amount > had.Best ? own.With(had with { Best = Math.Min(amount, TrialContent.Most) }) : own;
        }

        return CountTrialPoints(settled with { Trials = own }, player, week, etag, updatedAt);
    }

    /// <summary>Adds points in a Trial of the week to the player's best raid, as an operator does.</summary>
    internal PlayerInventory AddTrialPoints(PlayerInventory inventory, long player, Lazy<IReadOnlyList<TrialPlayer>> players, Trial trial, long points, TrialWeek week, string etag,
        long updatedAt, long now)
    {
        PlayerInventory settled = SettleTrials(inventory with { Trials = inventory.Trials ?? NewTrials(week) }, player, players, etag, updatedAt, now);
        PlayerTrial had = settled.Trials!.Of(trial.Id) ?? new PlayerTrial(trial.Id, 0, []);
        double amount = had.Best + Math.Ceiling(points / trial.Multiplier);
        return CountTrialPoints(settled with { Trials = settled.Trials.With(had with { Best = (int)Math.Min(amount, TrialContent.Most) }) }, player, week, etag, updatedAt);
    }

    /// <summary>
    /// Ends the week for one player before its time, as an operator does: it moves the rank and becomes the week before, and the player can
    /// earn the points and stars of the week again.
    /// </summary>
    internal PlayerInventory EndTrialWeek(PlayerInventory inventory, long player, Lazy<IReadOnlyList<TrialPlayer>> players, TrialWeek week, string etag, long updatedAt, long now)
    {
        PlayerInventory settled = SettleTrials(inventory with { Trials = inventory.Trials ?? NewTrials(week) }, player, players, etag, updatedAt, now);
        long before = catalog.TrialBook.LastWeeks(week.Round).LastOrDefault(other => other.StartAt < week.StartAt)?.StartAt ?? week.StartAt - 1;
        HashSet<int> trials = [.. catalog.TrialBook.Of(week.WindowId).Select(trial => trial.Id)];
        PlayerTrials own = EndTrialWeek(settled.Trials!, player, players, week, before);
        return settled with { Trials = own with { Trials = [.. own.Trials.Where(trial => !trials.Contains(trial.TrialId))] } };
    }

    /// <summary>The rank a player with <paramref name="own"/> has once ARES and the plugins answered.</summary>
    /// <param name="own">What the player has of the Trials.</param>
    /// <param name="player">The player's id.</param>
    /// <param name="season">The season.</param>
    /// <param name="up">How many ranks up the week moves the player at its end; null for points that came in during it.</param>
    /// <param name="points">The points that came in.</param>
    internal PlayerTrials WithTrialRank(PlayerTrials own, long player, long season, int? up, long points = 0)
    {
        int highest = catalog.TrialBook.Highest(season);
        TrialRankState rank = new(Math.Clamp(own.Rank + (up ?? 0), 0, highest), own.KeptPoints);
        rank = plugins?.ChangeTrialRank(rank, new TrialRankChange(player, own.Rank, highest, points, up is not null)) ?? rank;
        return own with { Rank = Math.Clamp(rank.Rank, 0, highest), KeptPoints = Math.Max(0, rank.KeptPoints) };
    }

    private static PlayerTrials NewTrials(TrialWeek week) => new(week.Round, week.StartAt, 0, [], [], []);

    // Moves the rank by the table of a week and keeps the player's place in it, under the start of keptAs.
    private PlayerTrials EndTrialWeek(PlayerTrials own, long player, Lazy<IReadOnlyList<TrialPlayer>> players, TrialWeek week, long keptAs)
    {
        PlayerTrialWeek? had = catalog.TrialBook.Standing(own, week);
        int up = had is null ? -catalog.Trials.IdleSteps
            : catalog.TrialBook.Members(new TrialPlayer(player, "", own), players.Value, week).First(member => member.TenancyUserExternalId == player).Transition;
        PlayerTrials moved = WithTrialRank(own, player, week.SeasonId, up);
        return moved with
        {
            CountedPoints = 0,
            Weeks = had is null ? own.Weeks : [.. own.Weeks.Where(past => past.Week != keptAs).Append(had with { Week = keptAs }).OrderBy(past => past.Week).TakeLast(KeptTrialWeeks)],
        };
    }

    // Nobody is rewarded for a season they scored nothing in.
    private PlayerTrials EndTrialSeason(PlayerTrials own, TrialWeek last)
    {
        TrialBook book = catalog.TrialBook;
        bool scored = book.Weeks(last.Round).Any(week => week.SeasonId == last.SeasonId && (book.Points(own, week.WindowId) > 0 || book.Standing(own, week) is not null));
        return own with
        {
            Rank = Math.Max(0, own.Rank - catalog.Trials.SeasonSteps),
            Seasons = scored ? [.. own.Seasons.Where(season => season.SeasonId != last.SeasonId), new PlayerTrialSeason(last.SeasonId, book.Rank(last.SeasonId, own.Rank).Id, Given: false)] : own.Seasons,
        };
    }

    // Asks what the points do to the rank that came in since the last time, and gives the stars they reach.
    private PlayerInventory CountTrialPoints(PlayerInventory inventory, long player, TrialWeek week, string etag, long updatedAt)
    {
        PlayerTrials own = inventory.Trials!;
        long points = catalog.TrialBook.Points(own, week.WindowId);
        return GiveTrialRewards(points <= own.CountedPoints ? inventory
            : inventory with { Trials = WithTrialRank(own, player, week.SeasonId, null, points - own.CountedPoints) with { CountedPoints = points } }, player, etag, updatedAt);
    }

    // Gives every reward that was earned and not given yet.
    private PlayerInventory GiveTrialRewards(PlayerInventory inventory, long player, string etag, long updatedAt)
    {
        foreach (PlayerTrial had in inventory.Trials!.Trials)
        {
            if (catalog.Trials.Find(had.TrialId) is not { } trial)
            {
                continue;
            }

            foreach (int star in Enumerable.Range(0, trial.StarsFor(had.Best)).Except(had.Given))
            {
                PlayerInventory given = GiveOrSetAside(inventory, catalog.TrialBook.Draw(player, inventory.Trials.Round, trial, star), etag, updatedAt);
                PlayerTrial now = given.Trials!.Of(trial.Id)!;
                inventory = given with { Trials = given.Trials.With(now with { Given = [.. now.Given, star] }) };
            }
        }

        foreach (PlayerTrialSeason season in inventory.Trials.Seasons.Where(season => !season.Given))
        {
            TrialRank? rank = catalog.Trials.Ranks.FirstOrDefault(rank => rank.Id == season.RankId);
            PlayerInventory given = GiveOrSetAside(inventory, RewardPackages.Of(rank?.Rewards ?? []), etag, updatedAt);
            inventory = given with { Trials = given.Trials! with { Seasons = [.. given.Trials.Seasons.Select(other => other == season ? season with { Given = true } : other)] } };
        }

        return inventory;
    }

    /// <summary>
    /// Gives a reward of Trials, or the items of a message, whatever room there is: a full stash takes it over its slots, and a currency that is too much for the
    /// wallet is set aside.
    /// </summary>
    internal PlayerInventory GiveOrSetAside(PlayerInventory inventory, QuestRewardPackage package, string etag, long updatedAt)
    {
        ILookup<bool, OfferRewardedItem> rewards = (package.RewardedItems ?? []).ToLookup(reward => catalog.IsCurrency(reward.GameAssetId));
        PlayerInventory paid = rewards[true].Aggregate(inventory, (owned, reward) => GiveCurrency(owned, reward.GameAssetId, reward.Amount, etag, updatedAt) ?? owned with
        {
            SetAside = (owned.SetAside ?? new PlayerSetAside()).With(new PlayerSetAside
            {
                Items = [new OwnedItem(Guid.NewGuid().ToString("D"), catalog.TechnicalName(reward.GameAssetId), reward.Amount, OwnedItem.FullDurability, OwnedItem.FullDurability, etag, updatedAt)],
            }),
        });

        // Only a currency is ever refused here.
        return GiveQuestReward(paid, package with { RewardedItems = [.. rewards[false]] }, etag, updatedAt, overflow: true)!;
    }
}
