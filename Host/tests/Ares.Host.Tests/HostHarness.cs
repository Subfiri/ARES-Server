using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Ares.Common.Archives;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Logging;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Players;
using Ares.Host.Services.Social;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Ares.Host.Tests;

/// <summary>
/// A Host on a test server with its own test database, event log and one shared <see cref="FakeRaidServer"/>
/// behind every raid slot. <see cref="Client"/> is signed in as the database's test account. The Host runs on the real
/// game data and the default content (a real-data test: creating the harness skips the test without the game data), or,
/// from <see cref="Synthetic"/>, on <see cref="SyntheticHost"/>.
/// </summary>
internal sealed class HostHarness : IAsyncLifetime
{
    private readonly StringWriter _log = new();
    private readonly GameDataSet _data;
    private readonly bool _synthetic;
    private WebApplication? _app;
    private HttpClient? _client;

    public HostHarness()
        : this(RealGameData.Require(), synthetic: false)
    {
    }

    private HostHarness(GameDataSet data, bool synthetic)
    {
        _data = data;
        _synthetic = synthetic;
        Starter = new FakeRaidStarter(Raid);
    }

    /// <summary>A harness on the synthetic game data and content, for tests that need no real items.</summary>
    public static HostHarness Synthetic() => new(SyntheticHost.Data, synthetic: true);

    /// <summary>A harness on the real game data and content with map conditions.</summary>
    /// <param name="mapConditions">The map conditions the Host offers (<see cref="HostSettings.MapConditions"/>).</param>
    public static HostHarness With(IReadOnlyList<string> mapConditions) => new() { MapConditions = mapConditions };

    /// <summary>A harness like <see cref="Synthetic()"/> with map conditions and a clock.</summary>
    /// <param name="mapConditions">The map conditions the Host offers (<see cref="HostSettings.MapConditions"/>).</param>
    /// <param name="time">The Host's clock.</param>
    public static HostHarness SyntheticWith(IReadOnlyList<string>? mapConditions, TimeProvider time) =>
        new(SyntheticHost.Data, synthetic: true) { MapConditions = mapConditions, Time = time };

    /// <summary>A harness like <see cref="Synthetic()"/> with self-registration mode configured.</summary>
    public static HostHarness SyntheticWith(RegistrationMode registration) =>
        new(SyntheticHost.Data, synthetic: true) { Registration = registration };

    /// <summary>A harness like <see cref="Synthetic()"/> with content of its own and a clock.</summary>
    /// <param name="content">Writes the content files to a folder and loads them.</param>
    /// <param name="time">The Host's clock.</param>
    public static HostHarness SyntheticFrom(Func<string, AresContent> content, TimeProvider time) =>
        new(SyntheticHost.Data, synthetic: true) { SyntheticContent = content, Time = time };

    private Func<string, AresContent> SyntheticContent { get; init; } = SyntheticHost.Content;

    // None unless a test asks for them.
    private IReadOnlyList<string>? MapConditions { get; init; } = [];

    private RegistrationMode Registration { get; init; } = RegistrationMode.Off;

    /// <summary>The Host's clock.</summary>
    public TimeProvider Time { get; private init; } = TimeProvider.System;

    public TestDatabase Database { get; } = new();

    public FakeRaidServer Raid { get; } = new();

    /// <summary>Hands the Host <see cref="Raid"/> for every raid it starts.</summary>
    public FakeRaidStarter Starter { get; }

    /// <summary>The Host's <see cref="HostSettings.PartyMaxSize"/> from its next start on, or null for the default.</summary>
    public int? PartyMaxSize { get; set; }

    /// <summary>The Host's <see cref="HostSettings.Onboarding"/> from its next start on.</summary>
    public bool Onboarding { get; set; } = true;

    /// <summary>The Host's <see cref="HostConfiguration.GameDataDirectory"/> from its next start on; it only looks there for the onboarding raid's map.</summary>
    public string? GameDataDirectory { get; set; }

    /// <summary>The Host's JSON event log so far.</summary>
    public string Log => _log.ToString();

    private WebApplication App => _app!;

    /// <summary>A client signed in as <see cref="TestDatabase.UserId"/>.</summary>
    public HttpClient Client => _client!;

    public PlayerRegistry Players => App.Services.GetRequiredService<PlayerRegistry>();

    public SocialService Social => App.Services.GetRequiredService<SocialService>();

    public AccountDirectory Accounts => App.Services.GetRequiredService<AccountDirectory>();

    public InviteDirectory Invites => App.Services.GetRequiredService<InviteDirectory>();

    /// <summary>The inventory catalogue the Host serves.</summary>
    public InventoryCatalog Catalog => App.Services.GetRequiredService<InventoryCatalog>();

