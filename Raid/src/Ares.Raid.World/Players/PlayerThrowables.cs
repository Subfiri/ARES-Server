using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>The throwables raiders throw as one player sees them, each on a channel of its own until it detonates or expires.</summary>
/// <param name="channels">The channels the throwables share.</param>
internal sealed class PlayerThrowables(ChannelRange channels) : IPlayerFamily
{
    private SpawnedActorChannels<ThrowableState> _throwables = new(channels);
    private HashSet<int> _detonatedSent = [];

    /// <summary>Throwables this client currently has.</summary>
    public int Ready => _throwables.Ready;

    /// <inheritdoc />
    public IPlayerFamily Copy() => new PlayerThrowables(channels)
    {
        _throwables = _throwables.Copy(),
        _detonatedSent = [.. _detonatedSent],
    };

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _throwables.Failed(channel);

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        _ = now;
        IReadOnlyList<RaidThrowable> all = player.Raid.Throwables.All;
        if (all.Count == 0 && _throwables.Ready == 0)
        {
            return;
        }

        foreach (RaidThrowable item in all)
        {
            if (item.Phase == ThrowablePhase.Detonated && _throwables.Has(item.Index) && _detonatedSent.Add(item.Index))
            {
                _throwables.Service(sender, player.Raid.ThrowableBunches, item.Index, new ThrowableState(item.Phase, item.Location, item.Velocity));
                continue;
            }

            _throwables.Service(sender, player.Raid.ThrowableBunches, item.Index, item.Gone ? null : new ThrowableState(item.Phase, item.Location, item.Velocity));
        }
    }
}
