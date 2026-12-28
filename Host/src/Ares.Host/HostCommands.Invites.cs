using Ares.Common.Terminal;
using Ares.Host.Services.Accounts;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    private static readonly string[] s_inviteCommands = ["create", "list", "revoke"];

    // The invite command: creates, lists and revokes one-time registration invite codes.
    private ConsoleCommand Invites => new("invite",
    [
        "invite create  Create a one-time registration invite code",
        "invite list  List unused registration invite codes",
        "invite revoke <id|code>  Revoke an unused registration invite code",
    ], (words, _, reply) => RunGuarded("Invite command", reply, services => Invite(services, words, reply)),
        Complete: preceding => preceding.Length == 1 ? s_inviteCommands : []);

    private static void Invite(HostServices services, string[] words, Action<string> reply)
    {
        if (services.Invites is not { } invites)
        {
            reply("Invites are unavailable.");
            return;
        }

        switch (words.Length > 1 ? words[1].ToLowerInvariant() : "")
        {
            case "create" when words.Length == 2:
                (string id, string code) = invites.Create();
                reply($"Invite {id} created: {code} (one-time use)");
                break;
            case "list" when words.Length == 2:
                IReadOnlyList<InviteSummary> all = invites.List();
                foreach (InviteSummary invite in all)
                {
                    string created = DateTimeOffset.FromUnixTimeSeconds(invite.CreatedAt).ToString("yyyy-MM-dd HH:mm:ss 'UTC'", System.Globalization.CultureInfo.InvariantCulture);
                    reply($"{invite.Id}  created {created}");
                }

                reply($"{all.Count} unused invite(s).");
                break;
            case "revoke" when words.Length == 3:
                reply(invites.Revoke(words[2])
                    ? $"Invite {OperatorConsole.SafeText(words[2])} revoked."
                    : $"No unused invite {OperatorConsole.SafeText(words[2])}.");
                break;
            default:
                reply($"Use invite {string.Join('|', s_inviteCommands)}. Type help for details.");
                break;
        }
    }
}
