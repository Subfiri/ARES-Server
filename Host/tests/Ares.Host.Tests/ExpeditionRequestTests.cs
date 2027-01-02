using System.Net;
using System.Text.Json;
using Ares.Common.Game.Events;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Matchmaking;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Tests;

/// <summary>What the game asks Host about its Expeditions, and the operator's command for them.</summary>
public sealed class ExpeditionRequestTests : IAsyncLifetime
{
    // Any request for a departure: how the game names it is not known.
    private const string Depart = ProgressionPaths.Expeditions + "/depart";

    private readonly TestClock _clock = new();
    private readonly HostHarness _host;

    public ExpeditionRequestTests() => _host = HostHarness.SyntheticFrom(directory => TestCaravans.Write(directory, LiveEventStates.On), _clock);

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private InventoryStore Inventory => _host.HostInventory();

    private DateTimeOffset Now => _clock.GetUtcNow();

    [Fact]
    public async Task The_game_reads_its_state_its_buff_and_the_departures_of_others()
    {
        SignUp();
        Assert.Equal(ExpeditionStates.Depart, (await _host.GetJson(ProgressionPaths.Expeditions)).GetProperty("status").GetProperty("state").GetString());
        Assert.Equal(0, (await _host.GetJson(ProgressionPaths.Bonuses)).GetProperty("effects").GetArrayLength());

        await Post(Depart, new { resetQuests = false });

        JsonElement status = (await _host.GetJson(ProgressionPaths.Expeditions)).GetProperty("status");
        Assert.Equal((ExpeditionStates.NotStarted, 1, 1, 2),
            (status.GetProperty("state").GetString(), status.GetProperty("completedExpeditions").GetInt32(), status.GetProperty("currentTier").GetInt32(), status.GetProperty("nextTier").GetInt32()));
        Assert.Equal([1.5, 1.25, 1.1], (await _host.GetJson(ProgressionPaths.Bonuses)).GetProperty("effects").EnumerateArray().Select(effect => effect.GetProperty("amount").GetDouble()));
        Assert.Equal(0, (await _host.GetJson(ProgressionPaths.ExpeditionsCatchUp)).GetProperty("availableBonuses").GetArrayLength());
        JsonElement counts = (await Post(ProgressionPaths.ExpeditionsDepartedCounts, new { tenancyUserIds = new[] { TestDatabase.UserId, 5 } })).GetProperty("counts");
        Assert.Equal([(TestDatabase.UserId, 1), (5, 0)], counts.EnumerateArray().Select(count => (count.GetProperty("tenancyUserIds").GetInt64(), count.GetProperty("count").GetInt32())));
    }

    [Fact]
    public async Task A_departure_sent_many_times_at_once_is_one()
    {
        SignUp();

        await Task.WhenAll(Enumerable.Range(0, 8).Select(request => Post(Depart, new { resetQuests = true }, request % 2 == 0 ? "a" : null)));

        Assert.Equal(1, Inventory.Inventory.Expeditions!.Departed);
        Assert.Single(Inventory.ExpeditionCopies());
        await _host.RestartAsync();
        await Post(Depart, new { resetQuests = true }, "a");
        Assert.Equal(1, Inventory.Inventory.Expeditions!.Departed);
    }

