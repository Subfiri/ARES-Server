using System.Globalization;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    private const string SetResearchPoints = "points";
    private const string CompleteResearch = "complete";
    private const string AllResearches = "all";
    private static readonly string[] s_researchCommands = [SetResearchPoints, CompleteResearch];

    // The research command: a player's research points and amplified researches, and changing both without playing for them.
    private ConsoleCommand Research => new("research",
    [
        "research <account>  Show the player's research points and amplified researches",
        $"research <account> {SetResearchPoints} <amount>  Set the player's research points",
        $"research <account> {CompleteResearch} <research>|{AllResearches}  Complete an amplified research for the player, or every one: takes no points and no items (a research is its English name)",
    ], (words, _, reply) => RunGuarded("Research command", reply, services => ResearchCommand(services, words, reply)), MinimumWords: 2,
        Complete: preceding => preceding.Length == 2 ? s_researchCommands : []);

    private static void ResearchCommand(HostServices services, string[] words, Action<string> reply)
    {
        if (services.Accounts.Find(words[1]) is not { } account || services.Players.Find(account.UserId) is not { } player)
        {
            reply($"No account {words[1]}.");
            return;
        }

        ResearchForPlayer(account.Name, player.Inventory, words[2..], DateTimeOffset.UtcNow, reply);
    }

    internal static void ResearchForPlayer(string account, InventoryStore inventory, string[] args, DateTimeOffset now, Action<string> reply)
    {
        switch (args)
        {
            case []:
                ListResearches(account, inventory, reply);
                break;
            case [{ } command, { } amount] when command.Equals(SetResearchPoints, StringComparison.OrdinalIgnoreCase)
                && long.TryParse(amount, NumberStyles.None, CultureInfo.InvariantCulture, out long points):
                reply(inventory.SetResearchPoints(points, now) is { } refusal ? $"The research points stay as they are: {refusal}."
                    : $"{account} now has {points} research points. The client shows them from its next return to the menu.");
                break;
            case [{ } command, _, ..] when command.Equals(CompleteResearch, StringComparison.OrdinalIgnoreCase):
                FinishResearches(account, inventory, string.Join(' ', args[1..]), now, reply);
                break;
            default:
                reply($"Use research <account> [{SetResearchPoints} <amount> | {CompleteResearch} <research>|{AllResearches}]. Type help for details.");
                break;
        }
    }

    private static void ListResearches(string account, InventoryStore inventory, Action<string> reply)
    {
        IReadOnlyList<(AmplifiedResearch Research, ResearchStep Step)> researches = inventory.ResearchLines();
        reply($"{account} has {inventory.ResearchPoints} research points and has completed {researches.Count(line => line.Step == ResearchStep.Completed)} of {researches.Count} amplified researches.");
        foreach ((AmplifiedResearch research, ResearchStep step) in researches)
        {
            string state = step switch
            {
                ResearchStep.Quest => "its quest is accepted",
                ResearchStep.Craft => "its quest is completed, and it can be bought at the Research Station",
                ResearchStep.Completed => "completed",
                _ => "not started",
            };
            reply($"  {research.Name}: {state}");
        }
    }

    private static void FinishResearches(string account, InventoryStore inventory, string named, DateTimeOffset now, Action<string> reply)
    {
        bool all = named.Equals(AllResearches, StringComparison.OrdinalIgnoreCase);
        AmplifiedResearch[] researches =
        [
            .. inventory.ResearchLines().Where(line => all ? line.Step != ResearchStep.Completed : line.Research.Name.Equals(named, StringComparison.OrdinalIgnoreCase))
                .Select(line => line.Research),
        ];
        if (researches.Length == 0)
        {
            reply(all ? $"{account} has completed every amplified research already." : $"No research {OperatorConsole.SafeText(named)}. research <account> shows them.");
            return;
        }

        foreach (AmplifiedResearch research in researches)
        {
            reply(inventory.FinishResearch(research, now) is { } refusal ? $"{research.Name} is not completed: {refusal}."
                : $"{research.Name} is completed for {account}. The client shows it from its next return to the menu.");
        }
    }
}
