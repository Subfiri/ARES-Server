using Ares.Common.Game;
using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The map's extraction points: its elevators, metro stations and airshafts. They are actors its levels place, loaded with
/// them; their buttons start as the Blueprint sets them until the server replicates their state, so the server references
/// each extraction point by its map path (level package, world, persistent level, actor and its named buttons).
/// </summary>
public sealed class ExtractionCatalog
{
    private readonly ReplicationContext _replication;
    private readonly RaidSettings _raid;
    private readonly ObjectExports _exports;
    private readonly Dictionary<ulong, (ExtractionPoint Point, ExtractionButton Button)> _buttons = [];

    /// <summary>Names the extraction points.</summary>
    /// <param name="replication">Replication context (knows the extraction and interaction-state enums).</param>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data: its extraction points and what those of each kind share.</param>
    /// <param name="raid">The raid settings: the extraction time.</param>
    public ExtractionCatalog(ReplicationContext replication, MapPaths paths, MapData map, RaidSettings raid)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        _raid = raid ?? throw new ArgumentNullException(nameof(raid));
        (ulong Actor, ulong[] Buttons)[] named = [.. map.ExtractionPoints.Select(placement =>
        {
            ulong actor = paths.MapObject(paths.Level(placement.Cell), placement.Actor);
            return (actor, map.ExtractionModels[placement.Kind].Buttons.Select(button => paths.MapObject(actor, button.Component)).ToArray());
        })];
        Points = [.. map.ExtractionPoints.Select((placement, index) =>
            new ExtractionPoint(index, named[index].Actor, named[index].Buttons, Animations(map.ExtractionModels[placement.Kind]), placement, map.ExtractionModels[placement.Kind]))];
        foreach (ExtractionPoint point in Points)
        {
            for (int index = 0; index < point.Buttons.Count; index++)
            {
                _buttons[point.Buttons[index]] = (point, point.Model.Buttons[index]);
            }
        }

        _exports = paths.Exports();
        return;

