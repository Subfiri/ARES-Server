using System.Text.Json;
using Ares.Common.Game.Codex;
using Ares.Common.Game.Content;
using Ares.Common.Game.Players;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

/// <summary><c>codex.json</c> and <c>codex-texts.json</c> in a content folder.</summary>
public sealed class CodexContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-codex-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_text_is_read_with_what_unlocks_it()
    {
        CodexDefinition codex = Load(TestCodex.Table(
            TestCodex.Find(1, CodexObjectiveTypes.KillEnemy, ("Target", "-5"), ("Item", "6"), ("POIVolume", "")),
            TestCodex.Find(2, CodexObjectiveTypes.Damage, ("Target", ""), ("EnemyTargetType", "2"), ("ExcludeSquadDamage", "false")),
            TestCodex.After(3, 77, CodexQuestSteps.Accept),
            new CodexText(4)));

        Assert.Equal([1, 2, 3, 4], codex.Texts.Select(text => text.Id));
        Assert.Equal(new CodexGoal(CodexObjectiveTypes.KillEnemy, -5, 6, Raiders: false), codex.ById[1].Goal);
        Assert.Equal(new CodexGoal(CodexObjectiveTypes.Damage, 0, 0, Raiders: true), codex.ById[2].Goal);
        Assert.Equal((null, 77, true), (codex.ById[3].Goal, codex.ById[3].Quest, codex.ById[3].OnAccept));
        Assert.Equal((null, 0), (codex.ById[4].Goal, codex.ById[4].Quest));
        Assert.Equal(TestCodex.EntryOf(4), codex.ById[4].Entry);
    }

    [Fact]
    public void A_codex_that_contradicts_itself_is_refused()
    {
        Refused("twice, or it is not above 0", TestCodex.Table(new CodexText(1), new CodexText(1)));
        Refused("unknown unlockObjective Dance", TestCodex.Table(TestCodex.Find(1, "Dance")));
        Refused("no whole number", TestCodex.Table(TestCodex.Find(1, CodexObjectiveTypes.Ping, ("Target", "north"))));
        Refused("parameter Target twice", TestCodex.Table(TestCodex.Find(1, CodexObjectiveTypes.Ping, ("Target", "1"), ("Target", "2"))));
        Refused("not supported yet", TestCodex.Table(TestCodex.Find(1, CodexObjectiveTypes.VisitPoi, ("POIVolume", "1"), ("ExtractionRequired", "true"))));
        Refused("must name what it is about", TestCodex.Table(TestCodex.Find(1, CodexObjectiveTypes.Ping)));
        Refused("must have an unlockOn", TestCodex.Table(TestCodex.After(1, 77, "FAIL")));
        Refused("both an unlockObjective and an unlockQuest", TestCodex.Table(TestCodex.Find(1, CodexObjectiveTypes.Extract) with { UnlockQuest = new CodexUnlockQuest(77, CodexQuestSteps.Accept) }));
        Refused("categories[0] must not be null", new CodexTable([null!]));
    }

    [Theory]
    [InlineData("""{"de":{}}""", "must have the language en")]
    [InlineData("""{"en":{}}""", "must have a title for")]
    [InlineData("""{"en":{"1000001":{"title":"a"},"1000002":{"title":"b"},"2000001":{"title":"c"}}}""", "must have a text for 1")]
    [InlineData("""{"en":{"1000001":{"title":"a"},"1000002":{"title":"b"},"2000001":{"title":"c"},"1":{"text":"d"}},"de":{"9":{"text":"e"}}}""", "de has texts for 9")]
    public void Words_that_do_not_fit_the_codex_are_refused(string words, string problem)
    {
        ShippedContent.CopyTo(_directory);
        TestCodex.Write(_directory, new CodexText(1));
        TestCodex.WriteTexts(_directory, words);

        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));

        Assert.Contains(AresContent.CodexTextsFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Words_come_in_the_language_asked_for_and_else_in_English()
    {
        ShippedContent.CopyTo(_directory);
        TestCodex.Write(_directory, new CodexText(1), new CodexText(2));
        TestCodex.WriteTexts(_directory, """
            {
              "en": {"1000001":{"title":"a"},"1000002":{"title":"b"},"2000001":{"title":"One","preview":"About one"},"2000002":{"title":"Two"},"1":{"text":"First"},"2":{"text":"Second"}},
              "de": {"1":{"text":"Erster"},"2000001":{"title":"Eins"}}
            }
            """);
        AresContent content = AresContent.Load(_directory);

        Assert.Equal(["a", "b", "Eins", "About one", "Two", "Erster", "Second"], content.CodexTexts.Of("DE").Select(text => text.Text));
        Assert.Equal(["a", "b", "One", "About one", "Two", "First", "Second"], content.CodexTexts.Of("nl").Select(text => text.Text));
        Assert.Equal(content.CodexTexts.Of(null), content.CodexTexts.Of("en"));

        // The definitions name the texts by the keys the words go by.
        CodexEntry entry = content.Codex.Table.Categories[0].SubCategories[0].Entries[0];
        Dictionary<string, string> words = content.CodexTexts.Of("de").ToDictionary(text => text.Key, text => text.Text);
        Assert.Equal(("Eins", "About one", "Erster"), (words[entry.Title], words[entry.PreviewText], words[entry.Blocks[0].TextEntries[0].Text]));
    }

    [Fact]
    public void The_shipped_codex_names_quests_there_are_and_has_words_in_every_language()
    {
        AresContent content = ShippedContent.Value;
        HashSet<int> quests = [.. content.Quests.Select(quest => quest.Id)];

        Assert.Equal((92, 247), (content.Codex.Texts.DistinctBy(text => text.Entry).Count(), content.Codex.Texts.Count));
        Assert.All(content.Codex.Texts.Where(text => text.Quest != 0), text => Assert.Contains(text.Quest, quests));
        Assert.Equal(14, content.CodexTexts.Languages.Count());
        string[] keys = [.. content.CodexTexts.Of("en").Select(text => text.Key)];
        Assert.All(content.CodexTexts.Languages, language => Assert.Equal(keys, content.CodexTexts.Of(language).Select(text => text.Key)));
        Assert.All(content.CodexTexts.Languages.Where(language => language != CodexTexts.English),
            language => Assert.Contains(content.CodexTexts.Of(language), text => text.Text != text.English));
    }

    [Fact]
    public void Sums_of_two_raids_add_up_and_malformed_ones_are_not_valid()
    {
        PlayerStat[] first = [new(PlayerStatEvents.Damaged, 5, 10), new(PlayerStatEvents.Killed, 5, 1)];
        PlayerStat[] second = [new(PlayerStatEvents.Damaged, 6, 3), new(PlayerStatEvents.Damaged, 5, 2), new(PlayerStatEvents.Healed, 1, 0)];

        Assert.Equal([new PlayerStat(PlayerStatEvents.Damaged, 5, 12), new PlayerStat(PlayerStatEvents.Damaged, 6, 3), new PlayerStat(PlayerStatEvents.Killed, 5, 1)],
            PlayerStatLists.Sum(first, second));
        Assert.Equal(PlayerStatLists.MaximumAmount, Assert.Single(PlayerStatLists.Sum([new PlayerStat(1, 1, PlayerStatLists.MaximumAmount)], [new PlayerStat(1, 1, 1)])).Amount);
        Assert.True(PlayerStatLists.Valid(first));
        PlayerStat[]?[] broken = [null, [null!], [new PlayerStat(0, 1, 1)], [new PlayerStat(1, 1, -1)], [first[0], first[0]], [new PlayerStat(1, 1, long.MaxValue)]];
        Assert.All(broken, stats => Assert.False(PlayerStatLists.Valid(stats)));
    }

    private CodexDefinition Load(CodexTable codex)
    {
        ShippedContent.CopyTo(_directory);
        TestCodex.Write(_directory, codex);
        return AresContent.Load(_directory).Codex;
    }

    private void Refused(string problem, CodexTable codex)
    {
        ShippedContent.CopyTo(_directory);
        File.WriteAllText(Path.Combine(_directory, AresContent.CodexFile), JsonSerializer.Serialize(codex));
        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.CodexFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }
}
