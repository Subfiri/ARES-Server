using System.Reflection;
using Ares.Common.Game.Experience;
using Ares.Common.GameData;
using Ares.Raid.World.Players;
using Ares.Structs.Game;
using Ares.Structs.Game.Experience;

namespace Ares.Raid.Tests.World;

/// <summary>What one player earns, with made-up rules and assets.</summary>
public sealed class PlayerExperienceTests
{
    private static readonly string[] s_categories = [.. typeof(GameNames.Experience).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.Name != nameof(GameNames.Experience.Item)).Select(field => (string)field.GetValue(null)!)];

    private static readonly ExperienceData s_data = Data(s_categories);

    [Fact]
    public void Experience_adds_up_by_category_in_the_order_first_earned()
    {
        PlayerExperience experience = new(s_data);
        experience.Earn(ExperienceCategory.Scavenge, 200, popup: true);
        experience.Earn(ExperienceCategory.DamageRaider, 7, popup: false);
        experience.Earn(ExperienceCategory.Scavenge, 50, popup: true);
        experience.Earn(ExperienceCategory.KillArc, 0, popup: true);
        experience.Earn(ExperienceCategory.KillArc, -5, popup: true);

        Assert.Equal([Entry(ExperienceCategory.Scavenge, 250), Entry(ExperienceCategory.DamageRaider, 7)], experience.Report.Entries);
        Assert.Equal((null, 257L), (experience.Report.ExtractionBonus, experience.Report.Total));

        // One popup for each time, and only for what is shown.
        Assert.Equal([Entry(ExperienceCategory.Scavenge, 200), Entry(ExperienceCategory.Scavenge, 50)], experience.PopupsSince(0));
        Assert.Equal([Entry(ExperienceCategory.Scavenge, 50)], experience.PopupsSince(1));
        Assert.Equal(2, experience.PopupsEnd);
        Assert.Empty(experience.PopupsSince(2));
    }

    [Theory]
    [InlineData(true, 0.5, 2, 303)] // 1.5 rounds up to 2, and half of 202 comes on top.
    [InlineData(true, 0.25, 1, 302)] // 0.75 rounds up to 1, and 100.5 to 101.
    [InlineData(false, 0.5, 2, 202)]
    [InlineData(false, 0.1, 0, 200)] // 0.3 rounds down to nothing.
    public void The_end_adds_the_time_survived_and_extracting_the_bonus(bool extracted, double seconds, int survival, int total)
    {
        // 3 experience a second, a bonus of a half.
        PlayerExperience experience = new(s_data);
        experience.Earn(ExperienceCategory.Scavenge, 200, popup: true);

        ExperienceReport report = experience.Finish(seconds, extracted);

        ExperienceEntry[] survived = survival == 0 ? [] : [Entry(ExperienceCategory.TimeOnSurface, survival)];
        Assert.Equal([Entry(ExperienceCategory.Scavenge, 200), .. survived], report.Entries);
        Assert.Equal((extracted ? 0.5 : null, total), (report.ExtractionBonus, report.Total));
    }

    [Theory]
    [InlineData(true, 330)] // A half for extracting and 15%, both of 200.
    [InlineData(false, 230)]
    public void A_players_Expeditions_add_their_share_to_what_was_earned(bool extracted, int total)
    {
        PlayerExperience experience = new(s_data) { ExpeditionBonus = 0.15 };
        experience.Earn(ExperienceCategory.Scavenge, 200, popup: true);

        ExperienceReport report = experience.Finish(0, extracted);

        Assert.Equal((extracted ? 0.5 : null, 0.15, total), (report.ExtractionBonus, report.ExpeditionBonus, report.Total));
        Assert.Null(new PlayerExperience(s_data) { Earns = false, ExpeditionBonus = 0.15 }.Finish(1, extracted).ExpeditionBonus);
    }

    [Fact]
    public void Nothing_is_earned_after_the_end()
    {
        PlayerExperience experience = new(s_data);
        ExperienceReport report = experience.Finish(10, extracted: true);
        int popups = experience.PopupsEnd;

        experience.Earn(ExperienceCategory.KillArc, 100, popup: true);

        Assert.Same(report, experience.Finish(1000, extracted: false));
        Assert.Same(report, experience.Report);
        Assert.Equal((45L, popups), (report.Total, experience.PopupsEnd));
    }

    [Fact]
    public void A_category_never_overflows()
    {
        PlayerExperience experience = new(s_data);
        experience.Earn(ExperienceCategory.DamageArc, int.MaxValue, popup: false);
        experience.Earn(ExperienceCategory.DamageArc, 1, popup: false);
        Assert.Equal(int.MaxValue, experience.Report.Total);
    }

    [Fact]
    public void Game_data_without_a_category_is_refused()
    {
        Assert.Throws<GameDataException>(() => Data(s_categories[1..]));
    }

    private static ExperienceEntry Entry(ExperienceCategory category, int amount) => new(s_data.CategoryId(category), amount);

    private static ExperienceData Data(IEnumerable<string> categories) =>
        new(new ExperienceAssets(1, [.. categories.Select((name, index) => new ExperienceCategoryAsset(name, 100 + index))]),
            new ExperienceRules(new ExperienceLevels([]), 3, 0.5, new RaiderExperience(1, 1, 1, 60), new Dictionary<string, ArcExperience>(),
                new Dictionary<string, InteractionExperience>()));
}
