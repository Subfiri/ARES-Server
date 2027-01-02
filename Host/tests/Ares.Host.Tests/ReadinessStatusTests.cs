using System.Text.Json;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Status;

namespace Ares.Host.Tests;

public sealed class ReadinessStatusTests
{
    [Fact]
    public async Task EvaluateAsync_reports_ready_when_mongo_ping_succeeds()
    {
        ReadinessStatus status = await ReadinessStatus.EvaluateAsync(
            mongoPing: _ => Task.FromResult(true),
            matchmakingEnabled: true,
            registration: RegistrationMode.Invite,
            pingTimeout: TimeSpan.FromSeconds(1),
            cancellationToken: TestContext.Current.CancellationToken);

        string json = JsonSerializer.Serialize(status);

        Assert.Equal("/ares/v1/ready", ReadinessStatus.Path);
        Assert.Equal("ready", status.Status);
        Assert.True(status.Ready);
        Assert.True(status.MongoReachable);
        Assert.True(status.Config.MatchmakingEnabled);
        Assert.Equal("invite", status.Config.Registration);
        Assert.DoesNotContain("game_data_loaded", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EvaluateAsync_reports_not_ready_when_mongo_ping_returns_false()
    {
        ReadinessStatus mongoDown = await ReadinessStatus.EvaluateAsync(
            mongoPing: _ => Task.FromResult(false),
            matchmakingEnabled: false,
            registration: RegistrationMode.Off,
            pingTimeout: TimeSpan.FromSeconds(1),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("not_ready", mongoDown.Status);
        Assert.False(mongoDown.Ready);
        Assert.False(mongoDown.MongoReachable);
    }

    [Fact]
    public async Task EvaluateAsync_times_out_and_reports_not_ready_when_mongo_ping_hangs()
    {
        ReadinessStatus status = await ReadinessStatus.EvaluateAsync(
            mongoPing: async ct =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
                return true;
            },
            matchmakingEnabled: false,
            registration: RegistrationMode.Off,
            pingTimeout: TimeSpan.FromMilliseconds(50),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("not_ready", status.Status);
        Assert.False(status.Ready);
        Assert.False(status.MongoReachable);
    }

    [Fact]
    public async Task EvaluateAsync_swallows_ping_exceptions_and_omits_sensitive_fields()
    {
        ReadinessStatus status = await ReadinessStatus.EvaluateAsync(
            mongoPing: _ => Task.FromException<bool>(new InvalidOperationException("mongodb://admin:super-secret-token@host")),
            matchmakingEnabled: false,
            registration: RegistrationMode.Off,
            pingTimeout: TimeSpan.FromSeconds(1),
            cancellationToken: TestContext.Current.CancellationToken);

        string json = JsonSerializer.Serialize(status);

        Assert.Equal("not_ready", status.Status);
        Assert.False(status.Ready);
        Assert.False(status.MongoReachable);
        Assert.DoesNotContain("super-secret-token", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("mongodb://", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("game_data_loaded", json, StringComparison.Ordinal);
        Assert.Contains("\"mongo_reachable\":false", json, StringComparison.Ordinal);
    }
}
