using System.Globalization;
using Ares.Common.Game.Events;
using Ares.Common.Game.Projects;
using Ares.Common.Game.RewardPasses;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    private const string ListEvents = "list";
    private const int MaximumEventDays = 36500;
    private static readonly string[] s_eventCommands = [ListEvents, LiveEventStates.On, LiveEventStates.Off, LiveEventStates.Dates];

    // The event command: the live events, and switching one without a restart.
    private ConsoleCommand Events => new("event",
    [
        $"event {ListEvents}  Show the live events, and when their Reward Passes and projects are open",
        $"event {LiveEventStates.On} <event> [days]  Switch an event on for that many days, after which it stays off; without days, for good, with {LiveEvent.DaysLeft} days left every day",
        $"event {LiveEventStates.Off} <event>  Switch an event off, whatever its dates",
        $"event {LiveEventStates.Dates} <event>  Let an event start and end by its dates again",
    ], (words, _, reply) => RunGuarded("Event command", reply, services => EventCommand(services.Players.Catalog, words, reply, DateTimeOffset.UtcNow)), MinimumWords: 2,
        Complete: preceding => preceding switch
        {
            [_] => s_eventCommands,
            [_, var command] when !command.Equals(ListEvents, StringComparison.OrdinalIgnoreCase) => [.. (Services?.Players.Catalog.Events.All ?? []).Select(live => live.Name)],
            _ => [],
        });

    private static void EventCommand(InventoryCatalog catalog, string[] words, Action<string> reply, DateTimeOffset now)
    {
        string command = words[1].ToLowerInvariant();
        string named = string.Join(' ', words[2..]);
        if (command == ListEvents && named.Length == 0)
        {
            foreach (LiveEvent live in catalog.Events.All)
            {
                ShowEvent(catalog, live, reply, now.ToUnixTimeSeconds());
            }

            return;
        }

        if (!LiveEventStates.All.Contains(command) || named.Length == 0)
        {
            reply($"Use event {ListEvents}, or {string.Join(", ", LiveEventStates.All)} with an event. Type help for details.");
            return;
        }

        // A number after the name is the days, but for an event whose own name ends in one.
        LiveEvent? chosen = Named(named);
        long? days = null;
        if (chosen is null && command == LiveEventStates.On && words.Length > 3 && long.TryParse(words[^1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number))
        {
            named = string.Join(' ', words[2..^1]);
            chosen = Named(named);
            days = number;
        }

        if (chosen is null)
        {
            reply($"No event {named}. event {ListEvents} shows them.");
            return;
        }

        if (days is < 1 or > MaximumEventDays)
        {
            reply($"An event can be on for 1 to {MaximumEventDays} days, or for good without a number.");
            return;
        }

        catalog.Events.Switch(chosen, command, days is { } count ? LiveEvent.EndAfter((int)count, now.ToUnixTimeSeconds()) : null);
        ShowEvent(catalog, chosen, reply, now.ToUnixTimeSeconds());
        reply("Players see the change after restarting the game.");
        return;

        LiveEvent? Named(string name) => catalog.Events.All.FirstOrDefault(live => live.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    private static void ShowEvent(InventoryCatalog catalog, LiveEvent live, Action<string> reply, long now)
    {
        EventSwitch state = catalog.Events.State(live);
        string shown = state switch
        {
            { State: LiveEventStates.Dates } => "by its dates",
            { State: LiveEventStates.On, Until: null } => "on for good",
            { State: LiveEventStates.On, Until: { } until } => now < until ? $"on until {Day(until)}" : $"off since {Day(until)}",
            _ => state.State,
        };
        reply($"{live.Name}: {shown}{(state == new EventSwitch(live.State) ? "" : ", switched from the console")}");
        foreach (RewardPass pass in catalog.RewardPasses.Passes.Where(pass => live.RewardPasses.Contains(pass.BattlePassId)))
        {
            RewardPass dated = catalog.Events.Dated(pass, now);
            reply($"  Reward Pass {pass.Name}: {When(new EventDates(dated.StartAt, dated.EndAt))}");
        }

        foreach (ProjectDefinition project in catalog.Projects.All.Where(project => live.Projects.Contains(project.Id)))
        {
            reply($"  Project {catalog.ProjectTitle(project)}: {When(catalog.Events.Dates(project, now))}");
        }

        return;

        string When(EventDates dates) => state switch
        {
            { State: LiveEventStates.On, Until: null } => string.Create(CultureInfo.InvariantCulture, $"open, always with {LiveEvent.DaysLeft} days left"),
            { State: LiveEventStates.Off } => "closed",
            _ when now < dates.StartAt => $"opens {Day(dates.StartAt)}",
            _ when now < dates.EndAt => $"open until {Day(dates.EndAt)}",
            _ => $"closed since {Day(dates.EndAt)}",
        };

        // The files may have an end that no date reaches.
        static string Day(long seconds) => DateTimeOffset.FromUnixTimeSeconds(Math.Clamp(seconds, DateTimeOffset.MinValue.ToUnixTimeSeconds(), DateTimeOffset.MaxValue.ToUnixTimeSeconds())).ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
    }
}
