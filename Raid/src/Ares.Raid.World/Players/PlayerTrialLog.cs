using System.Collections.Immutable;
using Ares.Common.Game.Trials;
using Ares.Raid.Transport;
using Ares.Raid.World.Quests;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// How far the player's Trials are in this raid, for their own client, and each star as they reach it. The client knows the Trials and the
/// player's best raid from their account.
/// </summary>
internal sealed class PlayerTrialLog : IPlayerFamily
{
    private ReliableKey? _naming;

    // What the client was last sent of each Trial, in the order of RaidPlayer.Trials; replaced, never changed.
    private int[]? _shown;
    private bool _over;

    /// <inheritdoc />
    public IPlayerFamily Copy() => (PlayerTrialLog)MemberwiseClone();

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => false;

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        ImmutableArray<GoalProgress> trials = player.Member.Trials;
        bool over = player.Member.End is not null;
        if (player.Phase != DeliveryPhase.Possessed || trials.IsEmpty || (_shown is not null && _over == over && !Changed(trials, _shown)))
        {
            return;
        }

        WorldState state = player.Raid.State;
        if (_naming is not { } naming)
        {
            _naming = sender.Queue(Bunches.Exports(state.TrialExports(player.Player), [player.Player.Trials, player.Player.Announcements]));
            return;
        }

        if (sender.Pending(naming))
        {
            return;
        }

        int[] totals = [.. trials.Select(trial => trial.Total)];
        sender.Queue(Bunches.Actor(ChannelLayout.Controller, state.TrialAmounts(player.Player, trials, first: _shown is null, over).Write));

        // A client that connects again is told of no star it had already.
        foreach ((int index, int before) in (_shown ?? []).Index())
        {
            Trial trial = player.Raid.GameData.Trials.Find(trials[index].Goal.Id)!;
            if (trial.StarsFor(totals[index]) is var stars && stars > trial.StarsFor(before))
            {
                sender.Queue(Bunches.Actor(ChannelLayout.Controller, state.StarsAnnounced(player.Player, trial.Id, stars).Write));
            }
        }

        (_shown, _over) = (totals, over);
    }

    private static bool Changed(ImmutableArray<GoalProgress> trials, int[] shown) => shown.Where((total, index) => trials[index].Total != total).Any();
}