    [Fact]
    public async Task Nobody_leaves_while_they_wait_for_a_raid()
    {
        SignUp();
        string bearer = await _host.SignIn();
        _ = await _host.Post("/v1/shared/social/party/v2/create", new { }, bearer);
        _ = await _host.StartMatch(bearer);

        HttpResponseMessage refused = await _host.Post(Depart, new { resetQuests = false }, bearer);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(0, Inventory.Inventory.Expeditions!.Departed);
        Assert.Empty(Inventory.ExpeditionCopies());
        Assert.Contains("\"refused_departure\"", _host.Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_request_Host_does_not_know_changes_nothing_and_is_written_down()
    {
        SignUp();
        PlayerInventory before = Inventory.Inventory;

        foreach (object body in (object[])[new { }, new { windowId = 7 }])
        {
            Assert.Equal(HttpStatusCode.NotImplemented, (await _host.Post(ProgressionPaths.Expeditions + "/other", body)).StatusCode);
        }

        Assert.Equal(before.Revision, Inventory.Inventory.Revision);
        Assert.Contains("\"unknown_expedition_request\":\"POST /v1/pioneer/expeditions/other\"", _host.Log, StringComparison.Ordinal);
        Assert.Contains("\"windowId\":7", _host.Log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_console_takes_a_player_there_and_back()
    {
        string bearer = await _host.SignIn();
        Assert.EndsWith("(the player has not reached the level for it)", Run("show")[0], StringComparison.Ordinal);
        Inventory.SetExperience(Inventory.Catalog.Levels.ExperienceAt(1));
        Assert.Equal(["Caravan 1000: 0 of 1 steps, NOT_STARTED", "Departed 0 times: 0 skill points, buff 0, the next departure gives buff 1"], Run("show"));
        Assert.Equal(["Nothing changed: the caravan is not built yet."], Run("signup"));
        Assert.Equal(["Nothing changed: the player is not signed up, or the window still runs."], Run("depart"));
        Assert.StartsWith("The caravan of tester is built.", Assert.Single(Run("build")), StringComparison.Ordinal);
        Assert.Equal(["Nothing changed: the caravan is built already."], Run("build"));
        Assert.Equal(["Nothing changed: the player is not signed up."], Run("cancel"));
        Assert.StartsWith("tester is signed up.", Assert.Single(Run("signup")), StringComparison.Ordinal);
        Assert.StartsWith("tester is no longer signed up.", Assert.Single(Run("cancel")), StringComparison.Ordinal);
        Assert.Equal(["Nothing changed: the player is not signed up, or the window still runs."], Run("depart"));
        Assert.StartsWith("tester is signed up.", Assert.Single(Run("signup")), StringComparison.Ordinal);
        Assert.Equal(["No copies of tester."], Run("copies"));

        _ = await _host.Post("/v1/shared/social/party/v2/create", new { }, bearer);
        string ticket = await _host.StartMatch(bearer);
        Assert.Equal(["Nothing changed: player_in_matchmaking."], Run("depart"));
        _ = await _host.Post(MatchmakingPaths.MatchCancel, new { ticketId = ticket }, bearer);

        Assert.StartsWith("tester departed.", Assert.Single(Run("depart", "quests")), StringComparison.Ordinal);
        Assert.Equal(["1  2026-01-01 00:00:00 UTC, before a departure"], Run("copies"));
        Assert.Equal(["Nothing changed: there is no copy 2."], Run("restore", "2"));
        Assert.StartsWith("tester has what copy 1 holds.", Assert.Single(Run("restore", "1")), StringComparison.Ordinal);
        Assert.Equal(0, Inventory.Inventory.Expeditions!.Departed);
        Assert.Equal(2, Run("copies").Count);
        Assert.StartsWith("Use expedition <account>", Assert.Single(Run("restore")), StringComparison.Ordinal);

        Inventory.Catalog.Events.Switch(Inventory.Catalog.Events.All[0], LiveEventStates.Off);
        Assert.StartsWith("No Expedition", Run("show")[0], StringComparison.Ordinal);
        Assert.StartsWith("Nothing changed: there is no Expedition", Assert.Single(Run("build")), StringComparison.Ordinal);
        return;

        List<string> Run(params string[] words)
        {
            List<string> replies = [];
            HostCommands.ExpeditionForPlayer("tester", _host.Players.Find(TestDatabase.UserId)!, ["expedition", "tester", .. words], replies.Add, Now);
            return replies;
        }
    }

    private void SignUp()
    {
        Inventory.SetExperience(Inventory.Catalog.Levels.ExperienceAt(1));
        string project = TestCaravans.Build(Inventory, TestCaravans.First, Now);
        Assert.Equal(200, TestCaravans.SignUp(Inventory, TestCaravans.First, project, Now).StatusCode);
    }

    private async Task<JsonElement> Post(string path, object body, string? id = null)
    {
        HttpResponseMessage response = await _host.Post(path, body, requestId: id);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await HostHarness.Json(response);
    }
}
