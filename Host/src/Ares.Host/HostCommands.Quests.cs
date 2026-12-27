using System.Globalization;
using Ares.Common.Game.Quests;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    private const string ListQuests = "list";
    private const string AcceptQuest = "accept";
    private const string CompleteQuest = "complete";
    private const string ResetQuests = "reset";
    private const string AllQuests = "all";
    private static readonly string[] s_questCommands = [ListQuests, AcceptQuest, CompleteQuest, ResetQuests];

    // The quest command: a player's quests, and moving them on without playing them.
    private ConsoleCommand Quests => new("quest",
    [
        $"quest <account> {ListQuests} [{AllQuests}]  Show the player's quests; with {AllQuests}, also those that are not open yet",
        $"quest <account> {AcceptQuest} <quest>  Accept a quest for the player, open or not (a quest is its id or its English title)",
        $"quest <account> {CompleteQuest} <quest>  Complete a quest for the player: gives its reward and takes no items",
        $"quest <account> {ResetQuests} <quest>|{AllQuests}  Start a quest, or every quest, over; the player keeps what it gave",
    ], (words, _, reply) => RunGuarded("Quest command", reply, services => QuestCommand(services, words, reply, DateTimeOffset.UtcNow)), MinimumWords: 3,
        Complete: preceding => preceding.Length == 2 ? s_questCommands : []);

    private static void QuestCommand(HostServices services, string[] words, Action<string> reply, DateTimeOffset now)
    {
        if (services.Accounts.Find(words[1]) is not { } account || services.Players.Find(account.UserId) is not { } player)
        {
            reply($"No account {words[1]}.");
            return;
        }

        InventoryStore inventory = player.Inventory;
        string command = words[2].ToLowerInvariant();
        string named = string.Join(' ', words[3..]);
        bool all = named.Equals(AllQuests, StringComparison.OrdinalIgnoreCase);
        if (command == ListQuests && (all || named.Length == 0))
        {
            List(inventory, account.Name, all, reply);
            return;
        }

        if (named.Length == 0 || command == ListQuests || !s_questCommands.Contains(command) || all && command != ResetQuests)
        {
            reply($"Use quest <account> {ListQuests} [{AllQuests}], or {AcceptQuest}, {CompleteQuest} or {ResetQuests} with a quest. Type help for details.");
            return;
        }

        // Some titles have a curly apostrophe, which nobody types.
        QuestDefinition? quest = all ? null : inventory.Catalog.Quests.FirstOrDefault(quest => quest.Id.ToString(CultureInfo.InvariantCulture) == named
            || quest.Description.Title.Replace('’', '\'').Equals(named.Replace('’', '\''), StringComparison.OrdinalIgnoreCase));
        if (quest is null && !all)
        {
            reply($"No quest {named}. quest <account> {ListQuests} {AllQuests} shows them.");
            return;
        }

        (string? refusal, string done) = command switch
        {
            AcceptQuest => (inventory.StartQuest(quest!, now), "accepted"),
            CompleteQuest => (inventory.FinishQuest(quest!, now), "completed"),
            _ => (inventory.ResetQuests(quest), "reset"),
        };
        string name = quest?.Description.Title ?? "Every quest";
        reply(refusal is null ? $"{name} is {done} for {account.Name}. The client shows it from its next return to the menu." : $"{name} is not {done}: {refusal}.");
    }

    private static void List(InventoryStore inventory, string account, bool all, Action<string> reply)
    {
        IReadOnlyList<PlayerQuestLine> quests = inventory.QuestLines();
        reply($"{account} has completed {quests.Count(line => line.State == QuestStatuses.Completed)} of {quests.Count} quests.");
        foreach (PlayerQuestLine line in quests.Where(line => all || line.State is QuestStatuses.Awaiting or QuestStatuses.Accepted))
        {
            string state = line.State switch
            {
                QuestStatuses.Awaiting => "open",
                QuestStatuses.Accepted => line.GoalsDone ? "accepted, can be completed" : "accepted",
                QuestStatuses.Completed => "completed",
                _ => "not open yet",
            };
            reply($"  {line.Quest.Description.Title} ({line.Quest.Id.ToString(CultureInfo.InvariantCulture)}): {state}");
        }
    }
}
