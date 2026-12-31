using System.Text.Json;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Structs.Tests.Backend;

public sealed class QuestJsonTests
{
    [Fact]
    public void A_quest_definition_keeps_every_member_through_json()
    {
        const string Json = """
            {"gameAssetId":1,"ownerGameAssetId":-5,"title":"t","description":"d","rootObjectiveGameAssetId":10,"questObjectiveNodes":[
            {"gameAssetId":10,"kind":"N_OF","childGameAssetIds":[11],"title":"","description":"","hidden":false,"optional":false,"requiredCount":1,"roundConstraint":"IN_ONE_ROUND","music":"UNSPECIFIED","voiceOver":""},
            {"gameAssetId":11,"kind":"ATOMIC","childGameAssetIds":[],"action":{"type":"Deliver","amount":2,"mapIds":[7],"parameters":[{"name":"Item","value":"77"}]},"title":"g","description":"","hidden":true,"optional":true,"requiredCount":0,"roundConstraint":"UNSPECIFIED","music":"UNSPECIFIED","voiceOver":"v"}],
            "questEdges":[{"questGameAssetId":2,"requiredState":"COMPLETED"}],
            "acceptRewardPackage":{"rewardedItems":null,"randomRewards":{"maxAmount":0,"pools":null},"displayItems":null},
            "completeRewardPackage":{"rewardedItems":[],"randomRewards":{"maxAmount":0,"pools":null},"displayItems":null},
            "cadence":"NARRATIVE","autoAccept":false,"autoComplete":false,"hidden":false,"imageId":3,"mapIds":[7],"map":"m","voiceOver":"q","onOpenVideoTag":"a","onClaimVideoTag":"b","videoTag":"a","toolTip":"","questObjectives":[],"tags":null}
            """;
        QuestDescription quest = JsonSerializer.Deserialize<QuestDescription>(Json, BackendJson.Options)!;

        Assert.Equal(Members(Json), Members(JsonSerializer.Serialize(quest, BackendJson.Options)));
        Assert.Null(quest.OptionalsCompleteRewardPackage);
    }

    [Fact]
    public void A_players_quest_writes_every_member_the_menu_reads()
    {
        QuestState quest = new(1, "id", QuestStatuses.Accepted, [new QuestObjectiveState(2, 11)], [new QuestInstanceEdge("before", QuestStatuses.Completed)], "tag", 0, 5);
        Assert.Equal(
            Members("""
                {"gameAssetId":1,"instanceId":"id","state":"ACCEPTED","objectives":[{"amount":2,"gameAssetId":11}],
                "edges":[{"questInstanceId":"before","requiredState":"COMPLETED"}],"etag":"tag","expiresAt":0,"updatedAt":5}
                """),
            Members(JsonSerializer.Serialize(quest, BackendJson.Options)));
    }

    [Fact]
    public void Swapping_a_feat_writes_every_member_the_menu_reads()
    {
        CreatedQuest created = new("id", 1, QuestStatuses.Accepted, "tag", 9, 5);
        Changeset changes = Changeset.Empty with { Quests = new QuestChanges([created], [], [], []) };
        Assert.Equal(
            Members("""
                {"changeset":{"items":{"created":[],"updated":[],"deleted":[]},
                "quests":{"created":[{"questInstanceId":"id","questGameAssetId":1,"questState":"ACCEPTED","questEtag":"tag","expiresAt":9,"updatedAt":5}],
                "updated":[],"createdObjectives":[],"updatedObjectives":[]},
                "stats":{"scopedPlayerStats":[]},"offers":{"transactionsCreated":[],"transactionsUpdated":[],"transactionsDeleted":[]},
                "projects":{"createdProjects":[],"updatedProjects":[],"createdGoals":[],"updatedGoals":[]},"notifications":[]},
                "nextCost":{"rerollsRemainingToday":2,"costGameAssetId":0,"costAmount":0}}
                """),
            Members(JsonSerializer.Serialize(new RerollQuestResponse(changes, new QuestRerollCost(2, 0, 0)), BackendJson.Options)));
    }

    // Every value of a document with its path, in no particular order of the members.
    private static IEnumerable<string> Members(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return [.. Values("", document.RootElement).Order(StringComparer.Ordinal)];
    }

    private static IEnumerable<string> Values(string path, JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(member => Values(path + "." + member.Name, member.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany((item, index) => Values($"{path}[{index}]", item)).Prepend($"{path}: {element.GetArrayLength()}"),
        _ => [path + "=" + element.GetRawText()],
    };
}
