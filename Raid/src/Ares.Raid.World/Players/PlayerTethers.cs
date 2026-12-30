using Ares.Raid.Transport;

namespace Ares.Raid.World.Players;

/// <summary>
/// Replicates <c>ATetherSystem.Tethers</c> on one player's connection whenever active tether grenades attach,
/// update their tethered actor's location, or break.
/// </summary>
internal sealed class PlayerTethers : IPlayerFamily
{
    private ReliableKey? _exported;
    private int _sentVersion;

    /// <inheritdoc />
    public IPlayerFamily Copy() => (PlayerTethers)MemberwiseClone();

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => false;

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        if (raid.TetherSystemChannel is not { } channel || _sentVersion == raid.TethersVersion)
        {
            return;
        }

        if (_exported is not { } key)
        {
            _exported = sender.Queue(raid.TetherBunches.ExportBunch());
            return;
        }

        if (sender.Pending(key))
        {
            return;
        }

        sender.Queue(raid.TetherBunches.TethersBunch(channel, raid.ActiveTethers));
        _sentVersion = raid.TethersVersion;
    }
}
