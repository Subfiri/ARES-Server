using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The loot containers aboard the raid's Frigate, as one player sees and uses them: once the ship has come down, while the client
/// has its level.
/// </summary>
/// <param name="channels">The channels of the containers; none in a raid without any.</param>
internal sealed class PlayerFrigateContainers(ChannelRange channels) : PlayerWrecks
{
    private PlacedDeviceChannels<HuskView> _containers = new(channels);

    /// <inheritdoc />
    public override int Ready => _containers.Ready;

    /// <inheritdoc />
    public override bool ChannelFailed(IPlayerChannelsContext player, int channel) => _containers.Failed(channel);

    /// <inheritdoc />
    protected override HuskStates? States(RaidWorld raid) => raid.FrigateContainers;

    /// <inheritdoc />
    protected override IWreckNames? Names(RaidWorld raid) => raid.FrigateContainerCatalog;

    /// <inheritdoc />
    protected override bool Has(IPlayerChannelsContext player, int husk) => _containers.Has(husk);

    /// <inheritdoc />
    protected override void Show(IPlayerChannelsContext player, ReliableSender sender, int husk, HuskView view)
    {
        if (player.Raid is { FrigateContainerCatalog: { } catalog, Frigate: { Down: true } frigate })
        {
            _containers.Service(sender, catalog, husk, view, player.LevelVisible(frigate.LevelPackage), player.PlacedLevelNames);
        }
    }

    /// <inheritdoc />
    protected override void CopyChannels() => _containers = _containers.Copy();
}
