using System.Text.Json.Serialization;
using Ares.Common.Game.Content;
using Ares.Common.Game.Projects;
using Ares.Common.Game.RewardPasses;

namespace Ares.Common.Game.Events;

/// <summary>The live events (<see cref="AresContent.EventsFile"/>): when each is on, and which Reward Passes and projects belong to it.</summary>
public sealed class EventContent
{
    internal EventContent(EventsDocument file, RewardPassContent passes, ProjectContent projects, Func<string, AresContentException> invalid)
    {
        All = file.Events;
        if (All.FirstOrDefault(live => string.IsNullOrWhiteSpace(live.Name)) is not null)
        {
            throw invalid("has an event without a name");
        }

        if (All.GroupBy(live => live.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(name => name.Count() > 1) is { } same)
        {
            throw invalid($"has event {same.Key} twice");
        }

        CheckOnce("pass", All.SelectMany(live => live.RewardPasses));
        CheckOnce("project", All.SelectMany(live => live.Projects.Select(project => (long)project)));
        Dictionary<long, EventDates> ofPasses = passes.Passes.ToDictionary(pass => pass.BattlePassId, pass => new EventDates(pass.StartAt, pass.EndAt));
        Dictionary<int, EventDates> ofProjects = projects.All.ToDictionary(project => project.Id, project => new EventDates(project.Description.StartDate, project.Description.EndDate));
        foreach (LiveEvent live in All)
        {
            if (!LiveEventStates.All.Contains(live.State))
            {
                throw invalid($"event {live.Name} has the unknown state {live.State} (known: {string.Join(", ", LiveEventStates.All)})");
            }

            // A pass or project that an operator took out is no fault of the event.
            if (live.StartAt >= live.EndAt || live.RewardPasses.Where(ofPasses.ContainsKey).Select(pass => ofPasses[pass]).Concat(live.Projects.Where(ofProjects.ContainsKey).Select(project => ofProjects[project]))
                    .Select(own => live.Dates(own, LiveEventStates.Dates, 0)).Any(dates => dates.StartAt >= dates.EndAt))
            {
                throw invalid($"event {live.Name} must end after it starts, and so must its passes and projects where it has only one of startAt and endAt");
            }
        }

        return;

        void CheckOnce(string what, IEnumerable<long> ids)
        {
            if (ids.GroupBy(id => id).FirstOrDefault(id => id.Count() > 1) is { } twice)
            {
                throw invalid($"has {what} {twice.Key} twice");
            }
        }
    }

    /// <summary>The events.</summary>
    public IReadOnlyList<LiveEvent> All { get; }
}

/// <summary>The events file.</summary>
/// <param name="Events">The events.</param>
internal sealed record EventsDocument([property: JsonPropertyName("events")] IReadOnlyList<LiveEvent> Events);
