using System.Globalization;
using Ares.Common.Game.Trials;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    private const string ListTrials = "list";
    private const string AddTrialPoints = "add";
    private const string EndTrialWeek = "end-week";
    private static readonly string[] s_trialCommands = [ListTrials, AddTrialPoints, EndTrialWeek];

    // The trial command: a player's Trials of the week, and trying out stars and ranks without playing.
    private ConsoleCommand Trials => new("trial",
    [
        $"trial <account> {ListTrials}  Show the Trials of the week with the player's points and stars, and their rank",
        $"trial <account> {AddTrialPoints} <trial> <points>  Add points in a Trial of the week and give the rewards of the stars they reach (a trial is its number in the list or its id)",
        $"trial <account> {EndTrialWeek}  End the week for the player now: moves their rank, and they can earn the week's points again",
    ], (words, _, reply) => RunGuarded("Trial command", reply, services => TrialCommand(services, words, reply, DateTimeOffset.UtcNow)), MinimumWords: 3,
        Complete: preceding => preceding.Length == 2 ? s_trialCommands : []);

    private static void TrialCommand(HostServices services, string[] words, Action<string> reply, DateTimeOffset now)
    {
        if (services.Accounts.Find(words[1]) is not { } account || services.Players.Find(account.UserId) is not { } player)
        {
            reply($"No account {words[1]}.");
            return;
        }

        TrialsForPlayer(player.Inventory, words[2..], reply, now);
    }

    internal static void TrialsForPlayer(InventoryStore inventory, string[] words, Action<string> reply, DateTimeOffset now)
    {
        IReadOnlyList<PlayerTrialLine> trials = inventory.TrialLines(now);
        if (trials.Count == 0)
        {
            reply("There are no Trials now.");
            return;
        }

        string? refusal = null;
        switch (words[0].ToLowerInvariant())
        {
            case ListTrials when words.Length == 1:
                break;
            case EndTrialWeek when words.Length == 1:
                refusal = inventory.EndTrialWeek(now);
                break;
            case AddTrialPoints when words.Length == 3 && long.TryParse(words[2], NumberStyles.None, CultureInfo.InvariantCulture, out long points) && points > 0:
                if (ChosenTrial(trials, words[1]) is not { } trial)
                {
                    reply($"No Trial {words[1]} this week. trial <account> {ListTrials} shows them.");
                    return;
                }

                refusal = inventory.AddTrialPoints(trial, points, now);
                break;
            default:
                reply($"Use trial <account> {ListTrials}, {AddTrialPoints} with a Trial and points, or {EndTrialWeek}. Type help for details.");
                return;
        }

        if (refusal is not null)
        {
            reply($"Nothing changed: {refusal}.");
            return;
        }

        foreach ((int index, PlayerTrialLine line) in inventory.TrialLines(now).Index())
        {
            reply($"{index + 1}. {line.Title}: {line.Points} points, {line.Stars} of {line.Trial.Stars.Count} stars ({line.Trial.Id})");
        }

        reply($"Rank: {inventory.TrialRankTitle(now)}. The client shows changes from its next sign-in or raid.");
    }

    private static Trial? ChosenTrial(IReadOnlyList<PlayerTrialLine> trials, string name) =>
        trials.Where((line, index) => name == (index + 1).ToString(CultureInfo.InvariantCulture) || name == line.Trial.Id.ToString(CultureInfo.InvariantCulture))
            .Select(line => line.Trial).FirstOrDefault();
}
