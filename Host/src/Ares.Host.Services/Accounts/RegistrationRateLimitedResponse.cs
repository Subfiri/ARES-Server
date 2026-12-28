using System.Text.Json.Serialization;

namespace Ares.Host.Services.Accounts;

/// <summary>429 reply from <c>POST /ares/v1/register</c> carrying the remaining wait in whole seconds.</summary>
/// <param name="Error">Always <c>rate_limited</c>.</param>
/// <param name="RetryAfterSeconds">Seconds the client must wait before trying again.</param>
public sealed record RegistrationRateLimitedResponse(
    [property: JsonPropertyName("error")] string Error,
    [property: JsonPropertyName("retry_after")] long RetryAfterSeconds);
