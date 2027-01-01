using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Ares.Common.Game.Trials;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>A week of the Trials with the dates it has this time around, in Unix seconds.</summary>
internal sealed record TrialWeek(long Round, long SeasonId, long WindowId, long StartAt, long EndAt);

/// <summary>
/// The Trials as the client gets them, which week it is, and the tables of the ranks. Every player of the Host with the same rank is in one
/// table. After the last week the first comes again, a whole number of weeks later, so that each still begins on its own day.
/// </summary>
internal sealed class TrialBook
{
    private const long WeekSeconds = 7 * 86400;
    private const double Tolerance = 1e-9;

    private readonly TrialContent _content;
    private readonly long _firstDay;
    private readonly long _length;

    /// <summary>Builds the book.</summary>
    internal TrialBook(TrialContent content, TrialTexts texts)
    {
        _content = content;
        _firstDay = content.Seasons[0].StartAt;
        _length = Math.Max(1, (content.Seasons[^1].EndAt - _firstDay + WeekSeconds - 1) / WeekSeconds) * WeekSeconds;
        Table = !content.Enabled ? null : new TrialTable(
        [
            .. content.All.Select(trial => new TrialDescription(trial.Id, trial.WindowId, trial.Type,
                [.. trial.Parameters.Select(parameter => new QuestObjectiveParameter(parameter.Key, parameter.Value))], trial.MapIds, trial.Multiplier,
                [.. trial.Stars.Select(star => new TrialMilestone(star.Points, Reward(content.Rewards[star.Reward])))],
                trial.ImageId, TrialTexts.Description(trial.Id), texts.LongDescription(trial.Id)) { MapCondition = trial.MapCondition }),
        ]);
        Ranks = !content.Enabled ? null : new RankTable(
        [
            .. content.Ranks.Select(rank => new RankDescription(rank.Id, rank.SeasonId, rank.Index, TrialTexts.RankTitle(rank.Id), texts.RankDescription(rank.Id), rank.Color,
                rank.IconAssetId, rank.Size, rank.TopN, [.. rank.Shares.Select(share => new RankThreshold(share.Share, share.Up))], RewardPackages.Of(rank.Rewards ?? []))),
        ]);
        return;

        static QuestRewardPackage Reward(IReadOnlyList<TrialLot> lots) => new([])
        {
            RandomRewards = new QuestRandomRewards(1, [new RewardPool(1, [.. lots.Select(lot => new RewardPoolItem(lot.Item, lot.Amount, OwnedItem.FullDurability, lot.Weight))])]),
        };
    }

    /// <summary>The definitions of every week; null without Trials.</summary>
    internal TrialTable? Table { get; }

    /// <summary>The ranks of every season; null without Trials.</summary>
    internal RankTable? Ranks { get; }

    /// <summary>The seasons with the dates of a round; null without Trials.</summary>
    internal SeasonTable? Seasons(long round) => !_content.Enabled ? null : new SeasonTable(
    [
        .. _content.Seasons.Select(season => new RankSeason(season.Id, season.StartAt + (round * _length), season.EndAt + (round * _length),
            [.. season.Windows.Select(window => new RankWindow(window.Id, window.StartAt + (round * _length), window.EndAt + (round * _length)))])),
    ]);

    /// <summary>How many times the weeks came round before <paramref name="now"/>.</summary>
    internal long Round(long now) => Math.Max(0, now - _firstDay) / _length;

    /// <summary>The weeks of a round, in order.</summary>
    internal IEnumerable<TrialWeek> Weeks(long round) => _content.Seasons.SelectMany(season => season.Windows,
        (season, window) => new TrialWeek(round, season.Id, window.Id, window.StartAt + (round * _length), window.EndAt + (round * _length)));

    /// <summary>The week that began last: between two weeks and two seasons one that is over. Null without Trials, and before the first week.</summary>
    internal TrialWeek? Week(long now) => _content.Enabled ? Weeks(Round(now)).LastOrDefault(week => week.StartAt <= now) : null;

    /// <summary>The week with <paramref name="window"/> that began last, in this round or the one before; null when none did.</summary>
    internal TrialWeek? LastWith(long window, long now) => LastWeeks(Round(now)).LastOrDefault(week => week.WindowId == window && week.StartAt <= now);

