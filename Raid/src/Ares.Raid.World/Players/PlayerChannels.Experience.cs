using Ares.Raid.Transport;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>The popups of the experience the player earns.</summary>
public sealed partial class PlayerChannels
{
    // The player's experience popups this client was sent up to.
    private int _popupsSent;

    // Shows the client the experience the player earned since the last time, one popup each. A departed player's client is
    // shown none any more, so the time survived pops up only after a death; the end-of-round report has it either way.
    private void ServiceExperience(ReliableSender sender)
    {
        foreach (ExperienceEntry popup in _member.Experience.PopupsSince(_popupsSent))
        {
            sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.Replication.Calls(_raid.State.Objects(_mapped))
                .Call(_raid.State.PawnClass, FunctionNames.ClientOnPlayerXpLogUpdated, new Dictionary<string, object?>
                {
                    [PropertyNames.CategoryId] = popup.CategoryId,
                    [PropertyNames.XpAmount] = popup.Amount,
                }, RpcDirection.Client)));
            _popupsSent++;
        }
    }
}
