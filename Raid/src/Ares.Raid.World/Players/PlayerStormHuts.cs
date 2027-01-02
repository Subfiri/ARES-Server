using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The lamps on the raid's Storm Huts on one player's connection (<see cref="StormHutStates"/>), each while the client has its
/// level. A client that joins or comes near later gets the alarm of a hut that is open by then. The huts' doors are doors like
/// any other (<see cref="PlayerDoors"/>).
/// </summary>
/// <param name="channels">The channels, one for each hut.</param>
internal sealed class PlayerStormHuts(ChannelRange channels) : IPlayerFamily
{
    private PlacedDeviceChannels<bool> _lamps = new(channels);

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerStormHuts copy = (PlayerStormHuts)MemberwiseClone();
        copy._lamps = _lamps.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _lamps.Failed(channel);

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Raid is not { StormHuts: { } huts, StormHutCatalog: { } catalog })
        {
            return;
        }

        for (int hut = 0; hut < huts.Count; hut++)
        {
            _lamps.Service(sender, catalog, hut, huts.Alarm(hut), player.LevelVisible(catalog.Cell(hut)));
        }
    }
}
