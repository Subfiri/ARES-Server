using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>What an interaction of a MultiProbe console or capsule does.</summary>
public enum MultiProbeRole
{
    /// <summary>It calls a capsule to the console.</summary>
    Summon,

    /// <summary>It gets a player into a closed pod.</summary>
    Enter,

    /// <summary>It gets a player out of their pod.</summary>
    Abort,

    /// <summary>It gets a player into an open pod.</summary>
    Reenter,
}

/// <summary>An interaction of a MultiProbe console or capsule.</summary>
/// <param name="Role">What it does.</param>
/// <param name="Index">Index of the console, or number of the capsule.</param>
/// <param name="Pod">Pod index; 0 on a console.</param>
public readonly record struct MultiProbeTarget(MultiProbeRole Role, int Index, int Pod);

/// <summary>A MultiProbe console with its exported ids.</summary>
/// <param name="Index">Index in the map's MultiProbe points (<see cref="MapData.MultiProbes"/>).</param>
/// <param name="Guid">The actor.</param>
/// <param name="Summon">The interaction that calls a capsule.</param>
/// <param name="Placement">Where the map places it.</param>
public sealed record MultiProbeConsole(int Index, ulong Guid, ulong Summon, MultiProbePlacement Placement);

/// <summary>
/// The map's MultiProbe extraction points as clients get them. The consoles are placed by the map's levels and named by
/// their map path. A capsule is spawned: the class default and the animation sets of its interactions are exported by path;
/// the actor is spawned with its state and the console as its owner, from which the client reads its extraction data; its
/// components are named; and its interactions get their state.
/// </summary>
public sealed class MultiProbeCatalog
{
    // Static ids of the exports, after the hatches', and dynamic ids of the capsules, between the hatches and the loot
    // containers. A capsule's components take the ids after its own; the ids of a capsule long gone are used again.
    private const ulong FirstExportGuid = 0x3B8001;
    private const ulong FirstGuid = 0x378000;
    private const ulong EndGuid = 0x380000;
    private const ulong GuidStride = 32;
    private const int CapsuleIds = (int)((EndGuid - FirstGuid) / GuidStride);

    private static readonly MultiProbeRole[] s_podRoles = [MultiProbeRole.Enter, MultiProbeRole.Abort, MultiProbeRole.Reenter];

    private readonly ReplicationContext _replication;
    private readonly MultiProbeModel? _model;
    private readonly ObjectExports _placed;
    private readonly ObjectExports _exports;
    private readonly ulong _archetype;
    private readonly ulong _summonAnimation;
    private readonly Dictionary<string, ulong> _animations = new(StringComparer.Ordinal);

    /// <summary>Names the consoles, and what the capsules need.</summary>
    /// <param name="replication">Replication context (knows the extraction, interaction, capsule-state, door and direction enums).</param>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data: its MultiProbe points and what they share.</param>
    public MultiProbeCatalog(ReplicationContext replication, MapPaths paths, MapData map)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        _model = map.MultiProbeModel;
        Consoles = [.. map.MultiProbes.Select((placement, index) =>
        {
            ulong actor = paths.MapObject(paths.Level(placement.Cell), placement.Actor);
            return new MultiProbeConsole(index, actor, paths.MapObject(actor, MultiProbeClasses.SummonComponent), placement);
        })];
        NamedExports exports = new(FirstExportGuid);
        if (_model is { } model)
        {
            _archetype = exports.Add(MultiProbeClasses.Capsule.Archetype);
            _summonAnimation = model.Summon.AnimationContainer is { } summon ? exports.AddAsset(summon) : 0;
            foreach (MultiProbeInteraction interaction in (MultiProbeInteraction[])[model.Enter, model.Abort, model.Reenter])
            {
                foreach (string container in new[] { interaction.AnimationContainer, interaction.DownedAnimationContainer }.OfType<string>())
                {
                    _animations[container] = exports.AddAsset(container);
                }
            }
        }

