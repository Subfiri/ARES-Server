using System.Globalization;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Persistence;
using Ares.Host.Services.Players;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    private const string ShowExpedition = "show";
    private const string BuildCaravan = "build";
    private const string SignUpForExpedition = "signup";
    private const string DepartNow = "depart";
    private const string WithQuests = "quests";
    private const string ListCopies = "copies";
    private const string RestoreCopy = "restore";
    private const string CancelSignUp = "cancel";
    private static readonly string[] s_expeditionCommands = [ShowExpedition, BuildCaravan, SignUpForExpedition, CancelSignUp, DepartNow, ListCopies, RestoreCopy];

    // The expedition command: where a player is with the Expeditions, getting them there without playing, and taking a departure back.
    private ConsoleCommand Expeditions => new("expedition",
    [
        $"expedition <account> {ShowExpedition}  Show the caravan, the state of the departure, and what the departures so far gave",
        $"expedition <account> {BuildCaravan}  Finish the caravan up to the departure; takes no items",
        $"expedition <account> {SignUpForExpedition}  Sign the player up, as the game does; needs an open window (event on Expeditions opens one for good)",
        $"expedition <account> {CancelSignUp}  Take the sign-up back; the caravan stays",
        $"expedition <account> {DepartNow} [{WithQuests}]  Leave now, as the game does once the window is over: takes the stash, the level and more, see the docs; with {WithQuests}, those start over too",
        $"expedition <account> {ListCopies}  List the copies of the account from right before each departure",
        $"expedition <account> {RestoreCopy} <number>  Put the account back to one of them; how it is now is kept as another copy",
    ], (words, _, reply) => RunGuarded("Expedition command", reply, services => ExpeditionCommand(services, words, reply, DateTimeOffset.UtcNow)), MinimumWords: 3,
        Complete: preceding => preceding.Length == 2 ? s_expeditionCommands : []);

    private static void ExpeditionCommand(HostServices services, string[] words, Action<string> reply, DateTimeOffset now)
    {
        if (services.Accounts.Find(words[1]) is not { } account || services.Players.Find(account.UserId) is not { } player)
        {
            reply($"No account {words[1]}.");
            return;
        }

        ExpeditionForPlayer(account.Name, player, words, reply, now);
    }

    internal static void ExpeditionForPlayer(string name, PlayerServices player, string[] words, Action<string> reply, DateTimeOffset now)
    {
        string option = words.Length == 4 ? words[3].ToLowerInvariant() : "";
        switch (words[2].ToLowerInvariant())
        {
            case ShowExpedition when words.Length == 3:
                Show(player.Inventory.ExpeditionLine(now));
                break;
            case BuildCaravan when words.Length == 3:
                Tell(player.Inventory.BuildCaravan(now), $"The caravan of {name} is built. The client shows it from its next return to the menu.");
                break;
            case SignUpForExpedition when words.Length == 3:
                Tell(player.Inventory.SignUpForExpedition(now), $"{name} is signed up. The client shows it from its next return to the menu.");
                break;
            case CancelSignUp when words.Length == 3:
                Tell(player.Inventory.CancelExpedition(), $"{name} is no longer signed up. The client shows it from its next return to the menu.");
                break;
            case DepartNow when words.Length == 3 || option == WithQuests:
                Tell(Depart(player, option == WithQuests, now), $"{name} departed. The client has to be started again.");
                break;
            case ListCopies when words.Length == 3:
                ShowCopies(player.Inventory.ExpeditionCopies());
                break;
            case RestoreCopy when int.TryParse(option, NumberStyles.None, CultureInfo.InvariantCulture, out int number):
                IReadOnlyList<ExpeditionCopyLine> copies = player.Inventory.ExpeditionCopies();
                Tell(number < 1 || number > copies.Count ? $"there is no copy {number}" : player.Inventory.RestoreExpeditionCopy(copies[number - 1], now),
                    $"{name} has what copy {number} holds. The client has to be started again.");
                break;
            default:
                reply($"Use expedition <account> with one of {string.Join(", ", s_expeditionCommands)}. Type help for details.");
                break;
        }

        return;

        void Tell(string? refusal, string done) => reply(refusal is null ? done : $"Nothing changed: {refusal}.");

        void Show(PlayerExpeditionLine line)
        {
            reply(line.Caravan is not { } caravan ? "No Expedition to build a caravan for."
                : $"Caravan {caravan.Id}: {line.StepsDone} of {caravan.Steps.Count - 1} steps, {line.Status.State}{(line.IsUnlocked ? "" : " (the player has not reached the level for it)")}");
            reply($"Departed {line.Status.CompletedExpeditions} times: {line.SkillPoints} skill points, buff {line.Status.CurrentTier}, the next departure gives buff {line.Status.NextTier}");
        }

        void ShowCopies(IReadOnlyList<ExpeditionCopyLine> copies)
        {
            if (copies.Count == 0)
            {
                reply($"No copies of {name}.");
            }

            for (int index = 0; index < copies.Count; index++)
            {
                string time = DateTimeOffset.FromUnixTimeMilliseconds(copies[index].Time).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                reply($"{index + 1}  {time} UTC, before a {copies[index].Reason}");
            }
        }
    }

    // Through the same gate as the game's own request, so that nobody leaves while they are queued or in a raid.
    private static string? Depart(PlayerServices player, bool resetQuests, DateTimeOffset now) =>
        player.Inventory.ExpeditionLine(now).Status.State != ExpeditionStates.Depart ? "the player is not signed up, or the window still runs"
            : player.Matchmaking.ChangeInventoryAsync(null, inventory => inventory.Depart(resetQuests, now), CancellationToken.None, whenIdle: true).GetAwaiter().GetResult().Body is ErrorResponse error
                ? error.Error : null;
}
