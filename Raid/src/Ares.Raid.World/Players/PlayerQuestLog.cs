using Ares.Raid.Transport;
using Ares.Raid.World.Quests;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// How far the player's quests are, for their own client. It knows the quests from their account, tells which goals are open by
/// itself and only needs the amounts. A client that connects again gets them all anew.
/// </summary>
internal sealed class PlayerQuestLog : IPlayerFamily
{
    private ReliableKey? _naming;

    // What the client was last sent of each goal, in the order of PlayerQuests.Shown; replaced, never changed.
    private (int Total, int Secured)[]? _shown;
    private int _revision;

    /// <inheritdoc />
    public IPlayerFamily Copy() => (PlayerQuestLog)MemberwiseClone();

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => false;

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        PlayerQuests quests = player.Member.Quests;
        if (player.Phase != DeliveryPhase.Possessed || quests.Shown.IsEmpty || (_shown is not null && _revision == quests.Revision))
        {
            return;
        }

        WorldState state = player.Raid.State;
        if (_naming is not { } naming)
        {
            _naming = sender.Queue(Bunches.Exports(state.QuestExports(player.Player), [player.Player.Quests]));
            return;
        }

        if (sender.Pending(naming))
        {
            return;
        }

        _revision = quests.Revision;
        if (state.QuestAmounts(player.Player, quests.Shown, _shown) is not { } progress)
        {
            return;
        }

        sender.Queue(Bunches.Actor(ChannelLayout.Controller, progress.Write));
        _shown = [.. quests.Shown.Select(goal => (goal.Total, goal.Secured))];
    }
}
