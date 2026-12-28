using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The raid's Frigate on one player's connection (<see cref="RoundFrigate"/>). Once the raid has started, the client is told
/// when the ship arrives, and to load its level on a map without it; once it has that level, it learns which place the ship
/// stays over and gets the actor that flies it down, unless the ship is down by then; and at the landing it is told so.
/// </summary>
internal sealed class PlayerFrigate : IPlayerFamily
{
    private bool _told;
    private bool _landed;
    private ReliableKey? _named;
    private bool _shown;
    private bool _shipFailed;
    private bool _descentFailed;
    private bool _failed;

    /// <inheritdoc />
    /// <remarks>It holds values only.</remarks>
    public IPlayerFamily Copy() => (PlayerFrigate)MemberwiseClone();

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        WorldState state = player.Raid.State;
        if (channel == state.FrigateDescent?.Channel)
        {
            // The client still has to learn of the landing, which is when it shows the whole ship.
            _descentFailed = true;
            return true;
        }

        if (channel == state.FrigateShipChannel)
        {
            _shipFailed = true;
            return true;
        }

        if (channel != state.FrigateManager?.Channel)
        {
            return false;
        }

        _failed = true;
        return true;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (_failed || (_landed && _shown) || player.Raid.Frigate is not { EntersAt: not null } frigate
            || player.Raid.State.FrigateManager is not { } manager || !player.Mapped(manager.Guid))
        {
            return;
        }

        WorldState state = player.Raid.State;
        bool landed = frigate.Landed(player.Raid.WorldSeconds(now));
        if (!_told)
        {
            sender.Queue(Bunches.Actor(manager.Channel, state.FrigateArrivalContent(frigate, landed)));
            _told = true;
        }
        else if (landed && !_landed)
        {
            sender.Queue(Bunches.Actor(manager.Channel, state.FrigateLandedContent()));
        }
        else if (!_shown && player.LevelVisible(frigate.LevelPackage))
        {
            Show(player, sender, frigate, landed);
        }

        _landed = landed;
    }

    // Names the ship, which the client has with its level, then opens its channel and the actor that flies it down.
    private void Show(IPlayerChannelsContext player, ReliableSender sender, RoundFrigate frigate, bool landed)
    {
        RaidWorld raid = player.Raid;
        if (_named is not { } named)
        {
            _named = sender.Queue(Bunches.Exports(raid.Imports.Exports,
                [raid.Imports.FrigateShip, raid.Imports.FrigateDescent, raid.Imports.FrigatePoses[frigate.Pose]], player.PlacedLevelNames));
            return;
        }

        if (sender.Pending(named))
        {
            return;
        }

        if (!_shipFailed)
        {
            sender.Queue(raid.State.FrigateShipOpen(frigate, sender.NextSequence(raid.State.FrigateShipChannel!.Value)));
        }

        if (!landed && !_descentFailed)
        {
            SpawnedWorldActor descent = raid.State.FrigateDescentActor(frigate);
            sender.Queue(descent.Open(sender.NextSequence(descent.Channel)));
        }

        _shown = true;
    }
}
