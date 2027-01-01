using Ares.Common.Game.Content;
using Ares.Common.Game.Experience;
using Ares.Common.Game.Trials;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Content;

/// <summary>
/// The level groups Host serves and where a player stands in them: the player level, which follows from the player's total
/// experience, raids played, which ARES serves without rewards, and the rooms of the Outpost. A player level gives skill points, and one opens the Trials. The
/// client only lists them as the level's reward: there is nothing to claim, since a player's points follow from the experience.
/// </summary>
public sealed class LevelTracks
{
    /// <summary>The largest amount of a tracking item, and so the most experience a player can have.</summary>
    public const long MaximumAmount = int.MaxValue;

    /// <summary>The raids after which the client no longer takes a player for a new one.</summary>
    public const long FewRaids = 4;

    private const int RoundsPlayedGroupId = 1000004;
    private const int PlayerLevelGroupId = 1000005;

    private readonly ExperienceLevels _levels;
    private readonly OutpostContent? _outpost;

    /// <summary>Builds the level groups.</summary>
    /// <param name="levels">The player level curve.</param>
    /// <param name="experienceItemAssetId">Asset id of the experience item, by which the client finds the player level group.</param>
    /// <param name="playerLevelReward">What each player level gives.</param>
<<<<<<< HEAD
    /// <param name="outpost">The Outpost, whose rooms are counted; optional in synthetic tests.</param>
    public LevelTracks(ExperienceLevels levels, long experienceItemAssetId, OfferRewardPackage playerLevelReward, OutpostContent? outpost = null)
=======
    /// <param name="outpost">The Outpost, whose rooms are counted.</param>
    /// <param name="trials">The Trials, which one level opens.</param>
    public LevelTracks(ExperienceLevels levels, long experienceItemAssetId, OfferRewardPackage playerLevelReward, OutpostContent outpost, TrialContent trials)
>>>>>>> origin/pr-949
    {
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(experienceItemAssetId);
        ArgumentNullException.ThrowIfNull(playerLevelReward);
        OfferRewardPackage opening = trials is not null
            ? new([.. playerLevelReward.RewardedItems, new OfferRewardedItem(trials.UnlockItem.GameAssetId, 1, 1.0, [], "", 0, HideInUi: false)])
            : playerLevelReward;
        _levels = levels;
        _outpost = outpost;
        ExperienceItemAssetId = experienceItemAssetId;
        List<LevelGroup> groups =
        [
            Group(RoundsPlayedGroupId, "Local progression 1", SyncedLevelTrackingItems.RoundsPlayed, [new LevelDefinition(1, RoundsPlayedGroupId, 0, 0, new OfferRewardPackage([]))]),
            Group(PlayerLevelGroupId, "Player level", experienceItemAssetId,
            [
                .. levels.Totals.Select((total, index) =>
                    new LevelDefinition(index + 1, PlayerLevelGroupId, total, index == 0 ? total : total - levels.Totals[index - 1],
                        trials is { Enabled: true } && index + 1 == trials.Level ? opening : playerLevelReward)),
            ]),
        ];
        if (outpost is not null)
        {
            groups.Add(Group(outpost.LevelGroupId, "Outpost rooms", outpost.RoomCounterAssetId,
            [
                .. outpost.Levels.Select((level, index) => new LevelDefinition(index + 1, outpost.LevelGroupId, level.Rooms, index == 0 ? level.Rooms : level.Rooms - outpost.Levels[index - 1].Rooms,
                    new OfferRewardPackage([.. level.Rewards.Select(reward => new OfferRewardedItem(reward, 1, 1.0, [], "", 0, HideInUi: false))]))),
            ]));
        }

        Groups = groups;
    }

    /// <summary>Asset id of the item whose owned amount is a player's total experience.</summary>
    public long ExperienceItemAssetId { get; }

    /// <summary>The level groups, in serving order.</summary>
    public IReadOnlyList<LevelGroup> Groups { get; }

    /// <summary>The state of every level group for a player with <paramref name="experience"/> in total, <paramref name="raidsPlayed"/> raids and <paramref name="rooms"/> rooms in the Outpost.</summary>
    public IReadOnlyList<LevelState> States(long experience, long raidsPlayed, int rooms = 0)
    {
        long safeXp = Math.Clamp(experience, 0, MaximumAmount);
        long safeRaids = Math.Max(0, raidsPlayed);
        int safeRooms = Math.Max(0, rooms);
        List<LevelState> states =
        [
            new(RoundsPlayedGroupId, 1, safeRaids, []),
            new(PlayerLevelGroupId, _levels.At(safeXp), safeXp, []),
        ];
        if (_outpost is not null)
        {
            states.Add(new(_outpost.LevelGroupId, _outpost.Levels.Count(level => level.Rooms <= safeRooms), safeRooms, []));
        }

        return states;
    }

    /// <summary>The last player level.</summary>
    public int LastPlayerLevel => _levels.Totals.Length;

    /// <summary>The total experience at which a player reaches a level.</summary>
    /// <param name="level">The level: 0 for a player who has not reached level 1, up to <see cref="LastPlayerLevel"/>.</param>
    /// <returns>The total.</returns>
    public long ExperienceAt(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, LastPlayerLevel);
        return level == 0 ? 0 : _levels.Totals[level - 1];
    }

    /// <summary>The player level <paramref name="experience"/> in total reaches, and the total the next one needs (null at the last level).</summary>
    public (int Level, long? NextTotal) PlayerLevel(long experience)
    {
        long safeXp = Math.Clamp(experience, 0, MaximumAmount);
        int level = _levels.At(safeXp);
        return (level, level < _levels.Totals.Length ? _levels.Totals[level] : null);
    }

    private static LevelGroup Group(int id, string name, long trackingItem, IReadOnlyList<LevelDefinition> levels) =>
        new(id, name, trackingItem, trackingItem, new UnknownTrackingPlayerStat(), levels);
}
