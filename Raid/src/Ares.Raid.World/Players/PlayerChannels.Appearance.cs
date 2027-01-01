using Ares.Common.Game.Identity;
using Ares.Raid.Transport;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The character's look on its own client: the appearance component opens with the player's look, and a look Host
/// replaces later (<see cref="RaidPlayer.Appearance"/>) goes out as a new skin selection.
/// </summary>
public sealed partial class PlayerChannels
{
    private bool _appearanceSent;
    private PlayerAppearance? _sentAppearance;

    // Queues the appearance component's content with the player's current look.
    private ReliableKey QueueAppearance(ReliableSender sender)
    {
        PlayerAppearance? look = _member.Appearance;
        (_appearanceSent, _sentAppearance) = (true, look);
        return sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.AppearanceContent(_player, look).Write));
    }

    // Sends the skin selection again once the player's look differs from the one the client has. The character's
    // channel delivers in order, so it follows the component's content. The onboarding raid shows nobody's own look.
    private void ServiceAppearance(ReliableSender sender)
    {
        PlayerAppearance? look = _member.Appearance;
        if (!_appearanceSent || _departure.Departed || PlayerAppearance.SameLook(look, _sentAppearance) || _raid.IsOnboarding)
        {
            return;
        }

        sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.SkinSelectionContent(_player, look).Write));
        _sentAppearance = look;
    }
}
