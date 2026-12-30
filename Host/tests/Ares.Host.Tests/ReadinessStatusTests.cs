using System.Text.Json;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Status;

namespace Ares.Host.Tests;

public sealed class ReadinessStatusTests
{
    [Fact]
    public void Evaluate_reports_ready_when_mongo_and_gamedata_are_available()
    {
        ReadinessStatus status = ReadinessStatus.Evaluate(
            mongoPing: () => true,
            gameDataLoaded: true,
            matchmakingEnabled: true,
            registration: RegistrationMode.Invite);

        Assert.Equal("/ares/v1/ready", ReadinessStatus.Path);
        Assert.Equal("ready", status.Status);
        Assert.True(status.Ready);
        Assert.True(status.MongoReachable);
        Assert.True(status.GameDataLoaded);
        Assert.True(status.Config.MatchmakingEnabled);
        Assert.Equal("invite", status.Config.Registration);
    }

    [Fact]
    public void Evaluate_reports_not_ready_when_mongo_ping_fails_or_gamedata_is_missing()
    {
        ReadinessStatus mongoDown = ReadinessStatus.Evaluate(
            mongoPing: () => false,
            gameDataLoaded: true,
            matchmakingEnabled: false,
            registration: RegistrationMode.Off);

        Assert.Equal("not_ready", mongoDown.Status);
        Assert.False(mongoDown.Ready);
        Assert.False(mongoDown.MongoReachable);
        Assert.True(mongoDown.GameDataLoaded);

        ReadinessStatus noData = ReadinessStatus.Evaluate(
            mongoPing: () => true,
            gameDataLoaded: false,
            matchmakingEnabled: true,
            registration: RegistrationMode.Open);

        Assert.Equal("not_ready", noData.Status);
        Assert.False(noData.Ready);
        Assert.True(noData.MongoReachable);
        Assert.False(noData.GameDataLoaded);
    }

    [Fact]
    public void Evaluate_swallows_ping_exceptions_and_serializes_without_sensitive_fields()
    {
        ReadinessStatus status = ReadinessStatus.Evaluate(
            mongoPing: () => throw new InvalidOperationException("mongodb://admin:super-secret-token@host"),
            gameDataLoaded: true,
            matchmakingEnabled: false,
            registration: RegistrationMode.Off);

        string json = JsonSerializer.Serialize(status);

        Assert.Equal("not_ready", status.Status);
        Assert.False(status.Ready);
        Assert.False(status.MongoReachable);
        Assert.DoesNotContain("super-secret-token", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("mongodb://", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"mongo_reachable\":false", json, StringComparison.Ordinal);
        Assert.Contains("\"game_data_loaded\":true", json, StringComparison.Ordinal);
    }
}
