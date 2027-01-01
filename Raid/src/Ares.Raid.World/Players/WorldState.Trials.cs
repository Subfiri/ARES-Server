using Ares.Common.Game.Trials;
using Ares.Raid.World.Quests;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>What a player's client is told about their Trials (<see cref="PlayerTrialLog"/>).</summary>
public sealed partial class WorldState
{
    // EMasteryObjectiveAnnouncementType.Milestone.
    private const ulong StarAnnouncement = 0;

    /// <summary>Names the controller's components that say how far the player's Trials are and announce their stars.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports.</returns>
    public ObjectExports TrialExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new ObjectExports([
            new DynamicActorExport(player.Controller),
            new StableSubobjectExport(player.Announcements, player.Controller, StageTimeAnnouncements.ComponentName,
                Replication.Catalog.Class(ClassPaths.GameModeAnnouncementComponent).Checksum),
            new StableSubobjectExport(player.Trials, player.Controller, PlayerClasses.TrialComponent, Replication.Catalog.Class(ClassPaths.PioneerPlayerMasteryComponent).Checksum),
        ]);
    }

    /// <summary>How far a player's Trials are in this raid. A client reads which there are only once, so they always come in the same order.</summary>
    /// <param name="player">The player.</param>
    /// <param name="trials">The Trials.</param>
    /// <param name="first">Whether the client has none of them yet.</param>
    /// <param name="over">Whether nothing more will count.</param>
    /// <returns>The component's content.</returns>
    public StableSubobjectContent TrialAmounts(WorldPlayer player, IReadOnlyList<GoalProgress> trials, bool first, bool over)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(trials);
        Dictionary<string, object?> values = new() { [PropertyNames.ObjectiveProgresses] = trials.Select(object? (trial) => (ushort)trial.Total).ToArray() };
        if (first)
        {
            values[PropertyNames.ObjectiveMultiplier] = 1;
            values[PropertyNames.ObjectiveKeys] = trials.Select(object? (trial) => (long)trial.Goal.Id).ToArray();
        }

        if (over)
        {
            values[PropertyNames.RequestedFinalizePlayer] = true;
        }

        return new StableSubobjectContent(player.Trials, Replication.Encode(ClassPaths.PioneerPlayerMasteryComponent, values));
    }

    /// <summary>Announces that a player reached stars of a Trial.</summary>
    /// <param name="player">The player.</param>
    /// <param name="trial">The Trial.</param>
    /// <param name="stars">How many they have in this raid.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent StarsAnnounced(WorldPlayer player, int trial, int stars)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.Announcements, Replication.Calls().Call(ClassPaths.GameModeAnnouncementComponent,
            FunctionNames.ClientOnMasteryObjectiveAnnouncement, new Dictionary<string, object?>
            {
                [PropertyNames.AnnouncementData] = new Dictionary<string, object?>
                {
                    [PropertyNames.ObjectiveLocalizationKey] = TrialTexts.Description(trial),
                    [PropertyNames.Type] = StarAnnouncement,
                    [PropertyNames.PreviousHighscore] = 0,
                    [PropertyNames.MilestoneReached] = stars,
                },
            }, RpcDirection.Client));
    }
}
