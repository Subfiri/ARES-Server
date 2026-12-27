using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The ARC Probes that land during the raid as one player sees and uses them, wherever they are. An actor of its own moves each
/// one on the client, down and up again.
/// </summary>
/// <param name="probeChannels">The channels of the probes; none in a raid without any.</param>
/// <param name="motionChannels">The channels of the actors that move them.</param>
internal sealed class PlayerLandedProbes(ChannelRange probeChannels, ChannelRange motionChannels) : PlayerWrecks
{
    // How long after a landing the client keeps the actor that brought a probe down, which puts it in its place at the end.
    private const double SettleSeconds = 10;

    private SpawnedActorChannels<LandedProbeView> _probes = new(probeChannels);
    private SpawnedActorChannels<LandedProbeMotion> _motions = new(motionChannels);

    // The probes this client got a second time, at their place, because it refused the actor that lands them.
    private HashSet<int> _replaced = [];

    /// <inheritdoc />
    public override int Ready => _probes.Ready;

    /// <inheritdoc />
    public override bool ChannelFailed(IPlayerChannelsContext player, int channel) => _probes.Failed(channel) || _motions.Failed(channel);

    /// <inheritdoc />
    protected override HuskStates? States(RaidWorld raid) => raid.LandedProbes?.States;

    /// <inheritdoc />
    protected override IWreckNames? Names(RaidWorld raid) => raid.LandedProbeCatalog;

    /// <inheritdoc />
    protected override bool Has(IPlayerChannelsContext player, int husk) => player.Phase == DeliveryPhase.Possessed && _probes.Has(husk) && player.Raid.LandedProbes?.Stands(husk) == true;

    /// <inheritdoc />
    protected override void Show(IPlayerChannelsContext player, ReliableSender sender, int husk, HuskView view)
    {
        if (player.Raid is not { LandedProbes: { } probes, LandedProbeCatalog: { } catalog })
        {
            return;
        }

        LandedProbeMoment? moment = probes.Get(husk);
        LandedProbeView? shown = moment is { } there ? new LandedProbeView(view, there.State) : null;
        if (_motions.Refused(husk) && moment is { State: not LandedProbeState.Landing } && !_replaced.Contains(husk))
        {
            // It hangs far above its place on this client: once it is gone there, it is spawned again where it landed.
            shown = null;
            if (!_probes.HasChannel(husk))
            {
                _replaced.Add(husk);
            }
        }

        _probes.Service(sender, catalog, husk, shown);

        // An open probe stays where it is, so nothing has to move it once it is down.
        bool moves = moment is { } now && (now.State != LandedProbeState.Breached || player.Raid.WorldSeconds(player.Raid.Clock()) < probes.LandsAt(husk, now) + SettleSeconds)
            && (_motions.HasChannel(husk) || _probes.Has(husk));
        _motions.Service(sender, catalog, husk, moves ? new LandedProbeMotion(moment!.Value.DescendsAt, moment.Value.LiftsOffAt) : null);
    }

    /// <inheritdoc />
    protected override void CopyChannels()
    {
        _probes = _probes.Copy();
        _motions = _motions.Copy();
        _replaced = [.. _replaced];
    }
}
