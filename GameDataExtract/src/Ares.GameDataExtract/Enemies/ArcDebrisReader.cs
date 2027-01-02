using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;

namespace Ares.GameDataExtract.Enemies;

/// <summary>
/// Reads what becomes of the parts of an ARC that break, from the skeletal mesh component of its style. Values it does not
/// store take the script's own.
/// </summary>
internal sealed class ArcDebrisReader
{
    /// <summary>The script class of the component that holds an ARC's parts.</summary>
    public const string StyleComponentClass = "/Script/Angelscript.SkeletalMeshStyleComponent";

    private const string LargestMember = "DebrisCollisionSizeTreshold";
    private const string SetupMember = "DismembermentSetup";
    private const double DefaultLargest = 150;
    private const double DefaultChance = 0.2;

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcDebrisReader(ItemSources sources)
    {
        _sources = sources;
        _blueprints = new ArcBlueprints(sources);
    }

    /// <summary>What becomes of the broken parts of a style.</summary>
    /// <param name="styleClass">The style class.</param>
    /// <returns>The rules.</returns>
    /// <exception cref="InvalidDataException">The style has no skeletal mesh component, or its data does not decode.</exception>
    public ArcDebris Read(ExportRef styleClass)
    {
        ExportRef component = _blueprints.Template(styleClass, StyleComponentClass) ?? throw new InvalidDataException($"{styleClass.Path} has no skeletal mesh component");
        double largest = ArcDamageModelReader.Number(_blueprints.ScriptMembers(component), LargestMember, DefaultLargest);
        if (_blueprints.ScriptHolder(component, SetupMember) is not ({ } holder, { } package) || holder.Get<ObjectReference>(SetupMember).Value == 0)
        {
            return new ArcDebris(largest, null, []);
        }

        ExportRef asset = _sources.Packages.Reference(package, holder.Get<ObjectReference>(SetupMember).Value)
            ?? throw new InvalidDataException($"{component.Path}: the {SetupMember} cannot be resolved");
        PropertyBag setup = _blueprints.ScriptMembers(asset);
        return new ArcDebris(largest, setup.Get<PropertyBag?>("PartsToObliterateWhenDestroyed", null) is { } removed ? GameplayTagQuery.Of(removed) : null,
            [.. setup.Get<object[]>("DismembermentDefinitions", []).Cast<PropertyBag>().Append(null).Select(Rule)]);

        // The last rule is for the parts no other one is for. One that names no parts is for the searched ones.
        ArcDebrisRule Rule(PropertyBag? stored)
        {
            PropertyBag? values = stored ?? setup.Get<PropertyBag?>("DefaultDismembermentDefinition", null);
            bool stays = values is not null && values.Get("bStayAttachedEvenIfDirectlyDestroyed", false)
                && ArcDamageModelReader.Number(values, "ProbabilityOfBreakingOff", DefaultChance) < 1;
            return new ArcDebrisRule(stored?.Get<PropertyBag?>("PartQuery", null) is { } parts ? GameplayTagQuery.Of(parts) : null, stored is null, stays);
        }
    }
}

/// <summary>Whether parts of an ARC that break by themselves stay where they are.</summary>
/// <param name="Parts">The parts it is for, or null for none by their tags.</param>
/// <param name="ForOthers">Whether it is for every part no earlier rule is for.</param>
/// <param name="Stays">Whether they stay on the ARC, always or by chance.</param>
internal sealed record ArcDebrisRule(GameplayTagQuery? Parts, bool ForOthers, bool Stays);

/// <summary>What becomes of the parts of an ARC that break and that nothing can be found in.</summary>
/// <param name="Largest">The size up to which clients let a part fall by themselves, in centimetres.</param>
/// <param name="Removed">The parts that vanish, or null for none.</param>
/// <param name="Rules">Which parts stay on the ARC; the first rule for a part counts.</param>
internal sealed record ArcDebris(double Largest, GameplayTagQuery? Removed, IReadOnlyList<ArcDebrisRule> Rules)
{
    /// <summary>
    /// Whether the server moves a part once it breaks: it comes off, and is too large for clients to let it fall by
    /// themselves. The size of a part is the middle one of the three sides of the box around its body.
    /// </summary>
    /// <param name="tags">The part's tags.</param>
    /// <param name="shapes">The corners of the shapes of its body.</param>
    /// <returns>Whether it does.</returns>
    public bool IsMoved(IReadOnlyCollection<string> tags, IEnumerable<Vector3D[]> shapes)
    {
        Vector3D[] corners = [.. shapes.SelectMany(static shape => shape)];
        if (corners.Length == 0 || Removed?.Matches(tags) == true || Rules.FirstOrDefault(rule => rule.ForOthers || rule.Parts?.Matches(tags) == true) is { Stays: true })
        {
            return false;
        }

        double[] sides = [Side(static corner => corner.X), Side(static corner => corner.Y), Side(static corner => corner.Z)];
        return sides.Order().ElementAt(1) > Largest;

        double Side(Func<Vector3D, double> axis) => corners.Max(axis) - corners.Min(axis);
    }
}
