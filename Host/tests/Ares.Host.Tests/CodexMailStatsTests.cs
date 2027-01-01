using System.Net;
using System.Text.Json;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Backend.Social;

namespace Ares.Host.Tests;

public sealed class CodexMailStatsTests : IAsyncLifetime
{
    private readonly HostHarness _host = HostHarness.Synthetic();

    public ValueTask InitializeAsync() => _host.InitializeAsync();

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task Codex_mail_and_player_stats_routes_require_sign_in_and_return_deterministic_skeletons()
    {
        using HttpClient anonymous = _host.Anonymous();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(ProgressionPaths.CodexEntries, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(SocialPaths.InboxMessages, new StringContent("{}"), TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync(ProgressionPaths.PlayerStats, new StringContent("{}"), TestContext.Current.CancellationToken)).StatusCode);

        JsonElement codex = await _host.GetJson(ProgressionPaths.CodexEntries);
        Assert.Equal(JsonValueKind.Object, codex.ValueKind);
        Assert.NotEmpty(codex.GetProperty("entries").EnumerateArray());
        Assert.All(codex.GetProperty("entries").EnumerateArray(), text => Assert.False(text.GetProperty("unlocked").GetBoolean()));

        using HttpResponseMessage inbox = await _host.Post(SocialPaths.InboxMessages, new { });
        Assert.Equal(HttpStatusCode.OK, inbox.StatusCode);
        Assert.Equal("""{"messages":[]}""", await inbox.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using HttpResponseMessage stats = await _host.Post(ProgressionPaths.PlayerStats, new { });
        Assert.Equal(HttpStatusCode.OK, stats.StatusCode);
        JsonElement[] scopes = [.. JsonElement.Parse(await stats.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).GetProperty("scopedPlayerStats").EnumerateArray()];
        Assert.Equal([PlayerStatScopeKinds.Global, PlayerStatScopeKinds.Raider], scopes.Select(scope => scope.GetProperty("scope").GetProperty("discriminant").GetString()));

        JsonElement rounds = await _host.GetJson(ProgressionPaths.RoundStats);
        Assert.Empty(rounds.GetProperty("rounds").EnumerateArray());
    }
}
