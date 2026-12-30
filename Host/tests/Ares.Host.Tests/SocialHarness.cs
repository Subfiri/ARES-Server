using System.Text.Json;
using Ares.Host.Services.Accounts;

namespace Ares.Host.Tests;

/// <summary>Extra accounts and notification reads for tests with several players.</summary>
internal static class SocialHarness
{
    extension(HostHarness host)
    {
        /// <summary>Creates an account and signs its game in; returns it with its bearer token.</summary>
        public async Task<(Account Account, string Bearer)> CreateAccount(string name)
        {
            AccountDirectory accounts = new(host.Database.Store, host.Time);
            Assert.Equal(AccountCreateResult.Created, accounts.Create(name, name + "-password"));
            Account account = accounts.Find(name)!;
            JsonElement token = await HostHarness.Json(await host.GameSignIn(("grant_type", "external"), ("client_secret", accounts.IssueLaunchKey(account.UserId))));
            return (account, "Bearer " + token.GetProperty("access_token").GetString());
        }

        /// <summary>Starts a notifications poll, as the client keeps one open, and waits until the player counts as connected.</summary>
        public async Task<Task<HttpResponseMessage>> Connect(string bearer, long userId)
        {
            Task<HttpResponseMessage> poll = host.Post("/v1/shared/notifications", new { fromNotificationId = "0" }, bearer);
            await Waiting.Until(() => host.Players.Online(userId) is not null);
            return poll;
        }

        /// <summary>
        /// Every notification the player (the tester when <paramref name="bearer"/> is null) has received so far, as raw
        /// JSON; waits for the first one.
        /// </summary>
        public async Task<string> Received(string? bearer)
        {
            HttpResponseMessage response = await host.Post("/v1/shared/notifications", new { fromNotificationId = "0" }, bearer);
            return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        }
    }

    /// <summary>The payloads of the received notifications named <paramref name="name"/>.</summary>
    public static JsonElement[] Named(string received, string name)
    {
        using JsonDocument document = JsonDocument.Parse(received);
        return [.. document.RootElement.GetProperty("notifications").EnumerateArray()
            .Where(item => item.GetProperty("name").GetString() == name).Select(item => item.GetProperty("payload").Clone())];
    }
}
