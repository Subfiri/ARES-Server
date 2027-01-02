using System.Collections.Immutable;
using Ares.Common.Game.Events;
using Ares.Common.Game.Projects;
using Ares.Common.Game.RewardPasses;
using Ares.Host.Services.Persistence;

namespace Ares.Host.Services.Inventory;

/// <summary>What the operator switched an event to.</summary>
/// <param name="State">See <see cref="LiveEventStates"/>.</param>
/// <param name="Until">When an event that is on goes off by itself, in Unix seconds; null for never.</param>
public sealed record EventSwitch(string State, long? Until = null);

/// <summary>
/// Which live events are on. The operator can switch one from the console: the database keeps that, and it counts more than the content until
/// the event is back in the state the content has.
/// </summary>
public sealed class EventBook
{
    private readonly EventContent _content;
    private readonly Dictionary<long, LiveEvent> _byPass;
    private readonly Dictionary<int, LiveEvent> _byProject;
    private HostDatabase? _database;
    private ImmutableDictionary<string, EventSwitch> _switched = ImmutableDictionary<string, EventSwitch>.Empty;

    internal EventBook(EventContent content)
    {
        _content = content;
        _byPass = content.All.SelectMany(live => live.RewardPasses, (live, pass) => (live, pass)).ToDictionary(pair => pair.pass, pair => pair.live);
        _byProject = content.All.SelectMany(live => live.Projects, (live, project) => (live, project)).ToDictionary(pair => pair.project, pair => pair.live);
    }

    /// <summary>The events.</summary>
    public IReadOnlyList<LiveEvent> All => _content.All;

    /// <summary>The events switched from the console, with their states: another object after every switch.</summary>
    internal object Switched => Volatile.Read(ref _switched);

    /// <summary>Takes over what was switched before Host started, and keeps the next switches in <paramref name="database"/>.</summary>
    public void Load(HostDatabase database)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        Volatile.Write(ref _switched, database.ReadEventStates().Where(row => LiveEventStates.All.Contains(row.Value.State)).ToImmutableDictionary());
    }

    /// <summary>The state an event is in, as switched from the console or as the content has it.</summary>
    public EventSwitch State(LiveEvent live)
    {
        ArgumentNullException.ThrowIfNull(live);
        return Volatile.Read(ref _switched).GetValueOrDefault(live.Name) ?? new EventSwitch(live.State);
    }

    /// <summary>
    /// Puts an event into a state (<see cref="LiveEventStates"/>), also after a restart. The state the content has leaves it to the content again.
    /// One that is on <paramref name="until"/> a time is off from then on, until it is switched again.
    /// </summary>
    public void Switch(LiveEvent live, string state, long? until = null)
    {
        ArgumentNullException.ThrowIfNull(live);
        EventSwitch? kept = state == live.State && until is null ? null : new EventSwitch(state, until);
        _database?.WriteEventState(live.Name, kept);
        _ = ImmutableInterlocked.Update(ref _switched, switched => kept is null ? switched.Remove(live.Name) : switched.SetItem(live.Name, kept));
    }

    /// <summary>A Reward Pass with the dates it has at <paramref name="now"/>, in Unix seconds.</summary>
    public RewardPass Dated(RewardPass pass, long now)
    {
        ArgumentNullException.ThrowIfNull(pass);
        EventDates dates = Dates(_byPass.GetValueOrDefault(pass.BattlePassId), new EventDates(pass.StartAt, pass.EndAt), now);
        return pass with { StartAt = dates.StartAt, EndAt = dates.EndAt };
    }

    /// <summary>When a project is open, as of <paramref name="now"/>, in Unix seconds.</summary>
    public EventDates Dates(ProjectDefinition project, long now)
    {
        ArgumentNullException.ThrowIfNull(project);
        return Dates(_byProject.GetValueOrDefault(project.Id), new EventDates(project.Description.StartDate, project.Description.EndDate), now);
    }

    /// <summary>The state of the event a project belongs to (<see cref="LiveEventStates"/>); null when it belongs to none.</summary>
    internal string? StateOf(ProjectDefinition project) => _byProject.GetValueOrDefault(project.Id) is { } live ? State(live).State : null;

    private EventDates Dates(LiveEvent? live, EventDates own, long now)
    {
        if (live is null)
        {
            return own;
        }

        EventSwitch state = State(live);
        return live.Dates(own, state.State, now, state.Until);
    }
}
