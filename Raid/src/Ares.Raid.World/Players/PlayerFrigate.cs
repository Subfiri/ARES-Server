using System.Collections.Immutable;
using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The raid's Frigate on one player's connection (<see cref="RoundFrigate"/>). Once the raid has started, the client is told
/// when the ship arrives, and to load its level on a map without it; once it has that level, it learns which place the ship
/// stays over and gets the actor that flies it down, unless the ship is down by then; and at the landing it is told so. From the
/// first of this on it has the states of what is aboard (<see cref="FrigateDeviceStates.States"/>).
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

    // The versions of the states of what is aboard and the stopped winds the client was told last, and those it has yet to confirm.
    private int _statesTold;
    private int _doorsTold;
    private uint _windsTold;
    private ImmutableArray<(uint Winds, ReliableKey Sent)> _stopping = [];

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
        if (_failed || player.Raid.Frigate is not { EntersAt: not null } frigate
            || player.Raid.State.FrigateManager is not { } manager || !player.Mapped(manager.Guid))
        {
            return;
        }

        WorldState state = player.Raid.State;
        bool landed = frigate.Landed(player.Raid.WorldSeconds(now));
        if (!_told)
        {
            StatesTold(frigate, sender.Queue(Bunches.Actor(manager.Channel, state.FrigateArrivalContent(frigate, landed))));
            _doorsTold = frigate.Devices?.DoorVersion ?? 0;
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
        if (frigate.Devices is { } devices)
        {
            if (devices.Version != _statesTold)
            {
                StatesTold(frigate, sender.Queue(Bunches.Actor(manager.Channel, state.FrigateStatesContent(devices))));
            }

            if (devices.DoorVersion != _doorsTold)
            {
                sender.Queue(Bunches.Actor(manager.Channel, state.FrigateDoorStatesContent(devices)));
                _doorsTold = devices.DoorVersion;
            }
        }

        // A wind stops for the character once its client has stopped it, whatever else is on its way by then.
        while (_stopping.Length > 0 && !sender.Pending(_stopping[0].Sent) && player.StopShipWinds(_stopping[0].Winds))
        {
            _stopping = _stopping.RemoveAt(0);
        }
    }

    // The client gets the states of what is aboard with a bunch.
    private void StatesTold(RoundFrigate frigate, ReliableKey sent)
    {
        if (frigate.Devices is not { } devices)
        {
            return;
        }

        _statesTold = devices.Version;
        if (devices.StoppedWinds == _windsTold)
        {
            return;
        }

        _windsTold = devices.StoppedWinds;
        _stopping = _stopping.Add((_windsTold, sent));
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
