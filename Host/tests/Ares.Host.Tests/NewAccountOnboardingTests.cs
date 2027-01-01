using System.Security.Cryptography;
using System.Text.Json;
using Ares.Common.GameData;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Status;
using Ares.Structs.Backend.Matchmaking;
using Ares.Structs.Core;
using Ares.Structs.Game;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Tests;

/// <summary>Which accounts start with the onboarding raid: those made while the setting is on and Host can run it, and no other.</summary>
public sealed class NewAccountOnboardingTests : IAsyncLifetime
{
    private const string Password = "correct horse";

    private readonly HostHarness _host = HostHarness.Synthetic();

    public ValueTask InitializeAsync()
    {
        _host.GameDataDirectory = GameData("with-map", listed: true);
        return _host.InitializeAsync();
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task A_new_account_starts_with_it_and_plays_it_in_a_raid_the_status_does_not_count()
    {
        Assert.Equal(AccountCreateResult.Created, _host.Accounts.Create("newcomer", Password));
        Assert.True(HasOnboardingRaid("newcomer"));
        Assert.DoesNotContain("the game data has no map for it", _host.Log, StringComparison.Ordinal);

        (string bearer, _) = await _host.LauncherSignIn("newcomer", Password);
        await _host.Post("/v1/shared/social/party/v2/create", new { }, bearer);
        JsonElement started = await HostHarness.Json(await _host.Post(MatchmakingPaths.MatchStart,
            new { matchmakingScenario = ScenarioNames.Onboarding, preferredSquadSize = 1 }, bearer));
        await _host.Post(MatchmakingPaths.MatchStatus, new { ticketId = started.GetProperty("ticketId").GetString() }, bearer);

        Assert.Equal((0, 1), _host.Players.CurrentRaids);
        using HttpClient client = _host.Anonymous();
        JsonElement status = await HostHarness.Json(await client.GetAsync(PublicStatus.Path, TestContext.Current.CancellationToken));
        Assert.Equal((0, 1), (status.GetProperty("raids").GetProperty("active").GetInt32(), status.GetProperty("players_in_raids").GetInt32()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_account_that_signs_up_by_itself_starts_with_it_when_it_is_on(bool on)
    {
        AccountDirectory accounts = new(_host.Database.Store, TimeProvider.System) { NewAccountsHaveFirstStart = on };
        byte[] salt = RandomNumberGenerator.GetBytes(Srp.SaltBytes);
        SrpVerifierRecord verifier = new(Convert.ToBase64String(salt), Convert.ToBase64String(Srp.Verifier(Password, salt, Srp.DefaultIterations)), Srp.DefaultIterations);
        (_, string code) = _host.Invites.Create();

        Assert.Equal(AccountCreateResult.Created, accounts.CreateWithVerifier("open", verifier));
        Assert.Equal(AccountCreateResult.Created, accounts.CreateWithVerifierAndInvite("invited", verifier, InviteDirectory.TryHashCode(code)!));

        Assert.Equal((on, on), (HasOnboardingRaid("open"), HasOnboardingRaid("invited")));
    }

    [Fact]
    public async Task An_account_from_before_never_gets_it_even_if_it_never_played()
    {
        _host.Onboarding = false;
        await _host.RestartAsync();
        Assert.Equal(AccountCreateResult.Created, _host.Accounts.Create("before", Password));
        BsonDocument[] stored = Stored();

        _host.Onboarding = true;
        await _host.RestartAsync();

        Assert.Equal((false, false), (HasOnboardingRaid("before"), HasOnboardingRaid(TestDatabase.AccountName)));
        Assert.Equal(stored, Stored());
        Assert.Equal(AccountCreateResult.Created, _host.Accounts.Create("after", Password));
        Assert.True(HasOnboardingRaid("after"));
    }

    [Fact]
    public async Task Without_its_map_in_the_game_data_new_accounts_go_straight_to_the_menu_and_the_log_says_so()
    {
        // Extracting again without the map leaves its files there, but the manifest no longer lists them.
        _host.GameDataDirectory = GameData("without-map", listed: false);
        await _host.RestartAsync();

        Assert.Equal(AccountCreateResult.Created, _host.Accounts.Create("newcomer", Password));

        Assert.False(HasOnboardingRaid("newcomer"));
        Assert.Contains("the game data has no map for it", _host.Log, StringComparison.Ordinal);
    }

    private bool HasOnboardingRaid(string name) =>
        new AccountStore(_host.Database.Store, _host.Accounts.Find(name)!.UserId).HasOnboardingRaid;

    private BsonDocument[] Stored() =>
        [.. _host.Database.Accounts.Find(FilterDefinition<BsonDocument>.Empty).Sort(Builders<BsonDocument>.Sort.Ascending("_id")).ToEnumerable().Select(account => account["settings"].AsBsonDocument)];

    // A game data folder with the onboarding raid's table, which its manifest lists or not.
    private string GameData(string name, bool listed)
    {
        string folder = Path.Combine(_host.Database.Directory, name);
        string table = MapTables.Onboarding(GameNames.Maps.Onboarding);
        string path = Path.Combine(folder, table);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "[]");
        GameDataManifest manifest = new(GameBuild.GameDataBuildId, "test", listed ? [new GameDataFileEntry(table, new string('0', 64), 0)] : []);
        File.WriteAllText(Path.Combine(folder, GameDataFiles.ManifestFileName), JsonSerializer.Serialize(manifest, GameDataJsonContext.Default.GameDataManifest));
        return folder;
    }
}