        // The animation sets of the buttons, which the character's interactor state names. The Blueprint keeps them loaded,
        // so the client finds them like the map objects.
        ulong[] Animations(ExtractionPointModel model) => [.. model.Buttons.Select(button => button.AnimationContainer is { } container
            ? paths.MapObject(paths.MapObject(0, container), container[(container.LastIndexOf('/') + 1)..])
            : 0UL)];
    }

    /// <summary>All extraction points.</summary>
    public IReadOnlyList<ExtractionPoint> Points { get; }

    /// <summary>The extraction point and button a button id names.</summary>
    /// <param name="button">Button id.</param>
    /// <returns>The extraction point and its button, or null.</returns>
    public (ExtractionPoint Point, ExtractionButton Button)? ByButton(ulong button) =>
        _buttons.TryGetValue(button, out (ExtractionPoint, ExtractionButton) found) ? found : null;

    /// <summary>
    /// Exports an extraction point's buttons (each with the actor and its level), one bunch per button: every export
    /// repeats the whole path, and all the buttons do not fit in one packet. The animation sets of the buttons follow, one
    /// bunch each.
    /// </summary>
    /// <param name="point">The extraction point.</param>
    /// <param name="levels">The names the client has levels the map places under; null for the map's own.</param>
    /// <returns>The bunches.</returns>
    public IReadOnlyList<ChannelBunch> ExportBunches(ExtractionPoint point, IReadOnlyDictionary<string, string>? levels = null)
    {
        ArgumentNullException.ThrowIfNull(point);
        return [.. point.Buttons.Concat(point.Animations.Where(animation => animation != 0).Distinct()).Select(guid => Bunches.Exports(_exports, [guid], levels))];
    }

    /// <summary>Opens the extraction point's channel with its state and its button states.</summary>
    /// <param name="point">The extraction point.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="state">Its state.</param>
    /// <param name="changedAt">Server world time of the state's start, in seconds, when the state does not know it.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OpenBunch(ExtractionPoint point, int channel, int sequence, ExtractionPointState state, double changedAt)
    {
        ArgumentNullException.ThrowIfNull(point);
        Dictionary<string, object?> values = ActorValues(point.Model, state, state.ChangedAt ?? changedAt, opening: true);
        values[PropertyNames.Role] = (ulong)NetRole.Authority;
        values[PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy;
        values[PropertyNames.IsEnabled] = true;
        ActorContentBlock actor = _replication.Encode(point.ActorClass, values);
        IReadOnlyList<CurrentInteractionState> buttons = state.Buttons(point.Model);
        IReadOnlyList<double?> holds = state.HoldStarts(point.Model);
        StaticSubobjectContent[] components = [.. point.Buttons.Select((_, index) => Button(point, index, buttons[index], holds[index]))];
        return new StaticActorInitialization(new StaticActorReference(point.Guid), [actor]) { Components = components }.ToBunch(channel, sequence);
    }

    /// <summary>Updates an open extraction point channel with what changed between two states.</summary>
    /// <param name="point">The extraction point.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="previous">The state the client has.</param>
    /// <param name="state">The new state.</param>
    /// <returns>The bunch, or null when nothing the client sees changed.</returns>
    public ChannelBunch? UpdateBunch(ExtractionPoint point, int channel, ExtractionPointState previous, ExtractionPointState state)
    {
        ArgumentNullException.ThrowIfNull(point);
        Dictionary<string, object?> before = ActorValues(point.Model, previous, previous.ChangedAt, opening: false);
        Dictionary<string, object?> changes = ActorValues(point.Model, state, state.ChangedAt, opening: false)
            .Where(entry => !before.TryGetValue(entry.Key, out object? value) || !Equals(value, entry.Value))
            .ToDictionary();
        IReadOnlyList<CurrentInteractionState> was = previous.Buttons(point.Model);
        IReadOnlyList<CurrentInteractionState> buttons = state.Buttons(point.Model);
        IReadOnlyList<double?> held = previous.HoldStarts(point.Model);
        IReadOnlyList<double?> holds = state.HoldStarts(point.Model);
        StaticSubobjectContent[] components = [.. Enumerable.Range(0, point.Buttons.Count)
            .Where(index => was[index] != buttons[index] || !Nullable.Equals(held[index], holds[index]))
            .Select(index => Button(point, index, buttons[index], holds[index]))];
        if (changes.Count == 0 && components.Length == 0)
        {
            return null;
        }

        ActorContentBlock? actor = changes.Count == 0 ? null : _replication.Encode(point.ActorClass, changes);
        return Bunches.Actor(channel, writer =>
        {
            actor?.Write(writer);
            foreach (StaticSubobjectContent component in components)
            {
                component.Write(writer);
            }
        });
    }

    // Replicated members of the extraction point for a state. bCanExtract is first sent once it is true; the extraction
    // timer while it is set (between two cycles the client keeps the last one). An airshaft adds the clock of its fan.
    private Dictionary<string, object?> ActorValues(ExtractionPointModel model, ExtractionPointState state, double? changedAt, bool opening)
    {
        Dictionary<string, object?> values = new() { [PropertyNames.State] = (ulong)state.State };
        if (changedAt is { } at)
        {
            values[PropertyNames.StateChangeTimestamp] = at;
        }

        if (!opening || state.CanExtract)
        {
            values[PropertyNames.CanExtract] = state.CanExtract;
        }

        if (model.Fan is not null)
        {
            values[PropertyNames.FanAnimationSyncTimestamp] = state.FanSyncedAt;
        }

        if (state.Timer(model, _raid) is not { } timer)
        {
            return values;
        }

        values[$"{PropertyNames.ExtractionInfo}.{PropertyNames.ExtractionStartedTs}"] = timer.StartedAt;
        values[$"{PropertyNames.ExtractionInfo}.{PropertyNames.ExtractionTime}"] = timer.Seconds;
        return values;
    }

    // A button's state, with its hold start time once the button replicates it.
    private StaticSubobjectContent Button(ExtractionPoint point, int index, CurrentInteractionState state, double? holdStartedAt)
    {
        Dictionary<string, object?> values = new() { [PropertyNames.CurrentInteractionState] = (ulong)state };
        if (holdStartedAt is { } hold)
        {
            values[PropertyNames.InteractionServerHoldStartedTime] = hold;
        }

        return new StaticSubobjectContent(point.Buttons[index], _replication.Encode(point.Model.Buttons[index].Class, values));
    }
}
