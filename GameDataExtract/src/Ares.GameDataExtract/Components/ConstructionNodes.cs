using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;

namespace Ares.GameDataExtract.Components;

/// <summary>What a component a Blueprint class adds hangs on.</summary>
/// <param name="Parent">Name of the other component.</param>
/// <param name="Socket">The socket or bone of it, or null for the component itself.</param>
internal readonly record struct ComponentAttachment(string Parent, string? Socket);

/// <summary>The components Blueprint classes add to their actors (<c>USCS_Node</c>), which are not attached to anything in the class itself.</summary>
internal static class ConstructionNodes
{
    /// <summary><c>USCS_Node.InternalVariableName</c>: the component's name.</summary>
    public const string ComponentName = "InternalVariableName";

    /// <summary><c>USCS_Node.AttachToName</c>: the socket or bone it hangs on.</summary>
    public const string AttachedTo = "AttachToName";

    private const string ParentName = "ParentComponentOrVariableName";
    private const string ChildNodes = "ChildNodes";

    private static readonly PackageObjectIndex s_node = PackageObjectIndex.FromScriptPath("/Script/Engine.SCS_Node");

    private static readonly StructSchema s_members = new("SCS_Node",
    [
        new PropertyField("ComponentClass", PropertyType.Object),
        new PropertyField("ComponentTemplate", PropertyType.Object),
        null,
        new PropertyField(AttachedTo, PropertyType.Name),
        new PropertyField(ParentName, PropertyType.Name),
        new PropertyField("ParentComponentOwnerClassName", PropertyType.Name),
        new PropertyField("bIsParentComponentNative", PropertyType.Bool),
        new PropertyField(ChildNodes, PropertyType.ArrayOf(PropertyType.Object)),
        null,
        new PropertyField("VariableGuid", PropertyType.StructOf(EngineStructs.Guid)),
        new PropertyField(ComponentName, PropertyType.Name),
    ]);

    /// <summary>The nodes of the Blueprint class in <paramref name="blueprint"/>, one for each component it adds.</summary>
    /// <exception cref="InvalidDataException">A node does not decode.</exception>
    public static IEnumerable<PropertyBag> Read(CookedPackage blueprint) => blueprint.Exports.Where(export => export.Class == s_node).Select(node => Read(blueprint, node));

    /// <summary>
    /// What the components the Blueprint class in <paramref name="blueprint"/> adds hang on, by their names. One that hangs on
    /// the actor's root is not among them.
    /// </summary>
    /// <exception cref="InvalidDataException">A node does not decode, or lists something else as its child.</exception>
    public static IReadOnlyDictionary<string, ComponentAttachment> Attachments(CookedPackage blueprint)
    {
        Dictionary<string, ComponentAttachment> attachments = new(StringComparer.Ordinal);
        foreach (PropertyBag node in Read(blueprint))
        {
            string name = Name(node, ComponentName) ?? throw new InvalidDataException($"{blueprint.Name} adds a component without a name");
            if (Name(node, ParentName) is { } parent)
            {
                attachments[name] = new ComponentAttachment(parent, Name(node, AttachedTo));
            }

            foreach (ObjectReference child in node.Get<object[]>(ChildNodes, []).Cast<ObjectReference>())
            {
                PropertyBag hung = child.Value > 0 && child.Value <= blueprint.Exports.Count && blueprint.Exports[child.Value - 1] is var export && export.Class == s_node
                    ? Read(blueprint, export)
                    : throw new InvalidDataException($"{blueprint.Name}: something else hangs on {name}");
                attachments[hung.Get(ComponentName, CookedPackage.NoneName)] = new ComponentAttachment(name, Name(hung, AttachedTo));
            }
        }

        return attachments;
    }

    private static PropertyBag Read(CookedPackage blueprint, ZenExport node) => PropertyReader.ReadPrefix(blueprint, CookedPackage.StartOf(node), s_members, out _);

    private static string? Name(PropertyBag node, string member) => node.Get(member, CookedPackage.NoneName) is var name && name != CookedPackage.NoneName ? name : null;
}