    /// <summary>The weeks of a round and of the one before it, in order.</summary>
    internal IEnumerable<TrialWeek> LastWeeks(long round) => round > 0 ? Weeks(round - 1).Concat(Weeks(round)) : Weeks(round);

    /// <summary>The Trials of a week.</summary>
    internal IEnumerable<Trial> Of(long window) => _content.All.Where(trial => trial.WindowId == window);

    /// <summary>The rank with an index in a season.</summary>
    internal TrialRank Rank(long season, int index) => _content.Ranks.Where(rank => rank.SeasonId == season && rank.Index <= index).MaxBy(rank => rank.Index)!;

    /// <summary>The index of the highest rank of a season.</summary>
    internal int Highest(long season) => _content.Ranks.Where(rank => rank.SeasonId == season).Max(rank => rank.Index);

    /// <summary>The player's points of a week of the round their results are of.</summary>
    internal long Points(PlayerTrials own, long window) => Of(window).Sum(trial => trial.Points(own.Of(trial.Id)?.Best ?? 0));

    /// <summary>The rank and the points a player had in a week; null when they scored nothing.</summary>
    internal PlayerTrialWeek? Standing(PlayerTrials? own, TrialWeek week)
    {
        PlayerTrialWeek? had = own?.Weeks.FirstOrDefault(past => past.Week == week.StartAt)
            ?? (own is not null && own.Round == week.Round && own.Week == week.StartAt ? new PlayerTrialWeek(own.Week, own.Rank, Points(own, week.WindowId)) : null);
        return had is { Points: > 0 } ? had : null;
    }

    /// <summary>
    /// The table of a week for a player in it, from the first place on; empty when they scored nothing. Players with the same points share a
    /// place.
    /// </summary>
    internal IReadOnlyList<LeagueMember> Members(TrialPlayer player, IEnumerable<TrialPlayer> others, TrialWeek week)
    {
        if (Standing(player.Trials, week) is not { } own)
        {
            return [];
        }

        (long UserId, long Points)[] all =
        [
            .. others.Where(other => other.UserId != player.UserId).Select(other => (other.UserId, Standing: Standing(other.Trials, week)))
                .Where(other => other.Standing?.Rank == own.Rank).Select(other => (other.UserId, other.Standing!.Points))
                .Append((player.UserId, own.Points)).OrderByDescending(other => other.Points).ThenBy(other => other.UserId),
        ];
        int position = 1;
        return
        [
            .. all.Select((member, index) =>
            {
                position = index > 0 && all[index - 1].Points == member.Points ? position : index + 1;
                return new LeagueMember(member.UserId, member.Points, position, Transition(week.SeasonId, own.Rank, position, all.Length));
            }),
        ];
    }

    /// <summary>What a star gives the player: one item, the same however often it is asked for.</summary>
    internal QuestRewardPackage Draw(long userId, long round, Trial trial, int star)
    {
        IReadOnlyList<TrialLot> lots = _content.Rewards[trial.Stars[star].Reward];
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{userId}/trials/{round}/{trial.Id}/{star}")));
        double left = BinaryPrimitives.ReadUInt64LittleEndian(hash) / Math.Pow(2, 64) * lots.Sum(lot => lot.Weight);
        TrialLot drawn = lots.FirstOrDefault(lot => (left -= lot.Weight) < 0) ?? lots[^1];
        return new QuestRewardPackage([new OfferRewardedItem(drawn.Item, drawn.Amount, OwnedItem.FullDurability, [], "", 0, HideInUi: false)]);
    }

    // How many ranks up a place in a table of so many players is.
    private int Transition(long season, int rank, int position, int players)
    {
        double before = (position - 1) / (double)players;
        double reach = 0;
        IReadOnlyList<TrialShare> shares = Rank(season, rank).Shares;
        int up = (shares.FirstOrDefault(share => before < (reach += share.Share) - Tolerance) ?? shares[^1]).Up;

        // The highest rank is for the first players of the one below it, whatever their share.
        return up == 0 && rank < Highest(season) && Rank(season, rank + 1) is { TopN: true } top && position <= top.Size ? 1 : up;
    }
}
