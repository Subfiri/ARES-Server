using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Quests;
using Ares.Common.Testing;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

/// <summary><c>quests.json</c> in a content folder.</summary>
public sealed class QuestContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-quests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void A_quest_is_read_with_its_goal_tree()
    {
        QuestDefinition quest = Assert.Single(Load(TestQuests.Quest(1, [],
            TestQuests.Group(10, QuestObjectiveNodeKinds.Sequence, 11, 12),
            TestQuests.Goal(11, QuestActionTypes.VisitPoi, 1, ("Location", "-5"), ("SquadMatesCount", ""), ("OnlyOnce", "true")),
            TestQuests.Goal(12, QuestActionTypes.Deliver, 3, (QuestParameters.Item, "77")) with { Optional = true })));

        Assert.Equal((1, QuestGoalKind.Sequence), (quest.Id, quest.Root.Kind));
        Assert.Equal([11, 12], quest.Root.Children.Select(goal => goal.Id));
        Assert.Equal([10, 11, 12], quest.Goals.Keys.Order());
        QuestAction visit = quest.Goals[11].Action!;
        Assert.Equal((-5L, 0L, false), (visit.Number("Location"), visit.Number("SquadMatesCount"), visit.CountsOwnedItems));
        Assert.True(visit.Flag("OnlyOnce"));
        Assert.True(visit.Flag("SquadMatesCount", missing: true));
        Assert.False(visit.Flag("Unknown"));
        Assert.True(quest.Goals[12].Action!.CountsOwnedItems);
        Assert.True(quest.Goals[12].Optional);
    }

    [Theory]
    [InlineData(QuestObjectiveNodeKinds.AllOf, 0, 0, false)]
    [InlineData(QuestObjectiveNodeKinds.AllOf, 2, 0, false)]
    [InlineData(QuestObjectiveNodeKinds.AllOf, 2, 1, true)]
    [InlineData(QuestObjectiveNodeKinds.Sequence, 1, 1, false)]
    [InlineData(QuestObjectiveNodeKinds.Sequence, 2, 1, true)]
    [InlineData(QuestObjectiveNodeKinds.AnyOf, 0, 1, true)]
    [InlineData(QuestObjectiveNodeKinds.AnyOfExclusive, 1, 0, false)]
    [InlineData(QuestObjectiveNodeKinds.AnyOfExclusive, 2, 0, true)]
    [InlineData(QuestObjectiveNodeKinds.NOf, 2, 0, false)]
    [InlineData(QuestObjectiveNodeKinds.NOf, 2, 1, true)]
    public void A_group_is_done_by_its_kind_and_optional_goals_do_not_hold_it_up(string kind, int first, int second, bool done)
    {
        QuestDefinition quest = Assert.Single(Load(TestQuests.Quest(1, [],
            TestQuests.Group(10, kind, 11, 12, 13) with { RequiredCount = kind == QuestObjectiveNodeKinds.NOf ? 2 : 0 },
            TestQuests.Goal(11, QuestActionTypes.Ping, 2),
            TestQuests.Goal(12, QuestActionTypes.Photo),
            TestQuests.Goal(13, QuestActionTypes.Interact) with { Optional = true })));

        Assert.Equal(done, quest.Root.IsDone(id => id switch
        {
            11 => first,
            12 => second,
            _ => 0,
        }));
    }

    [Fact]
    public void A_goal_raids_cannot_count_yet_passes_once_its_turn_comes()
    {
        QuestDefinition quest = Assert.Single(Load(TestQuests.Quest(1, [],
            TestQuests.Group(10, QuestObjectiveNodeKinds.Sequence, 11, 12, 13, 14, 15),
            TestQuests.Goal(11, QuestActionTypes.Ping, 2),
            TestQuests.Goal(12, QuestActionTypes.Photo) with { NotCounted = true },
            TestQuests.Goal(13, QuestActionTypes.Photo) with { NotCounted = true },
            TestQuests.Goal(14, QuestActionTypes.Ping),
            TestQuests.Goal(15, QuestActionTypes.Photo) with { NotCounted = true })));

        Assert.Empty(quest.Root.Passed(goal => goal == 11 ? 1 : 0));
        Assert.Equal([12, 13], quest.Root.Passed(goal => goal == 11 ? 2 : 0).Order());
        Assert.Equal([12, 13, 15], quest.Root.Passed(goal => goal is 11 or 14 ? 2 : 0).Order());
        // The game does not know the mark.
        Assert.DoesNotContain("notCounted", JsonSerializer.Serialize(quest.Description, BackendJson.Options), StringComparison.Ordinal);
    }

    [Fact]
    public void Quests_that_contradict_themselves_are_refused()
    {
        QuestObjectiveNode goal = TestQuests.Goal(10, QuestActionTypes.Ping);
        QuestDescription quest = TestQuests.Quest(1, [], goal);

        Refused("defines quest 1 twice", quest, TestQuests.Quest(1, [], TestQuests.Goal(11, QuestActionTypes.Ping)));
        Refused("defines goal 10 twice", quest, TestQuests.Quest(2, [], goal));
        Refused("must have an English title", quest with { Title = " " });
        Refused("positive amounts", quest with { CompleteRewardPackage = TestQuests.Reward((5, 0)) });
        Refused("all of hidden, autoAccept and autoComplete", quest with { AutoAccept = true });
        Refused("all of hidden, autoAccept and autoComplete", quest with { Hidden = true, AutoAccept = true });
        Refused("hidden and has rewards", TestQuests.HiddenQuest(1, [], goal) with { CompleteRewardPackage = TestQuests.Reward((5, 1)) });
        Refused("raids don't count its goal 10", TestQuests.HiddenQuest(1, [], TestQuests.Goal(10, QuestActionTypes.Obtain, 1, (QuestParameters.Item, "77"))));
        Refused("raids don't count its goal 10", TestQuests.HiddenQuest(1, [], goal with { NotCounted = true }));
        Refused("all of hidden, autoAccept and autoComplete", quest with { AutoAccept = true, AutoComplete = true });
        Refused("autoComplete, but raids don't count its goal 10", TestQuests.Quest(1, [], TestQuests.Goal(10, QuestActionTypes.Obtain, 1, (QuestParameters.Item, "77"))) with { AutoComplete = true });
        Refused("a reward for optional goals", quest with { AutoComplete = true, OptionalsCompleteRewardPackage = TestQuests.Reward((5, 1)) });
        Refused("names goal 9", quest with { RootObjectiveGameAssetId = 9 });
        Refused("which no group holds", TestQuests.Quest(1, [], goal, TestQuests.Goal(11, QuestActionTypes.Ping)));
        Refused("another group holds too", TestQuests.Quest(1, [], TestQuests.Group(9, QuestObjectiveNodeKinds.AllOf, 10, 10), goal));
        Refused("unknown kind", TestQuests.Quest(1, [], TestQuests.Group(9, "SOME_OF", 10), goal));
        Refused("requiredCount", TestQuests.Quest(1, [], TestQuests.Group(9, QuestObjectiveNodeKinds.NOf, 10), goal));
        Refused("must have an action", TestQuests.Quest(1, [], goal with { Action = null }));
        Refused("unknown roundConstraint", TestQuests.Quest(1, [], goal with { RoundConstraint = "IN_TWO_ROUNDS" }));
        Refused("unknown action Dance", TestQuests.Quest(1, [], TestQuests.Goal(10, "Dance")));
        Refused("positive amount", TestQuests.Quest(1, [], TestQuests.Goal(10, QuestActionTypes.Ping, 0)));
        Refused("no whole number", TestQuests.Quest(1, [], TestQuests.Goal(10, QuestActionTypes.Ping, 1, ("Location", "north"))));
        Refused("parameter Location twice", TestQuests.Quest(1, [], TestQuests.Goal(10, QuestActionTypes.Ping, 1, ("Location", "1"), ("Location", "2"))));
        Refused("must name an item", TestQuests.Quest(1, [], TestQuests.Goal(10, QuestActionTypes.Obtain)));
        Refused("goal 9 is notCounted", TestQuests.Quest(1, [], TestQuests.Group(9, QuestObjectiveNodeKinds.AllOf, 10) with { NotCounted = true }, goal));
        Refused("goal 10 is notCounted", TestQuests.Quest(1, [], TestQuests.Goal(10, QuestActionTypes.Obtain, 1, (QuestParameters.Item, "77")) with { NotCounted = true }));
        Refused("Deliver goal for item 77", TestQuests.Quest(1, [], TestQuests.Group(9, QuestObjectiveNodeKinds.AllOf, 10, 11),
            TestQuests.Goal(10, QuestActionTypes.Deliver, 1, (QuestParameters.Item, "77")), TestQuests.Goal(11, QuestActionTypes.Deliver, 2, (QuestParameters.Item, "77"))));
        Refused("random rewards", quest with { CompleteRewardPackage = new QuestRewardPackage([]) { RandomRewards = new QuestRandomRewards(1, [new RewardPool(1, [])]) } });
    }

    [Fact]
    public void A_quest_players_see_can_complete_itself_with_a_reward_and_a_goal_raids_do_not_count()
    {
        QuestDescription quest = TestQuests.Quest(1, [], TestQuests.Goal(10, QuestActionTypes.Ping) with { NotCounted = true });

        QuestDefinition loaded = Assert.Single(Load(quest with { AutoComplete = true, CompleteRewardPackage = TestQuests.Reward((5, 1)) }));

        Assert.True(loaded.CompletesItself);
        Assert.False(loaded.IsHidden);
        Assert.False(Assert.Single(Load(quest)).CompletesItself);
    }

    [Theory]
    [InlineData("[1] must not be null", "null")]
    [InlineData("questObjectiveNodes[0] must not be null", """{"questObjectiveNodes":[null]}""")]
    [InlineData("parameters[0] must not be null", """{"questObjectiveNodes":[{"gameAssetId":20,"kind":"ATOMIC","childGameAssetIds":[],"action":{"type":"Ping","amount":1,"mapIds":[],"parameters":[null]}}]}""")]
    [InlineData("questEdges[0] must not be null", """{"questEdges":[null]}""")]
    [InlineData("rewardedItems[0] must not be null", """{"completeRewardPackage":{"rewardedItems":[null]}}""")]
    public void A_null_in_a_list_is_refused(string problem, string changes)
    {
        ShippedContent.CopyTo(_directory);
        TestQuests.Write(_directory, TestQuests.Quest(1, [], TestQuests.Goal(10, QuestActionTypes.Ping)), TestQuests.Quest(2, [], TestQuests.Goal(20, QuestActionTypes.Ping)));
        string path = Path.Combine(_directory, AresContent.QuestsFile);
        JsonArray quests = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
        if (JsonNode.Parse(changes) is JsonObject members)
        {
            foreach ((string name, JsonNode? value) in members)
            {
                quests[1]![name] = value?.DeepClone();
            }
        }
        else
        {
            quests[1] = null;
        }

        File.WriteAllText(path, quests.ToJsonString());

        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Quests_that_never_open_are_refused()
    {
        QuestDescription first = TestQuests.Quest(1, [], TestQuests.Goal(10, QuestActionTypes.Ping));
        QuestDescription second = TestQuests.Quest(2, [3], TestQuests.Goal(20, QuestActionTypes.Ping));
        QuestDescription third = TestQuests.Quest(3, [1, 2], TestQuests.Goal(30, QuestActionTypes.Ping));

        Assert.Equal([1], Load(first).Select(quest => quest.Id));
        Refused("waits for quest 3", first, second);
        Refused("quest 2 never opens", first, second, third);
        Refused("in state ACCEPTED", first, second with { QuestEdges = [new QuestEdge(1, QuestStatuses.Accepted)] });
    }

    [Fact]
    public void Every_shipped_quest_has_its_words()
    {
        // Nobody reads those of a hidden quest.
        QuestDefinition[] quests = [.. ShippedContent.Value.Quests.Where(quest => !quest.IsHidden)];

        Assert.Equal(138, quests.Length);
        Assert.All(quests, quest => Assert.NotEmpty(quest.Description.Description));
        // The client shows the description of a goal without a title, and writes no line of its own.
        Assert.All(quests.SelectMany(quest => quest.Description.QuestObjectiveNodes).Where(node => node.Action is not null), node => Assert.NotEmpty(node.Title + node.Description));
    }

    [Theory]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("ja")]
    [InlineData("ko-KR")]
    [InlineData("pl")]
    [InlineData("pt-BR")]
    [InlineData("ru")]
    [InlineData("tr")]
    [InlineData("uk")]
    [InlineData("zh-Hans")]
    [InlineData("zh-Hant")]
    public void Every_shipped_quest_has_its_words_in_the_languages_of_the_game(string language)
    {
        QuestDefinition[] quests = [.. ShippedContent.Value.Quests.Where(quest => !quest.IsHidden)];
        IReadOnlyDictionary<string, string> texts = ShippedContent.Value.QuestTexts.Translations(quests, language);

        // Titles can be names, which stay as they are.
        Assert.All(quests, quest => Assert.NotEqual(quest.Description.Description, texts[quest.Description.Description]));
        Assert.All(texts, text => Assert.Equal(text.Key.Contains("{0}", StringComparison.Ordinal), text.Value.Contains("{0}", StringComparison.Ordinal)));
    }

    [Fact]
    public void One_shipped_quest_is_offered_from_the_start_and_the_first_nomads_waits_for_a_visit()
    {
        IReadOnlyList<QuestDefinition> quests = ShippedContent.Value.Quests;

        // Those that complete themselves belong to the Research Station, which offers every one from the start.
        Assert.All(quests.Where(quest => quest is { CompletesItself: true, IsHidden: false }), quest => Assert.Empty(quest.Prerequisites));
        QuestDefinition start = Assert.Single(quests, quest => !quest.CompletesItself && !quest.Prerequisites.Any());
        Assert.Equal("Picking Up The Pieces", start.Description.Title);
        int before = Assert.Single(quests.Single(quest => quest.Description.Title == "The First Nomads").Prerequisites);
        QuestDefinition visit = quests.Single(quest => quest.Id == before);
        Assert.True(visit.IsHidden);
        Assert.Equal(QuestActionTypes.VisitPoi, visit.Root.Action?.Type);
    }

    [Fact]
    public void Texts_for_quests_and_goals_there_are_not_are_refused()
    {
        ShippedContent.CopyTo(_directory);
        TestQuests.Write(_directory, TestQuests.Quest(1, [], TestQuests.Goal(10, QuestActionTypes.Ping)));

        RefusedTexts("language en", "{}");
        RefusedTexts("texts for quest 2", """{"en":{"2":{}}}""");
        RefusedTexts("text for goal 11", """{"en":{},"fr":{"1":{"goals":{"11":{}}}}}""");
        RefusedTexts("fr must not be null", """{"en":{},"fr":null}""");
        RefusedTexts("the language en twice", """{"en":{},"EN":{}}""");
    }

    private void RefusedTexts(string problem, string json)
    {
        TestQuests.WriteTexts(_directory, json);
        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.QuestTextsFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }

    private IReadOnlyList<QuestDefinition> Load(params IReadOnlyList<QuestDescription> quests)
    {
        ShippedContent.CopyTo(_directory);
        TestQuests.Write(_directory, quests);
        return AresContent.Load(_directory).Quests;
    }

    private void Refused(string problem, params IReadOnlyList<QuestDescription> quests)
    {
        AresContentException error = Assert.Throws<AresContentException>(() => Load(quests));
        Assert.Contains(AresContent.QuestsFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }
}
