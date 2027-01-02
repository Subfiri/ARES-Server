using Ares.Common.Game.Content;
using Ares.Common.Game.Trials;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

/// <summary><c>trials.json</c> and <c>trial-texts.json</c> in a content folder.</summary>
public sealed class TrialContentTests : IDisposable
{
    private static readonly int[] s_amounts = [0, 9, 10, 20];

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-trials-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_weeks_have_five_Trials_and_every_season_its_ranks()
    {
        TrialContent trials = ShippedContent.Value.Trials;

        Assert.True(trials.Enabled);
        Assert.Equal((15, 295, 84, 6), (trials.Level, trials.All.Count, trials.Ranks.Count, trials.Seasons.Count));
        Assert.All(trials.All.GroupBy(trial => trial.WindowId), week => Assert.Equal(5, week.Count()));
        Assert.All(trials.All, trial => Assert.Equal(3, trial.Stars.Count));
        Assert.Equal(trials.All.Select(trial => trial.Id), trials.Goals.Select(goal => goal.Id));

        // Raids count by the ids of goals, whatever they belong to.
        AresContent content = ShippedContent.Value;
        Assert.Empty(content.Quests.Concat(content.Feats.All).Concat(content.Projects.Quests).SelectMany(quest => quest.Goals.Keys.Append(quest.Id)).Intersect(trials.All.Select(trial => trial.Id)));
    }

    [Fact]
    public void Points_are_whole_and_reach_stars()
    {
        Trial trial = ShippedContent.Value.Trials.All[0] with { Multiplier = 0.7, Stars = [new TrialStar(7, "a"), new TrialStar(14, "a")] };

        Assert.Equal([(0L, 0), (6, 0), (7, 1), (14, 2)], s_amounts.Select(amount => (trial.Points(amount), trial.StarsFor(amount))));
    }

    [Fact]
    public void Words_come_in_the_language_of_the_client_or_in_English()
    {
        TrialTexts texts = ShippedContent.Value.TrialTexts;

        Assert.Equal(("Damage Hornets", "Danifique Marimbondos"), Text("pt-BR"));
        Assert.Equal(("Damage Hornets", "Damage Hornets"), Text("de"));
        return;

        (string, string) Text(string language) => texts.Of(language).Where(text => text.Key == TrialTexts.Description(128491903)).Select(text => (text.English, text.Text)).Single();
    }

    [Fact]
    public void Contradictory_Trials_are_refused()
    {
        Refused("needs a window that is there", trial => trial with { WindowId = 7 });
        Refused("a multiplier above 0", trial => trial with { Multiplier = 0 });
        Refused("more points than the one before", trial => trial with { Stars = [new TrialStar(10, "star"), new TrialStar(10, "star")] });
        Refused("name a reward", trial => trial with { Stars = [new TrialStar(10, "gift")] });
        Refused("twice", trial => trial with { Id = TestTrials.Trial });
        Refused("has no Trial", trial => trial with { WindowId = TestTrials.Window });
        Refused("which raids don't count", trial => trial with { Type = QuestActionTypes.Obtain, Parameters = new Dictionary<string, string> { ["Item"] = "1" } });
    }

    [Fact]
    public void Contradictory_ranks_are_refused()
    {
        Refused("indexes from 0", changeRank: rank => rank with { Index = rank.Index + 1 });
        Refused("shares that are 1 together", changeRank: rank => rank with { Shares = [new TrialShare(0.5, 1)] });
        Refused("a season that is there", changeRank: rank => rank.Index == 2 ? rank with { SeasonId = 7 } : rank);
        Refused("rewards with amounts from 1", changeRank: rank => rank with { Rewards = [new RewardItem(1, 0)] });
    }

    [Theory]
    [InlineData("""{"de": {}}""", "must have the language en")]
    [InlineData("""{"en": {"trials": {"7": {"description": "Win"}}}}""", "a Trial or rank")]
    [InlineData("""{"en": {}, "EN": {}}""", "language EN twice")]
    [InlineData("""{"en": {}, "de": null}""", "de must not be null")]
    [InlineData("""{"en": {"trials": {"8100010": null}}}""", "no texts for en")]
    [InlineData("""{"en": {"ranks": {"810": null}}}""", "no texts for en")]
    public void Contradictory_words_are_refused(string texts, string problem)
    {
        _ = Load();
        File.WriteAllText(Path.Combine(_directory, AresContent.TrialTextsFile), texts);
        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.TrialTextsFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }

    private TrialContent Load(Func<Trial, Trial>? change = null, Func<TrialRank, TrialRank>? changeRank = null)
    {
        ShippedContent.CopyTo(_directory);
        TestTrials.Write(_directory, 1, change: change, changeRank: changeRank);
        return AresContent.Load(_directory).Trials;
    }

    private void Refused(string problem, Func<Trial, Trial>? change = null, Func<TrialRank, TrialRank>? changeRank = null)
    {
        AresContentException error = Assert.Throws<AresContentException>(() => Load(change, changeRank));
        Assert.Contains(AresContent.TrialsFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }
}