        _placed = paths.Exports();
        _exports = exports.Build();
    }

    /// <summary>All consoles.</summary>
    public IReadOnlyList<MultiProbeConsole> Consoles { get; }

    /// <summary>Id of a capsule's actor.</summary>
    /// <param name="number">The capsule's number.</param>
    /// <returns>The id.</returns>
    public static ulong CapsuleGuid(int number) => FirstGuid + (GuidStride * (ulong)(number % CapsuleIds));

    /// <summary>Id of an interaction of a capsule.</summary>
    /// <param name="number">The capsule's number.</param>
    /// <param name="role">What the interaction does.</param>
    /// <param name="pod">Pod index.</param>
    /// <returns>The id.</returns>
    public static ulong Interaction(int number, MultiProbeRole role, int pod) =>
        CapsuleGuid(number) + (2 * (ulong)((((int)role - 1) * MultiProbeClasses.Pods) + pod + 1));

    /// <summary>Id of the animation set a character plays for an interaction, or 0 when it has none.</summary>
    /// <param name="interaction">The interaction.</param>
    /// <param name="downed">Whether the character is downed.</param>
    /// <returns>The id.</returns>
    public ulong Animation(MultiProbeInteraction interaction, bool downed) => Container(interaction, downed) is { } container ? _animations.GetValueOrDefault(container) : 0;

    /// <summary>Package of the animation set a character plays for an interaction, or null when it has none.</summary>
    /// <param name="interaction">The interaction.</param>
    /// <param name="downed">Whether the character is downed.</param>
    /// <returns>The package.</returns>
    public static string? Container(MultiProbeInteraction interaction, bool downed) =>
        (downed ? interaction.DownedAnimationContainer : null) ?? interaction.AnimationContainer;

    /// <summary>What an interaction id names.</summary>
    /// <param name="interaction">Interaction id.</param>
    /// <param name="states">The raid's capsules.</param>
    /// <returns>The interaction, or null when it is none of a console or of a capsule that is there.</returns>
    public MultiProbeTarget? Find(ulong interaction, MultiProbeStates states)
    {
        ArgumentNullException.ThrowIfNull(states);
        foreach (MultiProbeConsole console in Consoles)
        {
            if (console.Summon == interaction)
            {
                return new MultiProbeTarget(MultiProbeRole.Summon, console.Index, 0);
            }
        }

        if (CapsuleOf(interaction, states) is not { } capsule || interaction == CapsuleGuid(capsule.Number))
        {
            return null;
        }

        int component = (int)((interaction - CapsuleGuid(capsule.Number)) / 2) - 1;
        return component < s_podRoles.Length * MultiProbeClasses.Pods && interaction % 2 == 0
            ? new MultiProbeTarget(s_podRoles[component / MultiProbeClasses.Pods], capsule.Number, component % MultiProbeClasses.Pods)
            : null;
    }

    /// <summary>The capsule an id belongs to: its own or that of one of its components.</summary>
    /// <param name="guid">The id.</param>
    /// <param name="states">The raid's capsules.</param>
    /// <returns>The capsule, or null when it is none of one that is there.</returns>
    public static MultiProbeCapsule? CapsuleOf(ulong guid, MultiProbeStates states)
    {
        ArgumentNullException.ThrowIfNull(states);
        if (guid is < FirstGuid or >= EndGuid)
        {
            return null;
        }

        for (int point = 0; point < states.Count; point++)
        {
            for (int place = 0; place < MultiProbeStates.CapsulesPerPoint; place++)
            {
                if (states.Capsule(point, place) is { } capsule && guid >= CapsuleGuid(capsule.Number) && guid - CapsuleGuid(capsule.Number) < GuidStride)
                {
                    return capsule;
                }
            }
        }

        return null;
    }

    /// <summary>Exports a console's interaction, with the console and its level, and the animation set of the interaction.</summary>
    /// <param name="console">The console.</param>
    /// <returns>The bunches.</returns>
    public IReadOnlyList<ChannelBunch> ExportBunches(MultiProbeConsole console)
    {
        ArgumentNullException.ThrowIfNull(console);
        ChannelBunch summon = Bunches.Exports(_placed, [console.Summon]);
        return _summonAnimation == 0 ? [summon] : [summon, Bunches.Exports(_exports, [_summonAnimation])];
    }

    /// <summary>Opens a console's channel with its state and that of its interaction.</summary>
    /// <param name="console">The console.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="state">Its state.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OpenBunch(MultiProbeConsole console, int channel, int sequence, MultiProbeConsoleState state)
    {
        ArgumentNullException.ThrowIfNull(console);
        Dictionary<string, object?> values = ConsoleValues(state);
        values[PropertyNames.Role] = (ulong)NetRole.Authority;
        values[PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy;
        values[PropertyNames.IsEnabled] = true;
        return new StaticActorInitialization(new StaticActorReference(console.Guid), [Encode(state.Capsule, values)])
        {
            Components = [new StaticSubobjectContent(console.Summon, InteractionState(state.Summon))],
        }.ToBunch(channel, sequence);
    }

    /// <summary>Updates an open console channel with what changed between two states.</summary>
    /// <param name="console">The console.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="previous">The state the client has.</param>
    /// <param name="state">The new state.</param>
    /// <returns>The bunch, or null when nothing the client sees changed.</returns>
    public ChannelBunch? UpdateBunch(MultiProbeConsole console, int channel, MultiProbeConsoleState previous, MultiProbeConsoleState state)
    {
        ArgumentNullException.ThrowIfNull(console);
        Dictionary<string, object?> changes = Changes(ConsoleValues(previous), ConsoleValues(state));
        ActorContentBlock? actor = changes.Count == 0 ? null : Encode(state.Capsule, changes);
        StaticSubobjectContent? summon = previous.Summon == state.Summon ? null : new StaticSubobjectContent(console.Summon, InteractionState(state.Summon));
        return actor is null && summon is null ? null : Bunches.Actor(channel, writer =>
        {
            actor?.Write(writer);
            summon?.Write(writer);
        });
    }

    /// <summary>Exports the class default the capsules are spawned from and the animation sets of their interactions.</summary>
    /// <returns>The bunches.</returns>
    public IReadOnlyList<ChannelBunch> CapsuleExportBunches() => [.. _animations.Values.Prepend(_archetype).Select(guid => Bunches.Exports(_exports, [guid]))];

    /// <summary>Spawns a capsule at its landing spot with its state. The client must have its console.</summary>
    /// <param name="capsule">The capsule.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OpenBunch(MultiProbeCapsule capsule, int channel, int sequence)
    {
        ArgumentNullException.ThrowIfNull(capsule);
        ulong owner = Consoles[capsule.Point].Guid;
        Dictionary<string, object?> values = CapsuleValues(capsule);
        values[PropertyNames.Role] = (ulong)NetRole.Authority;
        values[PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy;
        values[PropertyNames.Owner] = owner;
        values[PropertyNames.ReplicatedMovement] = new RepMovement(capsule.Spot.Location, capsule.Spot.Rotation);
        ActorContentBlock actor = _replication.Encode(MultiProbeClasses.CapsuleClass, values, new Dictionary<ulong, string> { [owner] = MultiProbeClasses.PointClass });
        ActorSpawn spawn = new(CapsuleGuid(capsule.Number), _archetype, 0, capsule.Spot.Location, capsule.Spot.Rotation);
        return new ActorInitialization(spawn, null, [actor]).ToBunch(channel, sequence, []);
    }

    /// <summary>Names the interactions of a spawned capsule.</summary>
    /// <param name="capsule">The capsule.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch ComponentExportBunch(MultiProbeCapsule capsule)
    {
        ArgumentNullException.ThrowIfNull(capsule);
        ulong actor = CapsuleGuid(capsule.Number);
        StableSubobjectExport[] components = [.. from role in s_podRoles
                                                 from pod in Enumerable.Range(0, MultiProbeClasses.Pods)
                                                 select new StableSubobjectExport(Interaction(capsule.Number, role, pod), actor, Component(role, pod), 0)];
        return Bunches.Exports(new ObjectExports([new DynamicActorExport(actor), .. components]), [.. components.Select(component => component.Guid)]);
    }

    /// <summary>Sends every interaction of a spawned capsule: its state, type and hold time.</summary>
    /// <param name="capsule">The capsule.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch InteractionBunch(MultiProbeCapsule capsule, int channel)
    {
        ArgumentNullException.ThrowIfNull(capsule);
        StableSubobjectContent[] components = [.. from role in s_podRoles
                                                  from pod in Enumerable.Range(0, MultiProbeClasses.Pods)
                                                  select Content(role, pod)];
        return Bunches.Actor(channel, writer => Array.ForEach(components, component => component.Write(writer)));

        StableSubobjectContent Content(MultiProbeRole role, int pod)
        {
            MultiProbeInteraction interaction = Shared(role);
            Dictionary<string, object?> values = InteractionValues(capsule, role, pod);
            values[PropertyNames.InteractionType] = (ulong)interaction.Type;
            values[PropertyNames.HoldDuration] = (float)interaction.HoldSeconds;
            return new StableSubobjectContent(Interaction(capsule.Number, role, pod), _replication.Encode(MultiProbeClasses.InteractionClass, values));
        }
    }

    /// <summary>Updates an open capsule channel with what changed.</summary>
    /// <param name="channel">Channel index.</param>
    /// <param name="previous">The capsule as the client has it.</param>
    /// <param name="capsule">The same capsule now.</param>
    /// <returns>The bunch, or null when nothing the client sees changed.</returns>
    public ChannelBunch? UpdateBunch(int channel, MultiProbeCapsule previous, MultiProbeCapsule capsule)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(capsule);
        Dictionary<string, object?> changes = Changes(CapsuleValues(previous), CapsuleValues(capsule));
        ActorContentBlock? actor = changes.Count == 0 ? null : _replication.Encode(MultiProbeClasses.CapsuleClass, changes);
        List<StableSubobjectContent> components = [];
        foreach (MultiProbeRole role in s_podRoles)
        {
            for (int pod = 0; pod < MultiProbeClasses.Pods; pod++)
            {
                Dictionary<string, object?> values = Changes(InteractionValues(previous, role, pod), InteractionValues(capsule, role, pod));
                if (values.Count != 0)
                {
                    components.Add(new StableSubobjectContent(Interaction(capsule.Number, role, pod), _replication.Encode(MultiProbeClasses.InteractionClass, values)));
                }
            }
        }

        return actor is null && components.Count == 0 ? null : Bunches.Actor(channel, writer =>
        {
            actor?.Write(writer);
            components.ForEach(component => component.Write(writer));
        });
    }

    /// <summary>What the capsules' interactions of a role share.</summary>
    /// <param name="role">The role.</param>
    /// <returns>The interaction.</returns>
    /// <exception cref="InvalidOperationException">The map has no MultiProbe points.</exception>
    public MultiProbeInteraction Shared(MultiProbeRole role)
    {
        MultiProbeModel model = _model ?? throw new InvalidOperationException("The map has no MultiProbe points");
        return role switch
        {
            MultiProbeRole.Summon => model.Summon,
            MultiProbeRole.Enter => model.Enter,
            MultiProbeRole.Abort => model.Abort,
            _ => model.Reenter,
        };
    }

    /// <summary>Component name of an interaction, on the console or the capsule.</summary>
    /// <param name="role">What the interaction does.</param>
    /// <param name="pod">Pod index.</param>
    /// <returns>The name.</returns>
    public static string Component(MultiProbeRole role, int pod) => role switch
    {
        MultiProbeRole.Summon => MultiProbeClasses.SummonComponent,
        MultiProbeRole.Enter => MultiProbeClasses.EnterComponents[pod],
        MultiProbeRole.Abort => MultiProbeClasses.AbortComponents[pod],
        _ => MultiProbeClasses.ReenterComponents[pod],
    };

    private static Dictionary<string, object?> Changes(Dictionary<string, object?> before, Dictionary<string, object?> now) =>
        now.Where(entry => !before.TryGetValue(entry.Key, out object? value) || !Equals(value, entry.Value)).ToDictionary();

    // The replicated members of a console. The time players have left goes out once a capsule landed.
    private static Dictionary<string, object?> ConsoleValues(MultiProbeConsoleState state)
    {
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.State] = (ulong)state.State,
            [PropertyNames.StateChangeTimestamp] = state.ChangedAt,
            [PropertyNames.CanExtract] = state.CanExtract,
            [PropertyNames.ExtractionDirection] = (ulong)state.Direction,
            [PropertyNames.CurrentExtractionContainer] = state.Capsule is { } capsule ? CapsuleGuid(capsule) : 0UL,
        };
        if (state.Timer is not { } timer)
        {
            return values;
        }

        values[$"{PropertyNames.ExtractionInfo}.{PropertyNames.ExtractionStartedTs}"] = timer.StartedAt;
        values[$"{PropertyNames.ExtractionInfo}.{PropertyNames.ExtractionTime}"] = timer.Seconds;
        return values;
    }

    private static Dictionary<string, object?> CapsuleValues(MultiProbeCapsule capsule)
    {
        Dictionary<string, object?> values = new()
        {
            [$"{PropertyNames.StateData}.{PropertyNames.State}"] = (ulong)capsule.State,
            [$"{PropertyNames.StateData}.{PropertyNames.Timestamp}"] = capsule.Timestamp,
            [PropertyNames.EngagedProbes] = capsule.Engaged,
        };
        for (int pod = 0; pod < capsule.Pods.Length; pod++)
        {
            values[MultiProbeClasses.DoorAnimations[pod]] = (ulong)capsule.Pods[pod].Door;
        }

        return values;
    }

    // The replicated members of a capsule's interaction that change; the start of a hold while it runs.
    private Dictionary<string, object?> InteractionValues(MultiProbeCapsule capsule, MultiProbeRole role, int pod)
    {
        CurrentInteractionState state = role switch
        {
            MultiProbeRole.Enter => capsule.Enter(pod),
            MultiProbeRole.Abort => capsule.Abort(pod),
            _ => capsule.Reenter(pod),
        };
        Dictionary<string, object?> values = new() { [PropertyNames.CurrentInteractionState] = (ulong)state };
        if (role == MultiProbeRole.Enter && capsule.Pods[pod] is { Phase: MultiProbePodPhase.Holding } held)
        {
            values[PropertyNames.InteractionServerHoldStartedTime] = Shared(role).HoldStartsAt(held.Since);
        }

        return values;
    }

    private ActorContentBlock InteractionState(CurrentInteractionState state) =>
        _replication.Encode(MultiProbeClasses.InteractionClass, new Dictionary<string, object?> { [PropertyNames.CurrentInteractionState] = (ulong)state });

    // Console members, of which one names the capsule.
    private ActorContentBlock Encode(int? capsule, Dictionary<string, object?> values) => _replication.Encode(MultiProbeClasses.PointClass, values,
        capsule is { } number ? new Dictionary<ulong, string> { [CapsuleGuid(number)] = MultiProbeClasses.CapsuleClass } : null);
}
