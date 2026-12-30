using System.Text.Json.Serialization;
using Ares.Host.Services.Accounts;

namespace Ares.Host.Services.Status;

/// <summary>
/// Non-sensitive readiness payload reporting MongoDB connectivity, game data load state, and safe configuration flags.
/// Never includes tokens, credentials, connection URIs, file paths, or exception messages.
/// </summary>
public sealed record ReadinessStatus(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("ready")] bool Ready,
    [property: JsonPropertyName("mongo_reachable")] bool MongoReachable,
    [property: JsonPropertyName("game_data_loaded")] bool GameDataLoaded,
    [property: JsonPropertyName("config")] ReadinessFlags Config)
{
    /// <summary>Readiness check endpoint path.</summary>
    public const string Path = "/ares/v1/ready";

    /// <summary>Evaluates Host readiness without throwing or leaking probe error details.</summary>
    public static ReadinessStatus Evaluate(
        Func<bool> mongoPing,
        bool gameDataLoaded,
        bool matchmakingEnabled,
        RegistrationMode registration)
    {
        ArgumentNullException.ThrowIfNull(mongoPing);

        bool mongoReachable;
        try
        {
            mongoReachable = mongoPing();
        }
        catch (Exception)
        {
            mongoReachable = false;
        }

        bool ready = mongoReachable && gameDataLoaded;
        return new ReadinessStatus(
            ready ? "ready" : "not_ready",
            ready,
            mongoReachable,
            gameDataLoaded,
            new ReadinessFlags(matchmakingEnabled, registration.ToWireValue()));
    }
}

/// <summary>Safe boolean/enum configuration flags exposed by <see cref="ReadinessStatus"/>.</summary>
public sealed record ReadinessFlags(
    [property: JsonPropertyName("matchmaking_enabled")] bool MatchmakingEnabled,
    [property: JsonPropertyName("registration")] string Registration);
