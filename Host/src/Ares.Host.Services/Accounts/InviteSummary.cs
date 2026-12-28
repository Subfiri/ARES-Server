namespace Ares.Host.Services.Accounts;

/// <summary>An unused one-time invite code as the operator sees it in listings.</summary>
/// <param name="Id">Short identifier used to revoke the invite.</param>
/// <param name="CreatedAt">Unix seconds when the invite was created.</param>
public sealed record InviteSummary(string Id, long CreatedAt);
