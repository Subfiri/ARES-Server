using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// Which feats a player has, and how far they are. The feats of a day are drawn once and saved with the player; the ones the
/// next day brings have other instance ids, also when a feat comes again, since the game reads a quest's end only once.
/// </summary>
internal sealed class FeatBook(FeatContent content)
{
    private readonly QuestBook _quests = new(content.All);
    private readonly Dictionary<int, QuestDefinition> _byId = content.All.ToDictionary(feat => feat.Id);

    /// <summary>
    /// The feats the player has at <paramref name="now"/>: <paramref name="had"/> itself while its day and week last, else with
    /// new feats, milestones or both.
    /// </summary>
    internal PlayerFeats? At(long userId, PlayerFeats? had, DateTimeOffset now, string etag)
    {
        if (!content.Enabled)
        {
            return had;
        }

        (long day, long week) = (content.DayEnds(now), content.WeekEnds(now));
        PlayerFeats feats = had ?? new PlayerFeats(0, 0, [], []);
        PlayerFeats today = feats.DayEnds == day ? feats : new PlayerFeats(day, feats.WeekEnds, [], feats.Milestones);
        return WithMilestones(WithDaily(userId, today.WeekEnds == week ? today : today with { WeekEnds = week, Milestones = [] }, now, etag), now, etag);
    }

    /// <summary><paramref name="feats"/> with another feat of the same tier in place of <paramref name="old"/>, or null when the tier has no other.</summary>
    internal PlayerFeats? Swapped(long userId, PlayerFeats feats, PlayerQuestState old, DateTimeOffset now, string etag)
    {
        QuestDefinition[] others = [.. (content.Tiers.FirstOrDefault(tier => tier.Any(feat => feat.Id == old.QuestId)) ?? []).Where(feat => feat.Id != old.QuestId)];
        PlayerFeats next = feats with { Seen = [.. feats.Seen, old.QuestId] };
        return others.Length == 0 ? null : next with { Daily = [.. feats.Daily.Select(feat => feat == old ? New(Draw(userId, next, others), now, etag) : feat)] };
    }

    /// <summary>The definition of a feat or milestone, or null when the content no longer has it.</summary>
    internal QuestDefinition? Definition(int id) => _byId.GetValueOrDefault(id);

    /// <summary>The player's feat with instance id <paramref name="instanceId"/>, or null. Milestones have none to find.</summary>
    internal static PlayerQuestState? Find(long userId, PlayerFeats? feats, string? instanceId) =>
        feats?.Daily.FirstOrDefault(feat => string.Equals(InstanceId(userId, feats.DayEnds, feat.QuestId), instanceId, StringComparison.OrdinalIgnoreCase));

    /// <summary>The player's feats and milestones as the client gets them.</summary>
    internal IReadOnlyList<QuestState> Project(long userId, PlayerFeats? feats)
    {
        return Current(feats) is not { } current ? [] :
        [
            .. current.Daily.SelectMany(feat => Projected(feat, current.DayEnds)),
            .. current.Milestones.SelectMany(milestone => Projected(milestone, current.WeekEnds)),
        ];

        IEnumerable<QuestState> Projected(PlayerQuestState feat, long ends) => Definition(feat.QuestId) is not { } quest ? [] :
        [
            new QuestState(feat.QuestId, InstanceId(userId, ends, feat.QuestId), feat.State,
                [.. feat.Goals.Where(goal => quest.Goals.ContainsKey(goal.GoalId)).Select(goal => new QuestObjectiveState(goal.Amount, goal.GoalId))],
                [], feat.ETag, ends, feat.UpdatedAt),
        ];
    }

    /// <summary>What the client hears of the feats and milestones it has in <paramref name="after"/> and did not have in <paramref name="before"/>.</summary>
    internal IReadOnlyList<CreatedQuest> Created(long userId, PlayerFeats? before, PlayerFeats? after)
    {
        HashSet<string> known = [.. Project(userId, before).Select(feat => feat.InstanceId)];
        return [.. Project(userId, after).Where(feat => !known.Contains(feat.InstanceId))
            .Select(feat => new CreatedQuest(feat.InstanceId, feat.GameAssetId, feat.State, feat.ETag, feat.ExpiresAt, feat.UpdatedAt))];
    }

    /// <summary>The feats and milestones as the player takes them into a raid.</summary>
    internal IReadOnlyList<AcceptedQuest> Accepted(PlayerFeats? feats) => Current(feats) is { } current ? _quests.Accepted([.. current.Daily, .. current.Milestones]) : [];

    /// <summary>The items the player's milestones and feats want them to own.</summary>
    internal IReadOnlySet<long> WantedItems(PlayerFeats? feats) => Current(feats) is { } current ? _quests.WantedItems([.. current.Daily, .. current.Milestones]) : new HashSet<long>();

    /// <summary>The player's feats after a raid, those that are done not yet completed.</summary>
    internal IReadOnlyList<PlayerQuestState> WithProgress(IReadOnlyList<PlayerQuestState> daily, IReadOnlyList<QuestProgress> progress, string etag, long updatedAt) =>
        _quests.WithProgress(daily, progress, etag, updatedAt);

    // Content that changed within the day or the week replaces only what it no longer has: nothing may be paid a second time.
    private PlayerFeats WithDaily(long userId, PlayerFeats had, DateTimeOffset now, string etag)
    {
        PlayerQuestState?[] kept = [.. content.Tiers.Select(tier => had.Daily.FirstOrDefault(feat => tier.Any(quest => quest.Id == feat.QuestId)))];
        if (!kept.Contains(null) && kept.Length == had.Daily.Count)
        {
            return had;
        }

        PlayerFeats feats = had with { Seen = [.. had.Seen, .. had.Daily.Where(feat => !kept.Contains(feat)).Select(feat => feat.QuestId)] };
        return feats with { Daily = [.. content.Tiers.Select((tier, index) => kept[index] ?? New(Draw(userId, feats, tier), now, etag))] };
    }

    private PlayerFeats WithMilestones(PlayerFeats had, DateTimeOffset now, string etag) =>
        had.Milestones.Select(milestone => milestone.QuestId).SequenceEqual(content.Milestones.Select(milestone => milestone.Id)) ? had
            : had with { Milestones = [.. content.Milestones.Select(quest => had.Milestones.FirstOrDefault(milestone => milestone.QuestId == quest.Id) ?? New(quest, now, etag))] };

    private PlayerFeats? Current(PlayerFeats? feats) => content.Enabled ? feats : null;

    private static PlayerQuestState New(QuestDefinition feat, DateTimeOffset now, string etag) =>
        new(feat.Id, QuestStatuses.Accepted, [], etag, now.ToUnixTimeMilliseconds());

    // One number for the player's day picks the feat in every tier, so the same day gives the same feats; each swap makes another number.
    private static QuestDefinition Draw(long userId, PlayerFeats feats, IReadOnlyList<QuestDefinition> tier)
    {
        QuestDefinition[] fresh = [.. tier.Where(feat => !feats.Seen.Contains(feat.Id))];
        IReadOnlyList<QuestDefinition> pool = fresh.Length > 0 ? fresh : tier;
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{userId}/{feats.DayEnds}/{feats.Seen.Count}")));
        return pool[(int)(BinaryPrimitives.ReadUInt64LittleEndian(hash) % (ulong)pool.Count)];
    }

    private static string InstanceId(long userId, long ends, int feat) =>
        InventoryProjection.StructuralId(userId, string.Create(CultureInfo.InvariantCulture, $"feats/{ends}/{feat}"));
}
