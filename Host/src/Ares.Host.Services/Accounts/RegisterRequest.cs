using System.Text.Json.Serialization;

namespace Ares.Host.Services.Accounts;

/// <summary>
/// Body of <c>POST /ares/v1/register</c>: the chosen account name, the client-generated SRP-6a salt and verifier
/// (base64), the PBKDF2 iterations used, and an invite code when registration is in <see cref="RegistrationMode.Invite"/> mode.
/// The password never leaves the client.
/// </summary>
public sealed record RegisterRequest(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("salt")] string? Salt,
    [property: JsonPropertyName("verifier")] string? Verifier,
    [property: JsonPropertyName("iterations")] int? Iterations,
    [property: JsonPropertyName("invite")] string? Invite = null);
