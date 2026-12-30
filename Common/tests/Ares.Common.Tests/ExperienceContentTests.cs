using Ares.Common.Game.Content;
using Ares.Common.Game.Experience;
using Ares.Common.Testing;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Tests;

/// <summary><c>experience.json</c> in a content folder, and the rules it describes.</summary>
public sealed class ExperienceContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-experience-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_rules_have_75_levels_and_every_arc()
    {
        ExperienceRules rules = ShippedContent.Value.Experience;
        Assert.Equal((75, 5_000L, 2_816_000L), (rules.Levels.Totals.Length, rules.Levels.Totals[0], rules.Levels.Totals[^1]));
        Assert.Equal((3.0, 0.2, 5.0), (rules.SurvivalPerSecond, rules.ExtractionBonus, rules.Raiders.DamagePerPoint));
        Assert.All(Arcs.All, arc => Assert.Contains(arc.Name, rules.Arcs));
        Assert.Equal(100, rules.Arcs["WASP"].Kill);
        Assert.Equal(new InteractionExperience(100, ExperienceCategory.Explore, false, false), rules.Interactions[GameNames.Interactions.BreachDoor]);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(4_999, 0)]
    [InlineData(5_000, 1)]
    [InlineData(14_999, 1)]
    [InlineData(15_000, 2)]
    [InlineData(2_816_000, 75)]
    [InlineData(9_000_000, 75)]
    public void A_level_is_reached_at_its_total(long experience, int level) => Assert.Equal(level, ShippedContent.Value.Experience.Levels.At(experience));

    [Theory]
    [InlineData("5000, 15000,", "15000, 5000,", "levels")]
    [InlineData("\"extractionBonus\": 0.2", "\"extractionBonus\": -1", "extractionBonus")]
    [InlineData("\"knockdown\": 500", "\"knockdown\": -1", "raiders")]
    [InlineData("\"wasp\"", "\"waps\"", "wasp")]
    [InlineData("\"category\": \"explore\"", "\"category\": \"exploring\"", "explore, scavenge")]
    [InlineData("\"amount\": 100, \"category\": \"explore\"", "\"amount\": -1, \"category\": \"explore\"", "BreachDoor")]
    public void Values_out_of_range_are_refused(string valid, string broken, string named)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, AresContent.ExperienceFile);
        string text = File.ReadAllText(path);
        Assert.Contains(valid, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(valid, broken, StringComparison.Ordinal));
        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.ExperienceFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(named, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Null_documents_and_missing_sections_are_refused()
    {
        Func<string, AresContentException> invalid = message => new AresContentException(message);
        ExperienceDocument valid = new([1000], 1, 0.2, new RaiderExperienceDocument(1, 1, 1, 1), new Dictionary<string, ArcExperienceDocument>(), new Dictionary<string, InteractionExperienceDocument>());

        Assert.Throws<ArgumentNullException>(() => ExperienceContent.Rules(null!, invalid));
        Assert.Throws<ArgumentNullException>(() => ExperienceContent.Rules(valid, null!));
        Assert.Contains("levels needs", Assert.Throws<AresContentException>(() => ExperienceContent.Rules(valid with { Levels = null! }, invalid)).Message);
        Assert.Contains("raiders needs", Assert.Throws<AresContentException>(() => ExperienceContent.Rules(valid with { Raiders = null! }, invalid)).Message);
        Assert.Contains("arcs must be an object", Assert.Throws<AresContentException>(() => ExperienceContent.Rules(valid with { Arcs = null! }, invalid)).Message);
    }
}
