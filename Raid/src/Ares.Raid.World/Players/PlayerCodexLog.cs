using System.Collections.Immutable;
using Ares.Raid.Transport;
using Ares.Raid.World.Codex;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// Which texts of the Codex the player unlocked in the raid, for their own client, which announces the entry of each new one by
/// itself. What it is told at first counts as known, so a client that connects again announces nothing twice.
/// </summary>
internal sealed class PlayerCodexLog : IPlayerFamily
{
    private ReliableKey? _naming;
    private int? _shown;

    /// <inheritdoc />
    public IPlayerFamily Copy() => (PlayerCodexLog)MemberwiseClone();

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => false;

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        PlayerCodex codex = player.Member.Codex;
        if (player.Phase != DeliveryPhase.Possessed || codex.Texts.IsEmpty)
        {
            return;
        }

        (ImmutableArray<bool> found, int revision) = codex.State;
        if (_shown == revision)
        {
            return;
        }

        WorldState state = player.Raid.State;
        if (_naming is not { } naming)
        {
            _naming = sender.Queue(Bunches.Exports(state.CodexExports(player.Player), [player.Player.Codex]));
            return;
        }

        if (sender.Pending(naming))
        {
            return;
        }

        sender.Queue(Bunches.Actor(ChannelLayout.Controller, state.CodexTexts(player.Player, codex.Texts, found, first: _shown is null).Write));
        _shown = revision;
    }
}
