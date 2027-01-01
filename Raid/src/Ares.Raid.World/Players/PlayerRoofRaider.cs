using Ares.Raid.Transport;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>The raider on the roof on a new player's connection, while their client has the level they are in.</summary>
/// <param name="channels">The raider's channel; none in a raid without one.</param>
internal sealed class PlayerRoofRaider(ChannelRange channels) : IPlayerFamily
{
    private PlacedDeviceChannels<RoofRaiderView> _raider = new(channels);

    // How many of the hits they took the client was told of.
    private int _told;

    /// <summary>Whether this client has the raider.</summary>
    public bool Ready => _raider.Ready > 0;

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerRoofRaider copy = (PlayerRoofRaider)MemberwiseClone();
        copy._raider = _raider.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _raider.Failed(channel);

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Raid is not { RoofRaider: { } raider, RoofRaiderCatalog: { } catalog })
        {
            return;
        }

        _raider.Service(sender, catalog, 0, new RoofRaiderView(raider.Shots), player.LevelVisible(catalog.Cell), player.PlacedLevelNames);
        if (!_raider.Has(0))
        {
            // A client that gets them again has them whole.
            _told = 0;
            return;
        }

        for (; _told < raider.Taken.Count; _told++)
        {
            _ = sender.Queue(catalog.HitBunch(channels.Channel(0), raider.Taken[_told]));
        }
    }
}
