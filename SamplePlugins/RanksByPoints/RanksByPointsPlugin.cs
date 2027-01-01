using System;
using System.Collections.Generic;
using System.Linq;
using Ares.Common.Game.Plugins;
using Ares.Host.Services.Plugins;

namespace RanksByPoints;

/// <summary>The settings in <c>settings.json</c>.</summary>
/// <param name="PointsForNextRank">The points from each rank to the next, from the lowest rank on. A rank beyond the list costs as much as the last one in it.</param>
public sealed record Settings(IReadOnlyList<int> PointsForNextRank);

/// <summary>Raises ranks in the Trials by points as soon as a player earns them, and leaves them alone at the end of a week.</summary>
public sealed class RanksByPointsPlugin : HostPlugin
{
    private IReadOnlyList<int> _prices = [];

    /// <inheritdoc/>
    public override void OnStarted(IServiceProvider services)
    {
        _prices = Plugin.Settings<Settings>().PointsForNextRank;
        if (_prices.Count == 0 || _prices.Any(price => price < 1))
        {
            throw new PluginException("pointsForNextRank needs at least one number, each from 1");
        }
    }

    /// <inheritdoc/>
    public override TrialRankState ChangeTrialRank(TrialRankState rank, TrialRankChange change)
    {
        // The table of the week says nothing here: the rank stays the one the player has.
        int now = change.Rank;
        long points = rank.KeptPoints + change.Points;
        while (now < change.Highest && points >= Price(now))
        {
            points -= Price(now++);
        }

        // Nothing is saved up at the top, or the ranks a new season takes would be back at once.
        return new TrialRankState(now, now < change.Highest ? points : 0);
    }

    private int Price(int rank) => _prices[Math.Min(rank, _prices.Count - 1)];
}
