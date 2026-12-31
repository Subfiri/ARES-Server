using System.Text.Json.Serialization;
using Ares.Common.Game.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Game.Quests;

/// <summary>
/// The feats (<see cref="AresContent.FeatsFile"/>): small quests every player has a few of for a day, one of each tier, and the
/// milestones of the week, which ask for the points feats give. Players neither accept nor hand them in: both run from the
/// moment the player gets them and pay after the raid that finished them.
/// </summary>
public sealed class FeatContent
{
    private const int HoursPerDay = 24;
    private const int DaysPerWeek = 7;

    private readonly int _resetHour;
    private readonly DayOfWeek _weeklyResetDay;

    internal FeatContent(FeatsDocument file, QuestTexts texts, IReadOnlyList<QuestDefinition> quests, Func<string, AresContentException> invalid)
    {
        if (file.ResetHour is < 0 or >= HoursPerDay)
        {
            throw invalid($"resetHour must be 0 to {HoursPerDay - 1}");
        }

        if (!Enum.TryParse(file.WeeklyResetDay, ignoreCase: true, out _weeklyResetDay) || !Enum.IsDefined(_weeklyResetDay) || int.TryParse(file.WeeklyResetDay, out _))
        {
            throw invalid($"weeklyResetDay must be a day of the week in English, such as {nameof(DayOfWeek.Monday)}");
        }

        if (file.Rerolls < 0)
        {
            throw invalid("rerolls must be zero or more");
        }

        _resetHour = file.ResetHour;
        Enabled = file.Enabled;
        Rerolls = file.Rerolls;
        Currencies = file.Currencies;
        All = QuestContent.Resolve([.. file.Feats, .. file.Milestones], texts, invalid);
        Daily = [.. All.Take(file.Feats.Count)];
        Milestones = [.. All.Skip(file.Feats.Count)];
        Check(Daily, QuestCadences.Daily, invalid);
        Check(Milestones, QuestCadences.Weekly, invalid);
        if (Daily.FirstOrDefault(feat => feat.Description.Tags is not [_]) is { } untagged)
        {
            throw invalid($"feat {untagged.Id} must have one tag, its tier");
        }

        if (Milestones.FirstOrDefault(milestone => milestone.Goals.Values.Any(goal => goal.NotCounted)) is { } uncounted)
        {
            throw invalid($"milestone {uncounted.Id} has a goal marked notCounted, but every player gets every milestone");
        }

        HashSet<int> known = [.. quests.Select(quest => quest.Id)];
        HashSet<int> goals = [.. quests.SelectMany(quest => quest.Goals.Keys)];
        if (All.FirstOrDefault(feat => known.Contains(feat.Id) || feat.Goals.Keys.Any(goals.Contains)) is { } shared)
        {
            throw invalid($"defines {shared.Id}, but its id or the id of its goal is in {AresContent.QuestsFile} too");
        }

        Tiers = [.. Daily.GroupBy(feat => feat.Description.Tags![0]).Select(IReadOnlyList<QuestDefinition> (tier) => [.. tier.Where(feat => feat.Goals.Values.All(goal => !goal.NotCounted))])
            .Where(tier => tier.Count > 0)];
        WeeklyItems = Milestones.SelectMany(milestone => milestone.Goals.Values).Select(goal => goal.Action).OfType<QuestAction>()
            .Where(action => action.CountsOwnedItems).Select(action => action.Number(QuestParameters.Item)).ToHashSet();
    }

    /// <summary>Whether players get feats and milestones.</summary>
    public bool Enabled { get; }

    /// <summary>How many of the day's feats a player may swap for others, a day.</summary>
    public int Rerolls { get; }

    /// <summary>Technical names of the currencies feats give, which nothing else defines.</summary>
    public IReadOnlyList<string> Currencies { get; }

    /// <summary>Every feat, also those no player gets.</summary>
    public IReadOnlyList<QuestDefinition> Daily { get; }

    /// <summary>The milestones, in the order they are paid.</summary>
    public IReadOnlyList<QuestDefinition> Milestones { get; }

    /// <summary>The feats and the milestones.</summary>
    public IReadOnlyList<QuestDefinition> All { get; }

    /// <summary>The feats players get, by tier: one of each a day. Those with a goal raids can't count are left out.</summary>
    public IReadOnlyList<IReadOnlyList<QuestDefinition>> Tiers { get; }

    /// <summary>Asset ids of the items the milestones count. The player loses them when the week changes.</summary>
    public IReadOnlySet<long> WeeklyItems { get; }

    /// <summary>When the feats of the day <paramref name="now"/> lies in make way for new ones, in Unix seconds.</summary>
    public long DayEnds(DateTimeOffset now) => NextReset(now).ToUnixTimeSeconds();

    /// <summary>When the milestones of the week <paramref name="now"/> lies in start over, in Unix seconds.</summary>
    public long WeekEnds(DateTimeOffset now)
    {
        DateTimeOffset reset = NextReset(now);
        return reset.AddDays((_weeklyResetDay - reset.DayOfWeek + DaysPerWeek) % DaysPerWeek).ToUnixTimeSeconds();
    }

    private DateTimeOffset NextReset(DateTimeOffset now)
    {
        DateTimeOffset today = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero).AddHours(_resetHour);
        return now < today ? today : today.AddDays(1);
    }

    private static void Check(IReadOnlyList<QuestDefinition> feats, string cadence, Func<string, AresContentException> invalid)
    {
        if (feats.FirstOrDefault(feat => feat.Description.Cadence != cadence || feat.IsHidden || feat.Prerequisites.Any()) is { } wrong)
        {
            throw invalid($"{wrong.Id} must have the cadence {cadence} and be neither hidden nor behind another quest");
        }

        if (feats.FirstOrDefault(feat => feat.Goals.Values.Any(goal => goal.Action?.Type == QuestActionTypes.Deliver)) is { } delivery)
        {
            throw invalid($"{delivery.Id} has a {QuestActionTypes.Deliver} goal, but nobody hands in feats");
        }

        if (feats.FirstOrDefault(feat => feat.Description.AcceptRewardPackage.RewardedItems is [_, ..] || feat.Description.OptionalsCompleteRewardPackage is not null) is { } early)
        {
            throw invalid($"{early.Id} may only give a completeRewardPackage");
        }
    }
}

/// <summary>The feats file.</summary>
/// <param name="Enabled">Whether players get feats.</param>
/// <param name="ResetHour">The hour of the day, in UTC, at which feats and milestones change.</param>
/// <param name="WeeklyResetDay">The day of the week on which the milestones start over.</param>
/// <param name="Rerolls">How many feats a player may swap a day.</param>
/// <param name="Currencies">Technical names of the currencies feats give.</param>
/// <param name="Feats">The feats, each tagged with its tier.</param>
/// <param name="Milestones">The milestones.</param>
internal sealed record FeatsDocument(
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("resetHour")] int ResetHour,
    [property: JsonPropertyName("weeklyResetDay")] string WeeklyResetDay,
    [property: JsonPropertyName("rerolls")] int Rerolls,
    [property: JsonPropertyName("currencies")] IReadOnlyList<string> Currencies,
    [property: JsonPropertyName("feats")] IReadOnlyList<QuestDescription?> Feats,
    [property: JsonPropertyName("milestones")] IReadOnlyList<QuestDescription?> Milestones);
