using System.Text.Json.Serialization;

namespace Ares.Host.Services.Accounts;

/// <summary>Reply of <c>POST /ares/v1/register</c>.</summary>
public sealed record RegisterResponse([property: JsonPropertyName("name")] string Name);
