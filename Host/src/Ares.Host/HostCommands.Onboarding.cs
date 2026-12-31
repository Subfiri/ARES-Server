namespace Ares.Host;

/// <summary>The part of the <c>account</c> command that sends a player through the first start of a new account.</summary>
internal sealed partial class HostCommands
{
    private const string OnboardingCommand = "onboarding";
    private const string OnboardingOff = "off";

    private static void Onboarding(HostServices services, string name, bool begin, Action<string> reply)
    {
        if (services.Accounts.Find(name) is not { } account || services.Players.Find(account.UserId) is not { Settings: var settings })
        {
            reply($"No account {name}.");
            return;
        }

        if (begin)
        {
            settings.BeginFirstStart();
            reply($"Account {account.Name} goes through the first start of a new account. Its inventory stays as it is.");
        }
        else if (settings.SkipFirstStart())
        {
            reply($"The first start of account {account.Name} is done.");
        }
        else
        {
            reply($"Account {account.Name} has no first start to skip.");
            return;
        }

        // The client reads its keys and flags when it signs in.
        if (services.Players.Online(account.UserId) is not null)
        {
            reply($"{account.Name} is signed in and has to restart the game before anything changes.");
        }
    }
}
