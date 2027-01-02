using System.Globalization;
using Ares.Common.Game.Content;
using Ares.Common.Game.Quests;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

/// <summary><c>feats.json</c> in a content folder.</summary>
public sealed class FeatContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-feats-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(0, "Monday", "2026-12-30T12:00Z", "2026-12-31T00:00Z", "2027-01-04T00:00Z")]
    [InlineData(0, "Monday", "2027-01-04T00:00Z", "2027-01-05T00:00Z", "2027-01-11T00:00Z")]
    [InlineData(0, "Monday", "2027-01-03T23:59Z", "2027-01-04T00:00Z", "2027-01-04T00:00Z")]
    [InlineData(13, "tuesday", "2026-12-30T12:59Z", "2026-12-30T13:00Z", "2027-01-05T13:00Z")]
    [InlineData(13, "Wednesday", "2026-12-30T12:59Z", "2026-12-30T13:00Z", "2026-12-30T13:00Z")]
    [InlineData(13, "Wednesday", "2026-12-30T14:30+01:00", "2026-12-31T13:00Z", "2027-01-06T13:00Z")]
    public void A_day_and_a_week_end_at_the_hour_of_the_file(int hour, string weekday, string now, string day, string week)
    {
        FeatContent feats = Load(hour, weekday);

        Assert.Equal((At(day), At(week)), (feats.DayEnds(Time(now)), feats.WeekEnds(Time(now))));
        return;

        static DateTimeOffset Time(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
        static long At(string text) => Time(text).ToUnixTimeSeconds();
    }

    [Fact]
    public void The_shipped_feats_have_three_tiers_and_three_milestones()
    {
        FeatContent feats = ShippedContent.Value.Feats;

        Assert.True(feats.Enabled);
        Assert.Equal([("Easy", 13), ("Medium", 13), ("Hard", 10)], feats.Tiers.Select(tier => (tier[0].Description.Tags![0], tier.Count)));
        Assert.Equal([4, 8, 12], feats.Milestones.Select(milestone => milestone.Root.Action!.Amount));
        Assert.Equal((36, 1), (feats.Daily.Count, feats.WeeklyItems.Count));
        // The menu shows the first reward as the points of the pass, and the amount of the second as stars.
        Assert.All(feats.Daily, feat => Assert.Equal(2, feat.Description.CompleteRewardPackage.RewardedItems!.Count));
        Assert.Single(feats.All.Select(feat => feat.Description.CompleteRewardPackage.RewardedItems![0].GameAssetId).Distinct());
        Assert.All(feats.Daily, feat => Assert.Contains(feat.Description.CompleteRewardPackage.RewardedItems![1].GameAssetId, feats.WeeklyItems));
    }

    [Fact]
    public void A_contradictory_file_is_refused()
    {
        QuestDescription feat = Feat(1);
        QuestDescription milestone = Feat(2) with { Cadence = QuestCadences.Weekly };
        Refused("resetHour", [], [], hour: 24);
        Refused("weeklyResetDay", [], [], weekday: "Someday");
        Refused("weeklyResetDay", [], [], weekday: "1");
        Refused("cadence", [milestone], []);
        Refused("cadence", [], [feat]);
        Refused("tag", [feat with { Tags = null }], []);
        Refused("twice", [feat, feat], []);
        Refused(AresContent.QuestsFile, [Feat(7)], []);
        Refused("notCounted", [], [milestone with { QuestObjectiveNodes = [milestone.QuestObjectiveNodes[0] with { NotCounted = true }] }]);
        Refused(QuestActionTypes.Deliver, [TestQuests.Feat(1, "Easy", TestQuests.Goal(10, QuestActionTypes.Deliver, 1, (QuestParameters.Item, "77")), TestQuests.Reward())], []);
        Refused("completeRewardPackage", [feat with { AcceptRewardPackage = TestQuests.Reward((1, 1)) }], []);
    }

    private static QuestDescription Feat(int id) => TestQuests.Feat(id, "Easy", TestQuests.Goal(id * 10, QuestActionTypes.Ping), TestQuests.Reward((1, 1)));

    private FeatContent Load(int hour, string weekday)
    {
        ShippedContent.CopyTo(_directory);
        TestQuests.Write(_directory);
        TestQuests.WriteFeats(_directory, [], [], resetHour: hour, weeklyResetDay: weekday);
        return AresContent.Load(_directory).Feats;
    }

    private void Refused(string problem, IReadOnlyList<QuestDescription> feats, IReadOnlyList<QuestDescription> milestones, int hour = 0, string weekday = "Monday")
    {
        ShippedContent.CopyTo(_directory);
        TestQuests.Write(_directory, TestQuests.Quest(7, [], TestQuests.Goal(71, QuestActionTypes.Ping)));
        TestQuests.WriteFeats(_directory, feats, milestones, resetHour: hour, weeklyResetDay: weekday);
        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.FeatsFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }
}
