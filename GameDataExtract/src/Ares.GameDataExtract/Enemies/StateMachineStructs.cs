using Ares.Structs.Core.Assets;

namespace Ares.GameDataExtract.Enemies;

/// <summary>
/// The structs a cooked Blueprint state machine stores its graph in: its class default holds one struct member per state,
/// transition, conduit and referenced state machine, and one per graph property of theirs. Members whose meaning is not
/// known are named <c>Unknown…</c>; those whose type is not known either are <see langword="null"/>, and a graph that
/// stores a value for one cannot be read.
/// </summary>
internal static class StateMachineStructs
{
    /// <summary>
    /// The member of a state, conduit or referenced state machine that tells whether its state machine starts in it: the
    /// graph's entry leads to it. Any other node runs only when a transition enters it.
    /// </summary>
    public const string IsRootNode = "bIsRootNode";

    /// <summary>
    /// The member of a referenced state machine that names its template: the export under the class that holds the
    /// reference's own values.
    /// </summary>
    public const string ReferencedTemplateName = "ReferencedTemplateName";

    /// <summary>The member of a referenced state machine that is its class.</summary>
    public const string ReferencedClass = "ReferencedStateMachineClass";

    /// <summary>The member of a node or transition that names it.</summary>
    public const string Guid = "Guid";

    /// <summary>The member of a node or transition that names its template, like <see cref="ReferencedTemplateName"/>.</summary>
    public const string TemplateName = "TemplateName";

    /// <summary>The member of a transition that names the node it leaves.</summary>
    public const string FromGuid = "FromGuid";

    /// <summary>The member of a transition that names the node it enters.</summary>
    public const string ToGuid = "ToGuid";

    private const string ScriptPackage = "/Script/SMSystem.";

    private static readonly StructSchema s_graphProperty = new("SMGraphProperty_Runtime",
    [
        new PropertyField("Guid", PropertyType.StructOf(EngineStructs.Guid)),
        null,
        new PropertyField("UnknownPropertyFlag", PropertyType.Byte),
    ]);

    private static readonly StructSchema s_graphProperties = new("SMGraphPropertyList",
        [new PropertyField("Properties", PropertyType.ArrayOf(PropertyType.StructOf(s_graphProperty)))]);

    /// <summary>What every node of a graph stores.</summary>
    private static readonly StructSchema s_node = new("SMNode_Base",
    [
        new PropertyField("UnknownNodeFlag1", PropertyType.Byte),
        new PropertyField("NodePosition", PropertyType.StructOf(EngineStructs.Vector2D)),
        null,
        null,
        new PropertyField("UnknownNodeFlag2", PropertyType.Byte),
        new PropertyField("UnknownNodeFlag3", PropertyType.Byte),
        new PropertyField("UnknownNodeFlag4", PropertyType.Byte),
        new PropertyField(Guid, PropertyType.StructOf(EngineStructs.Guid)),
        new PropertyField("OwnerGuid", PropertyType.StructOf(EngineStructs.Guid)),
        null,
        new PropertyField("NodeName", PropertyType.String),
        new PropertyField(TemplateName, PropertyType.Name),
        new PropertyField("StackTemplateNames", PropertyType.ArrayOf(PropertyType.Name)),
        new PropertyField("UnknownNodeArray", PropertyType.ArrayOf(PropertyType.Object)),
        null,
        null,
        new PropertyField("GraphProperties", PropertyType.MapOf(PropertyType.StructOf(EngineStructs.Guid), PropertyType.StructOf(s_graphProperties))),
        new PropertyField("NodeInstanceClass", PropertyType.Object),
    ]);

    /// <summary>What a node that can be active stores.</summary>
    private static readonly StructSchema s_activeNode = new("SMState_Base",
    [
        new PropertyField(IsRootNode, PropertyType.Bool),
        new PropertyField("UnknownStateFlag1", PropertyType.Byte),
        new PropertyField("UnknownStateFlag2", PropertyType.Byte),
        new PropertyField("UnknownStateFlag3", PropertyType.Byte),
        new PropertyField("UnknownStateFlag4", PropertyType.Byte),
        new PropertyField("UnknownStateFlag5", PropertyType.Byte),
    ], s_node);

    private static readonly StructSchema s_state = new("SMState", [], s_activeNode);

    private static readonly StructSchema s_conduit = new("SMConduit",
    [
        new PropertyField("UnknownConduitFlag1", PropertyType.Byte),
        new PropertyField("UnknownConduitFlag2", PropertyType.Byte),
        new PropertyField("UnknownConduitFlag3", PropertyType.Byte),
        new PropertyField("UnknownConduitFlag4", PropertyType.Byte),
    ], s_activeNode);

    private static readonly StructSchema s_transition = new("SMTransition",
    [
        new PropertyField("UnknownTransitionNumber", PropertyType.Int32),
        .. Enumerable.Range(1, 11).Select(i => new PropertyField($"UnknownTransitionFlag{i}", PropertyType.Byte)),
        new PropertyField(FromGuid, PropertyType.StructOf(EngineStructs.Guid)),
        new PropertyField(ToGuid, PropertyType.StructOf(EngineStructs.Guid)),
    ], s_node);

    private static readonly StructSchema s_stateMachine = new("SMStateMachine",
    [
        .. Enumerable.Range(1, 6).Select(i => new PropertyField($"UnknownMachineFlag{i}", PropertyType.Byte)),
        null,
        new PropertyField(ReferencedClass, PropertyType.Object),
        new PropertyField(ReferencedTemplateName, PropertyType.Name),
        null,
        null,
        null,
    ], s_activeNode);

    /// <summary>The structs by script path.</summary>
    public static IReadOnlyDictionary<string, StructSchema> ByPath { get; } = new[] { s_graphProperty, s_state, s_conduit, s_transition, s_stateMachine }
        .ToDictionary(schema => ScriptPackage + schema.Name, StringComparer.Ordinal);
}
