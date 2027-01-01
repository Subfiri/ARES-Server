using Ares.Common.Game.Trials;
using Ares.Host.Services.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>A Trial of the week and how far a player is, for the operator console.</summary>
/// <param name="Trial">The Trial.</param>
/// <param name="Title">What to do, in English.</param>
/// <param name="Points">The player's points in it.</param>
/// <param name="Stars">The stars they are worth.</param>
public sealed record PlayerTrialLine(Trial Trial, string Title, long Points, int Stars);

public sealed partial class InventoryStore
{
    /// <summary>How far the player is with every Trial (<c>GET /v1/pioneer/mastery/objectives</c>); null without Trials.</summary>
    public TrialsResponse? Trials(DateTimeOffset now) => WithTrials(now, _ => new TrialsResponse(
    [
        .. Catalog.Trials.All.Select(trial =>
        {
            PlayerTrial? own = _state.Trials?.Of(trial.Id);
            int stars = trial.StarsFor(own?.Best ?? 0);
            return new TrialState(trial.Id, trial.WindowId, own?.Best ?? 0,
                [.. trial.Stars.Select((_, star) => own?.Given.Contains(star) == true ? TrialRewardStates.Claimed : star < stars ? TrialRewardStates.Unlocked : TrialRewardStates.Locked)]);
        }),
    ]));

    /// <summary>The table of the last week the player scored in (<c>GET /v1/pioneer/league</c>); null when there is none.</summary>
    public LeagueResponse? League(DateTimeOffset now) => WithTrials(now, players => League(players.Value));

    /// <summary>The names of those in <see cref="League(DateTimeOffset)"/> (<c>GET /v1/pioneer/league/profiles</c>).</summary>
    public LeagueProfilesResponse? LeagueProfiles(DateTimeOffset now) => WithTrials(now, players =>
    {
        HashSet<long> members = [.. League(players.Value)?.Members.Select(member => member.TenancyUserExternalId) ?? []];
        return new LeagueProfilesResponse([.. players.Value.Where(player => members.Contains(player.UserId))
            .Select(player => new LeagueProfile(player.UserId, player.Name, PlayerDefaults.Discriminator))]);
    });

    /// <summary>The ranks of players this week (<c>POST /v1/pioneer/rank/list</c>). Ids of nobody are left out.</summary>
    public RanksResponse? Ranks(RanksRequest request, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (WithTrials(now, _ => Catalog.TrialBook.Week(now.ToUnixTimeSeconds())) is not { } week)
        {
            return null;
        }

        lock (_lock)
        {
            return new RanksResponse(week.WindowId,
            [
                .. _database.TrialPlayers(request.TenancyUserExternalIds ?? []).Select(player =>
                    new UserRank(player.UserId, Catalog.TrialBook.Rank(week.SeasonId, (player.UserId == _userId ? _state.Trials : player.Trials)?.Rank ?? 0).Id)),
            ]);
        }
    }

    /// <summary>What became of the reward of every season so far (<c>GET /v1/pioneer/seasonal-rewards</c>); null without Trials.</summary>
    public SeasonalRewardsResponse? SeasonalRewards(DateTimeOffset now) => WithTrials(now, _ =>
    {
        long seconds = now.ToUnixTimeSeconds();
        return new SeasonalRewardsResponse(
        [
            .. Catalog.TrialBook.Seasons(Catalog.TrialBook.Round(seconds))!.Seasons.Where(season => season.StartDate <= seconds).Select(season =>
                _state.Trials?.Seasons.FirstOrDefault(past => past.SeasonId == season.Id) is { } own
                    ? new SeasonalRewardState(season.Id, own.Given ? TrialRewardStates.Claimed : TrialRewardStates.Unlocked, own.RankId)
                    : new SeasonalRewardState(season.Id, TrialRewardStates.Locked)),
        ]);
    });

    /// <summary>The Trials of the week with how far the player is, for the operator console; empty without Trials.</summary>
    public IReadOnlyList<PlayerTrialLine> TrialLines(DateTimeOffset now) => WithTrials(now, _ => Catalog.TrialBook.Week(now.ToUnixTimeSeconds()) is not { } week ? null
        : (PlayerTrialLine[])
        [
            .. Catalog.TrialBook.Of(week.WindowId).Select(trial =>
            {
                int best = _state.Trials?.Of(trial.Id)?.Best ?? 0;
                return new PlayerTrialLine(trial, Catalog.TrialTitle(trial), trial.Points(best), trial.StarsFor(best));
            }),
        ]) ?? [];

