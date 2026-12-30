using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Players;

/// <summary>
/// The ziplines raiders put up as one player sees them, and the player's rides on them. Every client gets every one, wherever it
/// is: the near anchor first, then the far one, and the line once it has both. The client rides a line it presses on its own.
/// </summary>
internal sealed class PlayerPlacedZiplines : IUsableFamily
{
    private SpawnedActorChannels<DeployPlacement> _starts;
    private SpawnedActorChannels<DeployPlacement> _ends;
    private SpawnedActorChannels<ZiplineSpan> _lines;

    /// <summary>Creates the zipline channels of a connection that has sent nothing yet.</summary>
    /// <param name="channels">Their channels in the connection's layout: as many for the near anchors as for the far ones and for the lines.</param>
    public PlayerPlacedZiplines(ChannelRange channels)
    {
        _starts = new SpawnedActorChannels<DeployPlacement>(Part(0));
        _ends = new SpawnedActorChannels<DeployPlacement>(Part(1));
        _lines = new SpawnedActorChannels<ZiplineSpan>(Part(2));
        return;

        ChannelRange Part(int part) => new(channels.Channel(part * ChannelLayout.MostPlacedZiplines), ChannelLayout.MostPlacedZiplines);
    }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerPlacedZiplines copy = (PlayerPlacedZiplines)MemberwiseClone();
        copy._starts = _starts.Copy();
        copy._ends = _ends.Copy();
        copy._lines = _lines.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _starts.Failed(channel) || _ends.Failed(channel) || _lines.Failed(channel);

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (player.Raid.PlacedZiplineOf(request.Target) is not { } zipline)
        {
            return false;
        }

        if (repeated || (request.Request & PendulumInput.PressRequest) == 0 || zipline.Gone || !_lines.Has(zipline.Index))
        {
            return true;
        }

        player.RideZipline(request.Frame, zipline.Line);
        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => player.Raid.PlacedZiplineOf(target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        WorldPlacedZiplines ziplines = player.Raid.PlacedZiplines;
        if (ziplines.All.Count == 0)
        {
            return;
        }

        PlacedZiplineBunches bunches = player.Raid.PlacedZiplineBunches;
        RaidPlacedZipline[] live = [.. ziplines.Live];

        // A line goes before the anchors it hangs on.
        int[] there = [.. live.Select(zipline => zipline.Index)];
        _lines.CloseOthers(sender, bunches.Lines, there);
        int[] anchored = [.. there, .. ziplines.All.Where(zipline => zipline.Gone && _lines.HasChannel(zipline.Index)).Select(zipline => zipline.Index)];
        _starts.CloseOthers(sender, bunches.Starts, anchored);
        _ends.CloseOthers(sender, bunches.Ends, anchored);
        foreach (RaidPlacedZipline zipline in live)
        {
            int index = zipline.Index;
            ZiplineSpan span = zipline.Place.Span;
            bool stands = zipline.Phase == PlacedZiplinePhase.Standing;
            _starts.Service(sender, bunches.Starts, index, span.Start);
            _ends.Service(sender, bunches.Ends, index, stands ? span.End : null);
            _lines.Service(sender, bunches.Lines, index, stands && _starts.Has(index) && _ends.Has(index) ? span : null);
        }
    }
}
