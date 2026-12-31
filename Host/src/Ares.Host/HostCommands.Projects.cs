using System.Globalization;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    private const string ListProjects = "list";
    private const string CompleteProject = "complete";
    private static readonly string[] s_projectCommands = [ListProjects, CompleteProject];

    // The project command: a player's projects, and finishing one without playing it.
    private ConsoleCommand Projects => new("project",
    [
        $"project <account> {ListProjects}  Show the projects, and how far the player is",
        $"project <account> {CompleteProject} <project>  Finish a project for the player: gives every reward and takes no items (a project is its id or its English title)",
    ], (words, _, reply) => RunGuarded("Project command", reply, services => ProjectCommand(services, words, reply, DateTimeOffset.UtcNow)), MinimumWords: 3,
        Complete: preceding => preceding.Length == 2 ? s_projectCommands : []);

    private static void ProjectCommand(HostServices services, string[] words, Action<string> reply, DateTimeOffset now)
    {
        if (services.Accounts.Find(words[1]) is not { } account || services.Players.Find(account.UserId) is not { } player)
        {
            reply($"No account {words[1]}.");
            return;
        }

        IReadOnlyList<PlayerProjectLine> projects = player.Inventory.ProjectLines();
        string command = words[2].ToLowerInvariant();
        string named = string.Join(' ', words[3..]);
        if (command == ListProjects && named.Length == 0)
        {
            foreach (PlayerProjectLine line in projects)
            {
                reply($"{line.Project.Id}  {line.Title}: {(line.StepsDone is { } done ? $"{done} of {line.Project.Steps.Count} steps" : "not begun")}");
            }

            return;
        }

        if (command != CompleteProject || named.Length == 0)
        {
            reply($"Use project <account> {ListProjects}, or {CompleteProject} with a project. Type help for details.");
            return;
        }

        if (projects.FirstOrDefault(line => line.Project.Id.ToString(CultureInfo.InvariantCulture) == named || line.Title.Equals(named, StringComparison.OrdinalIgnoreCase)) is not { } project)
        {
            reply($"No project {named}. project <account> {ListProjects} shows them.");
            return;
        }

        string? refusal = player.Inventory.FinishProject(project.Project, now);
        reply(refusal is null ? $"{project.Title} is finished for {account.Name}. The client shows it from its next return to the menu." : $"{project.Title} is not finished: {refusal}.");
    }
}