    /// <summary>The name of the player's rank this week, in English; null without Trials.</summary>
    public string? TrialRankTitle(DateTimeOffset now) => WithTrials(now, _ => Catalog.TrialBook.Week(now.ToUnixTimeSeconds()) is not { } week ? null
        : Catalog.RankTitle(Catalog.TrialBook.Rank(week.SeasonId, _state.Trials?.Rank ?? 0)));

    /// <summary>Adds points in a Trial of the week from the local operator console, on top of the player's best raid. The stars give their rewards.</summary>
    /// <returns>Why it was refused, or null.</returns>
    public string? AddTrialPoints(Trial trial, long points, DateTimeOffset now) => OperatorTrials(now, (week, players, etag, updatedAt, seconds) =>
        _rules.AddTrialPoints(_state, _userId, players, trial, points, week, etag, updatedAt, seconds));

    /// <summary>
    /// Ends the week for the player from the local operator console: it moves their rank as at its real end, and they can earn the points and
    /// stars of the week again.
    /// </summary>
    /// <returns>Why it was refused, or null.</returns>
    public string? EndTrialWeek(DateTimeOffset now) => OperatorTrials(now, (week, players, etag, updatedAt, seconds) =>
        _rules.EndTrialWeek(_state, _userId, players, week, etag, updatedAt, seconds));

    private string? OperatorTrials(DateTimeOffset now, Func<TrialWeek, Lazy<IReadOnlyList<TrialPlayer>>, string, long, long, PlayerInventory> change)
    {
        lock (_lock)
        {
            Refresh();
            if (_state.RaidTicketId is not null)
            {
                return "the player is in a raid with these Trials, try again once it is over";
            }

            if (Catalog.TrialBook.Week(now.ToUnixTimeSeconds()) is not { } week)
            {
                return "there are no Trials now";
            }

            _ = SaveItems(change(week, TrialPlayers(), NextETag(), now.ToUnixTimeMilliseconds(), now.ToUnixTimeSeconds()), overflow: true);
            return null;
        }
    }

    // Answers from the Trials, once the weeks that are over are settled and the player has what of their rewards was set aside and fits by now.
    // While a raid is reserved nothing is, since rewards change the stash.
    private T? WithTrials<T>(DateTimeOffset now, Func<Lazy<IReadOnlyList<TrialPlayer>>, T?> answer)
        where T : class
    {
        if (!Catalog.Trials.Enabled)
        {
            return null;
        }

        lock (_lock)
        {
            Refresh();
            Lazy<IReadOnlyList<TrialPlayer>> players = TrialPlayers();
            PlayerInventory settled = _state.RaidTicketId is null
                ? WithReturned(_rules.SettleTrials(_state, _userId, players, NextETag(), now.ToUnixTimeMilliseconds(), now.ToUnixTimeSeconds()), now) : _state;
            if (settled != _state)
            {
                _ = SaveItems(settled, overflow: true);
            }

            return answer(players);
        }
    }

    // Everybody who plays here, read once and only when needed. What it says of this player can be older than the inventory.
    private Lazy<IReadOnlyList<TrialPlayer>> TrialPlayers() => new(_database.TrialPlayers);

    private LeagueResponse? League(IReadOnlyList<TrialPlayer> players)
    {
        TrialBook book = Catalog.TrialBook;
        if (_state.Trials is not { } own || book.LastWeeks(own.Round).LastOrDefault(past => past.StartAt <= own.Week && book.Standing(own, past) is not null) is not { } week)
        {
            return null;
        }

        PlayerTrialWeek had = book.Standing(own, week)!;
        PlayerTrials then = own with { Rank = had.Rank };

        // The arrow of a place is what the end of the week does, which plugins can change.
        return new LeagueResponse(week.WindowId, book.Rank(week.SeasonId, had.Rank).Id,
        [
            .. book.Members(new TrialPlayer(_userId, "", own), players, week).Select(member =>
                member with { Transition = _rules.WithTrialRank(then, member.TenancyUserExternalId, week.SeasonId, member.Transition).Rank - had.Rank }),
        ]);
    }
}