    public async ValueTask InitializeAsync()
    {
        await Starter.StartAsync(TestContext.Current.CancellationToken);
        await StartHost();
    }

    /// <summary>
    /// Stops the Host and starts a new one on the same database and Raid server, running <paramref name="whileStopped"/> in between.
    /// </summary>
    public async Task RestartAsync(Action? whileStopped = null)
    {
        _client!.Dispose();
        await _app!.DisposeAsync();
        whileStopped?.Invoke();
        await StartHost();
    }

    private async Task StartHost()
    {
        HostConfiguration configuration = new()
        {
            Settings = new HostSettings
            {
                PublicOrigin = "http://127.0.0.1:18080",
                IdentityKey = [.. "identity-key-identity-key-identity-key"u8],
                ArchiveKeys = ArchiveKeys.Parse(ArchiveKeysTests.DummyFile),
                MongoDbUri = TestDatabase.ConnectionUri,
                MongoDbDatabase = Database.Name,
                StashUpgrades = StashUpgradePrices.Of(ShippedContent.Value.Stash),
                RouteDelayScale = 0,
                MapConditions = MapConditions,
                Registration = Registration,
                Onboarding = Onboarding,
            },
            GameDataDirectory = GameDataDirectory,
            Content = ShippedContent.Value,
            Bind = IPAddress.Loopback,
            Port = 18080,
        };
        if (_synthetic)
        {
            AresContent content = SyntheticContent(Path.Combine(Database.Directory, "content"));
            configuration = configuration with
            {
                Content = content,
                Settings = configuration.Settings with { StashUpgrades = StashUpgradePrices.Of(content.Stash), SkillResetCoins = SyntheticHost.SkillResetCoins },
            };
        }

        if (PartyMaxSize is { } partyMaxSize)
        {
            configuration = configuration with { Settings = configuration.Settings with { PartyMaxSize = partyMaxSize } };
        }

        _ = Database.Store;
        _app = HostApplication.Build(configuration, new JsonEventLog(_log), _data, Time, Starter,
            configureBuilder: builder => builder.WebHost.UseTestServer());
        await _app.StartAsync(TestContext.Current.CancellationToken);
        _client?.Dispose();
        _client = _app.GetTestClient();
        _client.DefaultRequestHeaders.Authorization = AuthenticationHeaderValue.Parse(await SignIn());
    }

    public HttpClient Anonymous() => App.GetTestClient();

    public InventoryStore HostInventory() => Players.Find(TestDatabase.UserId)!.Inventory;

    public async Task<string> SignIn()
    {
        string key = new AccountDirectory(Database.Store, Time).IssueLaunchKey(TestDatabase.UserId);
        using HttpClient client = Anonymous();
        JsonElement token = await Json(await client.PostAsync("/oauth2/token",
            new FormUrlEncodedContent([new KeyValuePair<string, string>("grant_type", "external"), new KeyValuePair<string, string>("client_secret", key)]), TestContext.Current.CancellationToken));
        return "Bearer " + token.GetProperty("access_token").GetString();
    }

    public async Task<(string Bearer, string Refresh)> LauncherSignIn(string name, string password)
    {
        SignInFinishResponse result = await FinishLauncherSignIn(name, password, purpose: null);
        JsonElement token = await Json(await GameSignIn(("grant_type", "external"), ("client_secret", result.LaunchKey!)));
        return ("Bearer " + token.GetProperty("access_token").GetString(), token.GetProperty("refresh_token").GetString()!);
    }

    /// <summary>Signs in as the launcher does for its own endpoints; returns the launcher token as a bearer header value.</summary>
    public async Task<string> LauncherBearer(string name, string password)
    {
        SignInFinishResponse result = await FinishLauncherSignIn(name, password, SignInService.LauncherPurpose);
        Assert.Null(result.LaunchKey);
        return "Bearer " + result.LauncherToken;
    }

    private async Task<SignInFinishResponse> FinishLauncherSignIn(string name, string password, string? purpose)
    {
        using HttpClient client = Anonymous();
        BigInteger secret = Srp.Number(RandomNumberGenerator.GetBytes(32));
        byte[] clientPublic = Srp.Pad(BigInteger.ModPow(Srp.G, secret, Srp.N));
        HttpResponseMessage started = await client.PostAsJsonAsync(SignInService.StartPath, new { name, a = Convert.ToBase64String(clientPublic) },
            TestContext.Current.CancellationToken);
        SignInStartResponse challenge = (await started.Content.ReadFromJsonAsync<SignInStartResponse>(TestContext.Current.CancellationToken))!;
        (byte[] proof, byte[] serverProof) = SrpClient.Prove(name, password, secret, clientPublic, challenge);
        HttpResponseMessage finished = await client.PostAsJsonAsync(SignInService.FinishPath,
            new { session = challenge.Session, proof = Convert.ToBase64String(proof), purpose }, TestContext.Current.CancellationToken);
        SignInFinishResponse result = (await finished.Content.ReadFromJsonAsync<SignInFinishResponse>(TestContext.Current.CancellationToken))!;
        Assert.Equal(serverProof, Convert.FromBase64String(result.Proof));
        return result;
    }

