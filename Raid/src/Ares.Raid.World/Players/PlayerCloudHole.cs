using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>The hole the raid's Frigate leaves in the clouds on one player's connection, for as long as it is open (<see cref="RoundFrigate.HoleAt"/>).</summary>
/// <param name="channels">The channel of the hole; none in a raid without it.</param>
internal sealed class PlayerCloudHole(ChannelRange channels) : IPlayerFamily
{
    private SpawnedActorChannels<OpenCloudHole> _holes = new(channels);

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerCloudHole copy = (PlayerCloudHole)MemberwiseClone();
        copy._holes = _holes.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _holes.Failed(channel);

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Raid is { CloudHoleBunches: { } bunches, Frigate: { } frigate } raid)
        {
            _holes.Service(sender, bunches, 0, frigate.HoleAt(raid.WorldSeconds(now)));
        }
    }
}
