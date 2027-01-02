using Ares.Common.Game.Content;
using Ares.Common.Game.Quests;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

/// <summary><c>projects.json</c> and <c>project-texts.json</c> in a content folder.</summary>
public sealed class ProjectContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-projects-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_projects_have_their_steps_and_words()
    {
        AresContent content = ShippedContent.Value;

        Assert.Equal([("Trophy Display", 5, 0), ("Sheltered Retreat", 3, 2), ("Flickering Flames", 3, 1), ("The Guests Have Arrived", 5, 3), .. Enumerable.Repeat(("Expedition", 6, 1), 5)],
            content.Projects.All.Select(project => (content.ProjectTexts.Title(project.Id), project.Steps.Count, project.Goals.Count(goal => goal.GoalType == ProjectGoalTypes.CompleteQuests))));
        Assert.Equal([content.Projects.All[2].Id], content.Projects.All[3].Prerequisites.Select(id => (int)id));
        IReadOnlyList<(string Key, string English, string Text)> words = content.ProjectTexts.Of("pt-BR");
        ProjectDescription retreat = content.Projects.All[1].Description;
        Assert.Equal(("Sheltered Retreat", "Retiro Protegido"), words.Where(word => word.Key == retreat.Title).Select(word => (word.English, word.Text)).Single());
        HashSet<string> keys = [.. words.Select(word => word.Key)];
        Assert.All(content.Projects.All.Select(project => project.Description), project => Assert.All(
            (string[])[project.Title, project.Description, project.LongDescription, project.CompletedTitle, project.CompletedDescription, project.AboutInfo.Pages[0].Title, project.AboutInfo.Pages[0].Description,
                .. project.Phases.SelectMany(phase => phase.Steps).SelectMany(step => (string[])[step.Title, step.Description])],
            key => Assert.Contains(key, keys)));
        Assert.All(content.ProjectTexts.Of("de"), word => Assert.Equal(word.English, word.Text));
    }

    [Fact]
    public void A_contradictory_file_is_refused()
    {
        ProjectGoal goal = TestProjects.Items(3, 9, 1);
        ProjectStep step = TestProjects.Step(2, TestQuests.Reward(), goal);
        ProjectDescription project = TestProjects.Project(1, step);
        QuestDescription quest = TestProjects.Quest(5, TestQuests.Goal(6, QuestActionTypes.Extract));
        Refused("defines project 1 twice", [project, project]);
        Refused("defines step 2 twice", [With(step, step)]);
        Refused("defines goal 3 twice", [Goals(goal, goal)]);
        Refused("defines a goal for quest 5 twice", [Goals(TestProjects.Quests(3, 5), TestProjects.Quests(4, 5))], quest);
        Refused("end after it starts", [project with { EndDate = 0 }]);
        Refused("have a step", [With()]);
        Refused("no goal in step 2", [Goals()]);
        Refused("positive amounts of items", [project with { Rewards = TestQuests.Reward((9, 0)) }]);
        Refused("positive amount and targetIds", [Goals(goal with { Amount = 0 })]);
        Refused("must be required", [Goals(goal with { Required = false })]);
        Refused("not repeat", [Goals(goal with { CanRepeat = true })]);
        Refused("unknown goalType", [Goals(goal with { GoalType = "Wait" })]);
        Refused("quests of this file", [Goals(TestProjects.Quests(3, 7))], quest);
        Refused("at least as many", [Goals(TestProjects.Quests(3, 5) with { Amount = 2 })], quest);
        Refused("requires items", [project with { Requirements = new ItemUpgradeRequirements([new ItemAssetAmount(9, 1)], []) }]);
        Refused("never opens", [project with { Requirements = new ItemUpgradeRequirements([], [new ProjectRequirement(1)]) }]);
        Refused("must have the cadence PROJECT", [project], TestQuests.Quest(5, [], TestQuests.Goal(6, QuestActionTypes.Extract)));
        Refused("must set autoAccept alone", [project], quest with { AutoAccept = false });
        Refused("raids don't count its goal 6", [project], TestProjects.Quest(5, TestQuests.Goal(6, QuestActionTypes.Obtain, 1, (QuestParameters.Item, "9"))));
        return;

        ProjectDescription With(params IReadOnlyList<ProjectStep> steps) => TestProjects.Project(1, steps);

        ProjectDescription Goals(params IReadOnlyList<ProjectGoal> goals) => With(step with { Goals = goals });
    }

    [Theory]
    [InlineData("""{"de":{}}""", "must have the language en")]
    [InlineData("""{"en":{}}""", "English title for project 1")]
    [InlineData("""{"en":{"1":{"title":"One"}}}""", "each of its steps")]
    [InlineData("""{"en":{"1":{"title":"One","steps":{"2":{"title":"Step"}}},"7":{}}}""", "texts for project 7")]
    public void Texts_without_their_project_and_projects_without_texts_are_refused(string texts, string problem)
    {
        Write([TestProjects.Project(1, TestProjects.Step(2, TestQuests.Reward(), TestProjects.Items(3, 9, 1)))], []);
        TestProjects.WriteTexts(_directory, texts);

        Assert.Contains(problem, Assert.Throws<AresContentException>(() => AresContent.Load(_directory)).Message, StringComparison.Ordinal);
    }

    private void Refused(string problem, IReadOnlyList<ProjectDescription> projects, params IReadOnlyList<QuestDescription> quests)
    {
        Write(projects, quests);
        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.ProjectsFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }

    private void Write(IReadOnlyList<ProjectDescription> projects, IReadOnlyList<QuestDescription> quests)
    {
        ShippedContent.CopyTo(_directory);
        TestQuests.Write(_directory);
        TestProjects.Write(_directory, projects, quests);
    }
}
