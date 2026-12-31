using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>The weak points aboard the raid's Frigate on one player's connection, while their client has the ship's level.</summary>
/// <param name="channels">The channels of the weak points; none in a raid without them.</param>
internal sealed class PlayerFrigateWeakPoints(ChannelRange channels) : IPlayerFamily
{
    private PlacedDeviceChannels<FrigateWeakPointView> _points = new(channels);

    /// <summary>Weak points this client has.</summary>
    public int Ready => _points.Ready;

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerFrigateWeakPoints copy = (PlayerFrigateWeakPoints)MemberwiseClone();
        copy._points = _points.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _points.Failed(channel);

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Raid is not { Frigate: { EntersAt: not null, WeakPoints: { } points } frigate, FrigateWeakPointCatalog: { } catalog })
        {
            return;
        }

        bool present = player.LevelVisible(frigate.LevelPackage);
        for (int point = 0; point < catalog.Count; point++)
        {
            _points.Service(sender, catalog, point, points.View(point), present, player.PlacedLevelNames);
        }
    }
}
