namespace Ares.Structs.Backend;

/// <summary>
/// Headers the game puts on every backend request. When no answer came, or one with a status of 500 and above, it sends the same
/// request again after half a second, up to five times with growing waits.
/// </summary>
public static class RequestHeaders
{
    /// <summary>A new id for every request. A request that is sent again keeps its id.</summary>
    public const string RequestId = "x-embark-request-id";

    /// <summary>Which repetition of the request this is, from 1. The first time it is absent.</summary>
    public const string RetryAttempt = "retry-attempt";
}
