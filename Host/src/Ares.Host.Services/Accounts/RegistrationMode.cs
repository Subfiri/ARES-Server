namespace Ares.Host.Services.Accounts;

/// <summary>Whether players can register their own accounts through <c>POST /ares/v1/register</c>.</summary>
public enum RegistrationMode
{
    /// <summary>Self-registration is disabled.</summary>
    Off,

    /// <summary>Players register with a one-time invite code created on the Host console.</summary>
    Invite,

    /// <summary>Anyone can register an account.</summary>
    Open,
}
