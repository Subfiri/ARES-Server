namespace Ares.Host.Services.Accounts;

/// <summary>Wire string helpers for <see cref="RegistrationMode"/>.</summary>
public static class RegistrationModes
{
    /// <summary>The lowercase wire value (<c>off</c>, <c>invite</c> or <c>open</c>).</summary>
    public static string ToWireValue(this RegistrationMode mode) => mode switch
    {
        RegistrationMode.Invite => "invite",
        RegistrationMode.Open => "open",
        _ => "off",
    };

    /// <summary>Parses <c>off</c>, <c>invite</c> or <c>open</c>.</summary>
    public static bool TryParse(string? value, out RegistrationMode mode)
    {
        switch (value)
        {
            case "off":
                mode = RegistrationMode.Off;
                return true;
            case "invite":
                mode = RegistrationMode.Invite;
                return true;
            case "open":
                mode = RegistrationMode.Open;
                return true;
            default:
                mode = RegistrationMode.Off;
                return false;
        }
    }
}
