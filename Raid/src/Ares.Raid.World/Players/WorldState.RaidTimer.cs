using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>The raid's session timer in the game state, and the announcements of the time left.</summary>
public sealed partial class WorldState
{
    private const string StageTimeLeft = $"{PropertyNames.StageInfo}.{PropertyNames.TimeLeft}";
    private const string StageGraceTime = $"{PropertyNames.StageInfo}.{PropertyNames.GraceTime}";
    private const string StageTags = $"{PropertyNames.StageInfo}.{PropertyNames.Tags}";

    // The timer of a raid that has not started: the game state's channel opens with it, and the updates move it on. Clients do not show
    // a hidden one.
    private static Dictionary<string, object?> Stage(RaidTimer timer, bool hidden)
    {
        Dictionary<string, object?> stage = new()
        {
            [StageTimeLeft] = timer.Length,
            [StageGraceTime] = timer.GracePeriod,
            [PropertyNames.StartStageTimer] = timer.Length,
            [PropertyNames.CurrentStageTimer] = timer.Length,
        };
        if (hidden)
        {
            stage[StageTags] = new GameplayTagContainer([new GameplayTag(RaidProtocol.HiddenTimerTag)]);
        }

        return stage;
    }

    /// <summary>
    /// The game state's times: the world time, from which clients derive the server's clock, and the time left in the raid,
    /// which their HUD and map show without the grace period.
    /// </summary>
    /// <param name="seconds">The raid's world time in seconds.</param>
    /// <param name="timeLeft">Seconds until the raid ends, grace period included (<see cref="RaidTimer.TimeLeft"/>).</param>
    /// <returns>The game state content.</returns>
    public ActorContentBlock WorldTime(double seconds, double timeLeft) =>
        Replication.Encode(GameState.ClassPath, new Dictionary<string, object?>
        {
            [PropertyNames.ReplicatedWorldTimeSecondsDouble] = seconds,
            [StageTimeLeft] = timeLeft,
            [PropertyNames.CurrentStageTimer] = timeLeft,
        }, Objects([]));

    /// <summary>Names the controller's announcement component.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports.</returns>
    public ObjectExports AnnouncementsExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new ObjectExports([
            new DynamicActorExport(player.Controller),
            new StableSubobjectExport(player.Announcements, player.Controller, StageTimeAnnouncements.ComponentName,
                Replication.Catalog.Class(ClassPaths.GameModeAnnouncementComponent).Checksum),
        ]);
    }

    /// <summary>Announces the time left in the raid to a player: their client shows it and plays its voice line.</summary>
    /// <param name="player">The player.</param>
    /// <param name="announcement">The announcement.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent StageTimeAnnounced(WorldPlayer player, StageTimeAnnouncement announcement)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(announcement);
        return new StableSubobjectContent(player.Announcements, Replication.Calls().Call(ClassPaths.GameModeAnnouncementComponent,
            FunctionNames.ClientOnStageTimeAnnouncement, new Dictionary<string, object?>
            {
                [PropertyNames.Data] = new Dictionary<string, object?>
                {
                    [PropertyNames.Format] = StageTimeAnnouncements.Format,
                    [PropertyNames.Timeout] = StageTimeAnnouncements.DisplaySeconds,
                    [PropertyNames.Tag] = new GameplayTag(announcement.Tag),
                    [PropertyNames.AdditionalTag] = new GameplayTag(announcement.DialogueTag),
                    [PropertyNames.Priority] = (ulong)AnnouncementPriority.Critical,
                },
            }, RpcDirection.Client));
    }
}
