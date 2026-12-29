using System.Net;
using System.Text.Json;
using Ares.Host.Services.Accounts;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Tests;

/// <summary>What a newly started game receives from the notification stream of its account.</summary>
public sealed class GameStartTests : IAsyncLifetime
{
    private const string FriendName = "friend";
    private const string PlayerName = "player";
    private const string Password = "player-password";

    private readonly HostHarness _host = HostHarness.Synthetic();

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    private Account Tester => new AccountDirectory(_host.Database.Store, TimeProvider.System).Find(TestDatabase.UserId)!;

    [Fact]
    public async Task A_started_game_gets_none_of_the_notifications_sent_to_an_earlier_game()
    {
        (Account friend, _) = await _host.CreateAccount(FriendName);
        string earlierGame = await _host.SignIn();
        _ = await _host.Connect(earlierGame, TestDatabase.UserId);
        _ = _host.Social.RequestFriends(friend, Tester);
        Assert.Single(SocialHarness.Named(await _host.Received(earlierGame), SocialFriendListUpdateNotification.Discriminator));

        string newGame = await _host.SignIn();
        _ = _host.Social.RemoveFriends(friend, Tester);

        JsonElement only = Assert.Single(SocialHarness.Named(await _host.Received(newGame), SocialFriendListUpdateNotification.Discriminator));
        Assert.Equal(FriendListUpdates.Removed, only.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Renewing_the_sign_in_keeps_the_games_notifications()
    {
        AccountDirectory accounts = new(_host.Database.Store, TimeProvider.System);
        Assert.Equal(AccountCreateResult.Created, accounts.Create(PlayerName, Password));
        Account player = accounts.Find(PlayerName)!;
        (Account friend, _) = await _host.CreateAccount(FriendName);
        (string bearer, string refresh) = await _host.LauncherSignIn(PlayerName, Password);
        _ = await _host.Connect(bearer, player.UserId);
        _ = _host.Social.RequestFriends(friend, player);

        HttpResponseMessage renewed = await _host.GameSignIn(("grant_type", "refresh_token"), ("refresh_token", refresh));

        Assert.True(renewed.IsSuccessStatusCode);
        Assert.Single(SocialHarness.Named(await _host.Received(bearer), SocialFriendListUpdateNotification.Discriminator));
    }

    [Fact]
    public async Task A_running_game_that_signs_in_again_misses_nothing_sent_since_its_last_poll()
    {
        (Account friend, _) = await _host.CreateAccount(FriendName);
        string game = await _host.SignIn();
        _ = await _host.Post("/v1/shared/social/party/v2/create", new { }, game);
        JsonElement polled = await HostHarness.Json(await _host.Post("/v1/shared/notifications", new { fromNotificationId = "0" }, game));
        string cursor = polled.GetProperty("nextFromNotificationId").GetString()!;
        _ = _host.Social.RequestFriends(friend, Tester);

        string signedInAgain = await _host.SignIn();
        HttpResponseMessage next = await _host.Post("/v1/shared/notifications", new { fromNotificationId = cursor }, signedInAgain);

        string received = await next.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Single(SocialHarness.Named(received, SocialFriendListUpdateNotification.Discriminator));
    }

    [Fact]
    public async Task A_restarted_game_gets_no_party_arranged_by_its_previous_game()
    {
        string quittingGame = await _host.SignIn();
        _ = await _host.Connect(quittingGame, TestDatabase.UserId);
        Assert.Equal(HttpStatusCode.OK, (await _host.Post("/v1/shared/social/party/leave", new { }, quittingGame)).StatusCode);
        Assert.Single(SocialHarness.Named(await _host.Received(quittingGame), PartyArrangeNotification.Discriminator));

        string restartedGame = await _host.SignIn();
        string beforeCreate = await _host.Received(restartedGame);
        HttpResponseMessage created = await _host.Post("/v1/shared/social/party/v2/create", new { crossplay_enabled = true }, restartedGame);
        JsonElement createdParty = (await HostHarness.Json(created)).GetProperty("party");
        JsonElement arranged = Assert.Single(SocialHarness.Named(await _host.Received(restartedGame), PartyArrangeNotification.Discriminator));

        Assert.Empty(SocialHarness.Named(beforeCreate, PartyArrangeNotification.Discriminator));
        Assert.Equal(createdParty.GetProperty("party_id").GetString(), arranged.GetProperty("party_id").GetString());
    }
}
