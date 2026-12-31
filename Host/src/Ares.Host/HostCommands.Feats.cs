using System.Globalization;
using Ares.Common.Game.Quests;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    private const string ListFeats = "list";
    private const string CompleteFeats = "complete";
    private const string ResetFeats = "reset";
    private const string RollFeats = "roll";
    private const string AllFeats = "all";
    private static readonly string[] s_featCommands = [ListFeats, CompleteFeats, ResetFeats, RollFeats];

    // The feat command: a player's feats of the day, and moving them on without playing them.
    private ConsoleCommand Feats => new("feat",
    [
        $"feat <account> {ListFeats}  Show the player's feats of the day and the milestones of the week",
        $"feat <account> {CompleteFeats} <feat>|{AllFeats}  Complete a feat of the player: gives its reward (a feat is its id or its English title)",
        $"feat <account> {ResetFeats} <feat>|{AllFeats}  Start a feat over; the player keeps what it gave",
        $"feat <account> {RollFeats} <feat>|{AllFeats}  Give the player another feat instead",
    ], (words, _, reply) => RunGuarded("Feat command", reply, services => FeatCommand(services, words, reply, DateTimeOffset.UtcNow)), MinimumWords: 3,
        Complete: preceding => preceding.Length switch
        {
            2 => s_featCommands,
            3 => [AllFeats],
            _ => [],
        });

    private static void FeatCommand(HostServices services, string[] words, Action<string> reply, DateTimeOffset now)
    {
        if (services.Accounts.Find(words[1]) is not { } account || services.Players.Find(account.UserId) is not { } player)
        {
            reply($"No account {words[1]}.");
            return;
        }

        InventoryStore inventory = player.Inventory;
        string command = words[2].ToLowerInvariant();
        string named = string.Join(' ', words[3..]);
        IReadOnlyList<PlayerFeatLine> feats = inventory.FeatLines(now);
        if (command == ListFeats)
        {
            ShowFeats(inventory, account.Name, feats, reply, now);
            return;
        }

        if (named.Length == 0 || !s_featCommands.Contains(command))
        {
            reply($"Use feat <account> {ListFeats}, or {CompleteFeats}, {ResetFeats} or {RollFeats} with a feat or {AllFeats}. Type help for details.");
            return;
        }

        bool all = named.Equals(AllFeats, StringComparison.OrdinalIgnoreCase);
        QuestDefinition? feat = all ? null : feats.Select(line => line.Feat).FirstOrDefault(feat => feat.Description.Cadence == QuestCadences.Daily
            && (feat.Id.ToString(CultureInfo.InvariantCulture) == named || feat.Description.Title.Equals(named, StringComparison.OrdinalIgnoreCase)));
        if (feat is null && !all)
        {
            reply($"{account.Name} has no feat {named} today. feat <account> {ListFeats} shows them.");
            return;
        }

        (string? refusal, string done) = command switch
        {
            CompleteFeats => (inventory.FinishFeats(feat, now), "completed"),
            ResetFeats => (inventory.ResetFeats(feat, now), "reset"),
            _ => (inventory.SwapFeats(feat, now), "swapped for another one"),
        };
        string name = feat?.Description.Title ?? "Every feat";
        reply(refusal is null ? $"{name} is {done} for {account.Name}. The client shows it from its next return to the menu." : $"{name} is not {done}: {refusal}.");
    }

    private static void ShowFeats(InventoryStore inventory, string account, IReadOnlyList<PlayerFeatLine> feats, Action<string> reply, DateTimeOffset now)
    {
        if (feats.Count == 0)
        {
            reply($"{account} has no feats: they are off, or the player has been in a raid since before there were any.");
            return;
        }

        reply($"{account} can swap {inventory.RerollCost(now).RerollsRemainingToday} more feats today.");
        foreach (PlayerFeatLine line in feats)
        {
            string tier = line.Feat.Description.Tags is [var tag, ..] ? tag : "";
            string state = line.State == QuestStatuses.Completed ? "completed" : "open";
            string goal = string.Join(" + ", line.Feat.Goals.Values.Select(goal => goal.Action?.Amount).OfType<int>());
            reply(string.Create(CultureInfo.InvariantCulture,
                $"  {line.Feat.Description.Title} ({line.Feat.Id}, {tier}): {line.Amount} of {goal}, {state}, until {DateTimeOffset.FromUnixTimeSeconds(line.Ends):yyyy-MM-dd HH:mm} UTC"));
        }
    }
}
