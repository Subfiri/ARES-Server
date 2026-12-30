using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;

namespace Ares.GameDataExtract.Enemies;

/// <summary>The kind of node in a HeavyDrone (<c>CSM_HeavyDrone*</c>) Blueprint state machine graph.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<HeavyDroneStateNodeKind>))]
internal enum HeavyDroneStateNodeKind
{
    /// <summary>A standard state (<c>SMState</c>).</summary>
    State,

    /// <summary>A conduit node (<c>SMConduit</c>).</summary>
    Conduit,

    /// <summary>A referenced sub-state machine (<c>SMStateMachine</c>).</summary>
    StateMachine,
}

/// <summary>Timing and activation settings read from a HeavyDrone state machine node template.</summary>
/// <param name="WindUpSeconds">Wind-up duration in seconds, if declared.</param>
/// <param name="WindDownSeconds">Wind-down duration in seconds, if declared.</param>
/// <param name="PreparingSeconds">Preparing duration in seconds, if declared.</param>
/// <param name="ReadySeconds">Ready duration in seconds, if declared.</param>
/// <param name="CoolingDownSeconds">Cooling-down duration in seconds, if declared.</param>
/// <param name="LockBeforeActivation">Whether the node locks aim before activation, if declared.</param>
/// <param name="HasActivationPattern">Whether an activation pattern struct is present.</param>
internal sealed record HeavyDroneStateTiming(
    double? WindUpSeconds,
    double? WindDownSeconds,
    double? PreparingSeconds,
    double? ReadySeconds,
    double? CoolingDownSeconds,
    bool? LockBeforeActivation,
    bool HasActivationPattern);

/// <summary>A single serialized node in a HeavyDrone (<c>CSM_HeavyDrone*</c>) state machine graph.</summary>
/// <param name="MemberName">The graph struct member name on the class default object.</param>
/// <param name="NodeName">The authored node name, or empty string when absent.</param>
/// <param name="Guid">The node GUID string, or empty string when absent.</param>
/// <param name="Kind">Whether this node is a state, conduit, or referenced state machine.</param>
/// <param name="IsRoot">Whether the state machine starts in this node.</param>
/// <param name="TemplateName">The referenced or local template export name, or null when absent.</param>
/// <param name="Timing">Timing properties decoded from the template export, or null when no template is referenced.</param>
internal sealed record HeavyDroneStateNode(
    string MemberName,
    string NodeName,
    string Guid,
    HeavyDroneStateNodeKind Kind,
    bool IsRoot,
    string? TemplateName,
    HeavyDroneStateTiming? Timing);

/// <summary>A transition between two nodes in a HeavyDrone (<c>CSM_HeavyDrone*</c>) state machine graph.</summary>
/// <param name="MemberName">The graph struct member name on the class default object.</param>
/// <param name="Guid">The transition GUID string, or empty string when absent.</param>
/// <param name="FromGuid">The source node GUID string.</param>
/// <param name="ToGuid">The target node GUID string.</param>
/// <param name="TemplateName">The transition template export name, or null when absent.</param>
internal sealed record HeavyDroneStateTransition(
    string MemberName,
    string Guid,
    string FromGuid,
    string ToGuid,
    string? TemplateName);

/// <summary>Extracted state machine graph for a HeavyDrone (<c>CSM_HeavyDrone*</c>) capability.</summary>
/// <param name="StateMachineClass">The cooked Blueprint generated class path.</param>
/// <param name="Nodes">All state, conduit, and referenced state machine nodes ordered by member name.</param>
/// <param name="Transitions">All transitions ordered by member name.</param>
internal sealed record HeavyDroneStateMachineData(
    string StateMachineClass,
    ImmutableArray<HeavyDroneStateNode> Nodes,
    ImmutableArray<HeavyDroneStateTransition> Transitions);

