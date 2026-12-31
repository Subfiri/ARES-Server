using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The announcements of the time left in the raid and of the extraction points about to shut down, each made as the time
/// players see passes it, and the list of the times they shut down.
/// </summary>
public sealed partial class PlayerChannels
{
    // The exports the announcements need, once queued: their component and the shutdown warnings' sound.
    private ReliableKey[]? _announcementsKeys;

    // The time left when this client was last serviced, null before the first time: a client that gets here late is not
    // told of the times already passed.
    private double? _timeLeftSeen;
    private StageTimeAnnouncement? _announcement;
    private ExtractionPointShutdown? _shutdownWarning;

    // How many of the Hidden Bunker's announcements are behind this client, null before the first time: a late one gets
    // only what is announced from then on.
    private int? _bunkerAnnounced;

    private ReliableKey? _shutdownTimesKey;
    private bool _shutdownTimesSent;

    // Announces the time left and warns of a shutdown once the time left passes them, the latest one if it
    // passed several at once. Dead players are told nothing, nor is a new player in their first raid, which shows no time left.
    private void ServiceTimeAnnouncements(ReliableSender sender, double now)
    {
        if (_raid.IsOnboarding)
        {
            return;
        }

        double timeLeft = _raid.Timer.DisplayedTimeLeft(now);
        if (_timeLeftSeen is { } seen)
        {
            _announcement = StageTimeAnnouncements.All.LastOrDefault(announcement => announcement.TimeLeft < seen && announcement.TimeLeft >= timeLeft) ?? _announcement;
            _shutdownWarning = _raid.Shutdowns.Warning(seen, timeLeft) ?? _shutdownWarning;
        }

        _timeLeftSeen = timeLeft;
        if (_member.Vitals.IsDead)
        {
            (_announcement, _shutdownWarning) = (null, null);
        }

        BunkerDirection?[] bunker = NewBunkerAnnouncements();
        if (_announcement is null && _shutdownWarning is null && bunker.Length == 0)
        {
            return;
        }

        _announcementsKeys ??=
        [
            sender.Queue(Bunches.Exports(_raid.State.AnnouncementsExports(_player), [_player.Announcements])),
            .. _raid.ShutdownSound == 0 ? (ReliableKey[])[] : [sender.Queue(Bunches.Exports(_raid.Imports.Exports, [_raid.ShutdownSound]))],
        ];
        if (Array.Exists(_announcementsKeys, sender.Pending))
        {
            return;
        }

        if (_announcement is { } time)
        {
            sender.Queue(Bunches.Actor(ChannelLayout.Controller, _raid.State.StageTimeAnnounced(_player, time).Write));
        }

        if (_shutdownWarning is { } shutdown)
        {
            sender.Queue(Bunches.Actor(ChannelLayout.Controller, _raid.State.ShutdownWarned(_player, shutdown, _raid.ShutdownSound).Write));
        }

        foreach (BunkerDirection? antenna in bunker)
        {
            sender.Queue(Bunches.Actor(ChannelLayout.Controller, _raid.State.BunkerAnnounced(_player, antenna).Write));
        }

        _bunkerAnnounced += bunker.Length;
        (_announcement, _shutdownWarning) = (null, null);
    }

    // The announcements of the Hidden Bunker this client has yet to get; a dead player gets none.
    private BunkerDirection?[] NewBunkerAnnouncements()
    {
        if (_raid.Bunker is not { } bunker)
        {
            return [];
        }

        _bunkerAnnounced = _member.Vitals.IsDead ? bunker.Announcements.Count : _bunkerAnnounced ?? bunker.Announcements.Count;
        return _bunkerAnnounced < bunker.Announcements.Count ? [.. bunker.Announcements.Skip(_bunkerAnnounced.Value)] : [];
    }

    // Gives the client the times the extraction points shut down, once it knows them.
    private void ServiceShutdownTimes(ReliableSender sender)
    {
        if (_shutdownTimesSent || _raid.Shutdowns.All.Count == 0 || !_families.Of<PlayerExtractionPoints>().Delivered())
        {
            return;
        }

        _shutdownTimesKey ??= sender.Queue(Bunches.Exports(_raid.State.ShutdownTimesExports(), [_raid.State.ShutdownInfo]));
        if (sender.Pending(_shutdownTimesKey.Value))
        {
            return;
        }

        sender.Queue(Bunches.Actor(ChannelLayout.GameState, _raid.State.ShutdownTimes(_raid.Shutdowns.All).Write));
        _shutdownTimesSent = true;
    }
}
