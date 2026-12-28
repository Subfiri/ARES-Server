using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The raid's walls of ice on one player's connection (<see cref="IceBlockerStates"/>), each while the client has its level. A
/// client that joins or comes near later gets a wall as it is by then.
/// </summary>
/// <param name="channels">The channels, one for each wall.</param>
internal sealed class PlayerIceBlockers(ChannelRange channels) : IPlayerFamily
{
    private PlacedDeviceChannels<IceBlockerView> _walls = new(channels);

    /// <summary>Walls this client has.</summary>
    public int Ready => _walls.Ready;

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerIceBlockers copy = (PlayerIceBlockers)MemberwiseClone();
        copy._walls = _walls.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _walls.Failed(channel);

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Raid is not { IceBlockers: { } walls, IceBlockerCatalog: { } catalog })
        {
            return;
        }

        for (int wall = 0; wall < walls.Count; wall++)
        {
            _walls.Service(sender, catalog, wall, walls.View(wall), player.LevelVisible(catalog.Cell(wall)));
        }
    }
}