    public async Task<HttpResponseMessage> GameSignIn(params (string Name, string Value)[] fields)
    {
        using HttpClient client = Anonymous();
        return await client.PostAsync("/oauth2/token", new FormUrlEncodedContent(fields.Select(field => new KeyValuePair<string, string>(field.Name, field.Value))),
            TestContext.Current.CancellationToken);
    }

    public async Task<HttpResponseMessage> Get(string path, string authorization)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(authorization);
        using HttpClient client = Anonymous();
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Posts <paramref name="body"/> as JSON on <see cref="Client"/>, as another player when <paramref name="authorization"/> is given, and with the id
    /// <paramref name="requestId"/>, which a request keeps when the game sends it again.
    /// </summary>
    public async Task<HttpResponseMessage> Post(string path, object body, string? authorization = null, string? requestId = null)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, path);
        request.Content = JsonContent.Create(body);
        if (requestId is not null)
        {
            request.Headers.Add(RequestHeaders.RequestId, requestId);
        }

        if (authorization is not null)
        {
            request.Headers.Authorization = AuthenticationHeaderValue.Parse(authorization);
        }

        return await Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public async Task<JsonElement> GetJson(string path)
    {
        return await Json(await Client.GetAsync(path, TestContext.Current.CancellationToken));
    }

    public static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return document.RootElement.Clone();
    }

    /// <summary>Starts a ticket for TheDam and returns its id.</summary>
    public async Task<string> StartMatch(string bearer)
    {
        HttpResponseMessage response = await Post("/v1/shared/match/start", new { matchmakingScenario = "TheDam" }, bearer);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await Json(response)).GetProperty("ticketId").GetString()!;
    }

    /// <summary>
    /// Equips a Looting Mk1 augment with the duck in its backpack and a Combat Mk1 in the stash, then reserves a raid
    /// for that loadout. Returns the reserved ticket and a menu request swapping the augments.
    /// </summary>
    public async Task<(string Bearer, InventoryStore Store, string Ticket, InventoryOperationsRequest Swap)> ReserveLootingAugment()
    {
        string bearer = await SignIn();
        InventoryStore store = HostInventory();
        PlayerInventory state = store.Inventory;
        OwnedItem duck = Assert.Single(state.Stash.Items);
        OwnedItem combat = duck with { InstanceId = "combat", Type = ItemTechnicalNames.CombatMk1 };
        OwnedItem looting = duck with { InstanceId = "looting", Type = ItemTechnicalNames.LootingMk1 };
        store.Import(state with
        {
            Stash = state.Stash with { Items = [combat] },
            Loadout = state.Loadout with { Augment = looting, Backpack = new PlayerItemContainer([duck with { Slot = 0 }]) },
        }, state.Revision);
        InventorySnapshot snapshot = store.Snapshot;
        string augmentSlot = snapshot.Items.Single(item => item.GameAssetId == TestCatalog.AugmentContentSlot).InstanceId;
        string stashSlot = snapshot.Items.Single(item => item.GameAssetId == TestCatalog.StashContainer).Slots[0];
        InventoryItem frame = snapshot.Items.Single(item => item.GameAssetId == TestCatalog.AugmentFrames[TestCatalog.Asset(ItemTechnicalNames.CombatMk1)]);
        InventoryItem backpack = snapshot.Items.Single(item => frame.Slots.Contains(item.InstanceId)
            && TestCatalog.Definitions.StandardBranch(item.GameAssetId) == TestCatalog.Branches.Backpack);
        string backpackSlot = snapshot.Items.Single(item => item.InstanceId == backpack.Slots[0]).Slots[0];
        InventoryOperationsRequest swap = new(
            [new SetItemParents(combat.InstanceId, [augmentSlot]), new SetItemParents(looting.InstanceId, [stashSlot]),
                new SetItemParents(duck.InstanceId, [backpackSlot])], "");
        await Post("/v1/shared/social/party/v2/create", new { });
        string ticket = await StartMatch(bearer);
        Assert.Equal(HttpStatusCode.OK, (await Post("/v1/shared/match/status", new { ticketId = ticket }, bearer)).StatusCode);
        Assert.Equal(ticket, store.ReservedTicketId);
        return (bearer, store, ticket, swap);
    }

    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }

        await Starter.DisposeAsync();
        Database.Dispose();
        await _log.DisposeAsync();
    }
}
