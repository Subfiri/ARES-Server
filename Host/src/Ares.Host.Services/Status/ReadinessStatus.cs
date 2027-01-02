using System.Text.Json.Serialization;
using Ares.Host.Services.Accounts;

namespace Ares.Host.Services.Status;

/// <summary>
/// Non-sensitive readiness payload reporting MongoDB connectivity and safe configuration flags.
/// Never includes tokens, credentials, connection URIs, file paths, or exception messages.
/// </summary>
public sealed record ReadinessStatus(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("ready")] bool Ready,
    [property: JsonPropertyName("mongo_reachable")] bool MongoReachable,
    [property: JsonPropertyName("config")] ReadinessFlags Config)
{
    /// <summary>Readiness check endpoint path.</summary>
    public const string Path = "/ares/v1/ready";

    /// <summary>Default timeout for the MongoDB ping probe so readiness never hangs when MongoDB is gone.</summary>
    private static readonly TimeSpan s_defaultPingTimeout = TimeSpan.FromSeconds(2);

    /// <summary>Asynchronously evaluates Host readiness with a short ping timeout, without throwing or leaking error details.</summary>
    public static async Task<ReadinessStatus> EvaluateAsync(
        Func<CancellationToken, Task<bool>> mongoPing,
        bool matchmakingEnabled,
        RegistrationMode registration,
        TimeSpan? pingTimeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mongoPing);

        TimeSpan effectiveTimeout = pingTimeout ?? s_defaultPingTimeout;
        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(effectiveTimeout);

        bool mongoReachable;
        try
        {
            mongoReachable = await mongoPing(timeoutCts.Token).WaitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            mongoReachable = false;
        }

        return new ReadinessStatus(
            mongoReachable ? "ready" : "not_ready",
            mongoReachable,
            mongoReachable,
            new ReadinessFlags(matchmakingEnabled, registration.ToWireValue()));
    }
}

/// <summary>Safe boolean/enum configuration flags exposed by <see cref="ReadinessStatus"/>.</summary>
public sealed record ReadinessFlags(
    [property: JsonPropertyName("matchmaking_enabled")] bool MatchmakingEnabled,
    [property: JsonPropertyName("registration")] string Registration);
