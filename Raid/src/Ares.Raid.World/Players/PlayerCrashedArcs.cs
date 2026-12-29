using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The wrecks that spawners put on the map as one player sees and uses them. A client gets one once the player comes near it,
/// and keeps it from then on.
/// </summary>
/// <param name="channels">The channels of the wrecks; none in a raid without any.</param>
internal sealed class PlayerCrashedArcs(ChannelRange channels) : PlayerWrecks
{
    private SpawnedActorChannels<HuskView> _wrecks = new(channels);

    /// <inheritdoc />
    public override int Ready => _wrecks.Ready;

    /// <summary>Whether the client has a crashed ARC wreck.</summary>
    /// <param name="wreck">Wreck index.</param>
    /// <returns>True once the client has it.</returns>
    public bool HasWreck(int wreck) => _wrecks.Has(wreck);

    /// <inheritdoc />
    public override bool ChannelFailed(IPlayerChannelsContext player, int channel) => _wrecks.Failed(channel);

    /// <inheritdoc />
    protected override HuskStates? States(RaidWorld raid) => raid.CrashedArcs?.States;

    /// <inheritdoc />
    protected override IWreckNames? Names(RaidWorld raid) => raid.CrashedArcCatalog;

    /// <inheritdoc />
    protected override bool Has(IPlayerChannelsContext player, int husk) => player.Phase == DeliveryPhase.Possessed && _wrecks.Has(husk);

    /// <inheritdoc />
    protected override void Show(IPlayerChannelsContext player, ReliableSender sender, int husk, HuskView view)
    {
        if (player.Raid is { CrashedArcs: { } wrecks, CrashedArcCatalog: { } catalog } && (_wrecks.HasChannel(husk) || wrecks.Relevant(husk, player.RelevancePosition)))
        {
            _wrecks.Service(sender, catalog, husk, view);
        }
    }

    /// <inheritdoc />
    protected override void CopyChannels() => _wrecks = _wrecks.Copy();
}