/// <summary>
/// Extracts Vaporizer (<c>CSM_HeavyDrone*</c>) Blueprint state machine graphs so every state, conduit,
/// referenced state machine, transition, and timing field serializes deterministically without missing fields.
/// </summary>
internal sealed class HeavyDroneStateMachineReader
{
    /// <summary>The canonical cooked <c>CSM_HeavyDrone*</c> capability state machine paths for Vaporizer.</summary>
    public static readonly ImmutableArray<string> VaporizerStateMachinePaths =
    [
        "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/CSM_HeavyDrone_LaserChase.CSM_HeavyDrone_LaserChase_C",
        "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/CSM_HeavyDroneLaser_FocusedBeam.CSM_HeavyDroneLaser_FocusedBeam_C",
        "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/CSM_HeavyDroneLaser_DeadEye.CSM_HeavyDroneLaser_DeadEye_C",
    ];

    /// <summary>
    /// JSON serializer options guaranteeing camelCase keys and explicit emission of all fields
    /// (including null optional values) with no omitted properties.
    /// </summary>
    public static JsonSerializerOptions SerializerOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = true,
    };

    private const string NodeNameMember = "NodeName";

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;

    /// <summary>Creates a reader over <paramref name="sources"/>.</summary>
    public HeavyDroneStateMachineReader(ItemSources sources)
    {
        _sources = sources;
        _blueprints = new ArcBlueprints(sources);
    }

    /// <summary>Reads all nodes and transitions from <paramref name="machineClass"/>.</summary>
    /// <exception cref="InvalidDataException">A referenced template is missing or a transition endpoint is unknown.</exception>
    public HeavyDroneStateMachineData Read(ExportRef machineClass)
    {
        PropertyBag graph = _blueprints.OwnScriptMembers(ArcBlueprints.ClassDefault(machineClass));
        Dictionary<string, ZenExport> children = machineClass.Package.ChildrenOf(machineClass.Export.Index)
            .ToDictionary(export => export.Name, StringComparer.Ordinal);

        List<HeavyDroneStateNode> nodes = [];
        List<HeavyDroneStateTransition> transitions = [];

        foreach (string memberName in graph.Names.OrderBy(static name => name, StringComparer.Ordinal))
        {
            if (graph.Get<object>(memberName) is not PropertyBag entry)
            {
                continue;
            }

            if (IsTransition(entry))
            {
                transitions.Add(ReadTransition(memberName, entry));
                continue;
            }

            if (ClassifyNode(entry) is not { } kind)
            {
                continue;
            }

            nodes.Add(ReadNode(machineClass, memberName, entry, kind, children));
        }

        ValidateTransitions(machineClass.Path, nodes, transitions);
        return new HeavyDroneStateMachineData(machineClass.Path, [.. nodes], [.. transitions]);
    }

    /// <summary>Reads timing and activation fields from a node template export.</summary>
    public HeavyDroneStateTiming ReadTiming(ExportRef template)
    {
        StructSchema schema = _sources.ChainOf(template);
        HashSet<string?> declared = [.. Enumerable.Range(0, schema.ChainLength).Select(i => schema.At(i).Field?.Name)];
        PropertyBag values = _blueprints.ScriptMembers(template);

        return new HeavyDroneStateTiming(
            ReadOptionalNumber(values, declared, TurretStateMachineReader.WindUpTime),
            ReadOptionalNumber(values, declared, TurretStateMachineReader.WindDownTime),
            ReadOptionalNumber(values, declared, TurretStateMachineReader.PreparingTime),
            ReadOptionalNumber(values, declared, TurretStateMachineReader.ReadyTime),
            ReadOptionalNumber(values, declared, TurretStateMachineReader.CoolingDownTime),
            declared.Contains(TurretStateMachineReader.LockBeforeActivation)
                ? values.Get(TurretStateMachineReader.LockBeforeActivation, false)
                : null,
            declared.Contains(TurretStateMachineReader.ActivationPatternData)
                && values.Get<PropertyBag?>(TurretStateMachineReader.ActivationPatternData, null) is not null);
    }

    /// <summary>Serializes <paramref name="data"/> using <see cref="SerializerOptions"/>.</summary>
    public static string Serialize(HeavyDroneStateMachineData data) => JsonSerializer.Serialize(data, SerializerOptions);

    private HeavyDroneStateNode ReadNode(
        ExportRef machineClass,
        string memberName,
        PropertyBag entry,
        HeavyDroneStateNodeKind kind,
        IReadOnlyDictionary<string, ZenExport> children)
    {
        string? templateName = kind == HeavyDroneStateNodeKind.StateMachine
            ? OptionalString(entry, StateMachineStructs.ReferencedTemplateName)
            : OptionalString(entry, StateMachineStructs.TemplateName);

        HeavyDroneStateTiming? timing = null;
        if (!string.IsNullOrEmpty(templateName))
        {
            if (!children.TryGetValue(templateName, out ZenExport? templateExport))
            {
                throw new InvalidDataException($"{machineClass.Path} has no state machine template '{templateName}' for node '{memberName}'");
            }

            timing = ReadTiming(new ExportRef(machineClass.Package, templateExport));
        }

        return new HeavyDroneStateNode(
            memberName,
            OptionalString(entry, NodeNameMember) ?? string.Empty,
            ReadGuid(entry, StateMachineStructs.Guid),
            kind,
            entry.Get(StateMachineStructs.IsRootNode, false),
            string.IsNullOrEmpty(templateName) ? null : templateName,
            timing);
    }

    private static HeavyDroneStateTransition ReadTransition(string memberName, PropertyBag entry) => new(
        memberName,
        ReadGuid(entry, StateMachineStructs.Guid),
        ReadGuid(entry, StateMachineStructs.FromGuid),
        ReadGuid(entry, StateMachineStructs.ToGuid),
        OptionalString(entry, StateMachineStructs.TemplateName));

    private static void ValidateTransitions(
        string machinePath,
        IReadOnlyList<HeavyDroneStateNode> nodes,
        IReadOnlyList<HeavyDroneStateTransition> transitions)
    {
        HashSet<string> knownGuids = [.. nodes.Select(static n => n.Guid).Where(static g => g.Length > 0)];
        if (knownGuids.Count == 0)
        {
            return;
        }

        foreach (HeavyDroneStateTransition transition in transitions)
        {
            if (transition.FromGuid.Length > 0 && !knownGuids.Contains(transition.FromGuid))
            {
                throw new InvalidDataException($"{machinePath} transition '{transition.MemberName}' references unknown FromGuid '{transition.FromGuid}'");
            }

            if (transition.ToGuid.Length > 0 && !knownGuids.Contains(transition.ToGuid))
            {
                throw new InvalidDataException($"{machinePath} transition '{transition.MemberName}' references unknown ToGuid '{transition.ToGuid}'");
            }
        }
    }

    private static bool IsTransition(PropertyBag entry) =>
        entry.Contains(StateMachineStructs.FromGuid) && entry.Contains(StateMachineStructs.ToGuid);

    private static HeavyDroneStateNodeKind? ClassifyNode(PropertyBag entry)
    {
        if (entry.Contains(StateMachineStructs.ReferencedTemplateName))
        {
            return HeavyDroneStateNodeKind.StateMachine;
        }

        if (entry.Contains("UnknownConduitFlag1"))
        {
            return HeavyDroneStateNodeKind.Conduit;
        }

        if (entry.Contains(StateMachineStructs.IsRootNode))
        {
            return HeavyDroneStateNodeKind.State;
        }

        return null;
    }

    private static double? ReadOptionalNumber(PropertyBag values, HashSet<string?> declared, string member) =>
        declared.Contains(member) ? ArcDamageModelReader.Number(values, member, 0) : null;

    private static string? OptionalString(PropertyBag bag, string member) =>
        bag.Contains(member) ? bag.Get<string?>(member, null) : null;

    private static string ReadGuid(PropertyBag bag, string member)
    {
        if (!bag.Contains(member))
        {
            return string.Empty;
        }

        return bag.Get<object?>(member, null) switch
        {
            Guid guid => guid.ToString("D"),
            string text => text,
            null => string.Empty,
            object other => other.ToString() ?? string.Empty,
        };
    }
}
