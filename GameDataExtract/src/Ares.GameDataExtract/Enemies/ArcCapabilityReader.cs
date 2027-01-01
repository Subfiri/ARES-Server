using Ares.Common.GameData;
using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.Enemies;

namespace Ares.GameDataExtract.Enemies;

/// <summary>
/// Reads the capabilities of ARC classes from the capability definitions of the class default's capability service. A
/// capability's id is its place among the capabilities the definitions make (see <see cref="Made"/>); its parts are the
/// damage model's parts its definition's required tags match. The static mesh parts of the ARC's style and its proxies count
/// towards the ids too, although the damage model does not hold them; a capability of these alone belongs to the parts that carry them.
/// </summary>
internal sealed class ArcCapabilityReader
{
    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcCapabilityReader(ItemSources sources)
    {
        _sources = sources;
        _blueprints = new ArcBlueprints(sources);
    }

    /// <summary>The capabilities of the ARC class of <paramref name="model"/>, by id; none without a capability service.</summary>
    /// <exception cref="InvalidDataException">The capability definitions do not decode or hold a reference that cannot be resolved.</exception>
    public IReadOnlyList<ArcCapability> Read(ArcDamageModel model)
    {
        ExportRef classExport = _blueprints.Export(model.ArcClass);
        if (_blueprints.Component(classExport, "CapabilityService") is not { } service
            || _blueprints.ScriptHolder(service, "CapabilityDefinitions") is not ({ } holder, { } package))
        {
            return [];
        }

        ExportRef style = _blueprints.StyleClass(classExport);
        // Without a skeleton they are the parts of the damage model.
        IReadOnlyList<StaticPart> staticParts = _blueprints.StyleAssets(style) is null ? [] : _blueprints.StaticParts(style);
        Lazy<IReadOnlyList<SkeletalSocket>> sockets = new(() => new TraceProjectileReader(_sources).Style(classExport).Sockets);
        return
        [
            .. Made(holder.Get<object[]>("CapabilityDefinitions").Cast<PropertyBag>(), model.Parts, [.. staticParts.Select(part => part.Tags)])
                .Select((made, id) => Mounted(Capability(model.ArcClass, id, made, package), made.Definition, model, staticParts, sockets)),
        ];
    }

    /// <summary>
    /// <paramref name="capability"/> with the parts that carry its static mesh parts, when it belongs to these alone; the same
    /// one when it does not, or when one of them is attached to a bone that is no part of <paramref name="model"/>. One that is
    /// attached to no bone hangs on the ARC itself, which its frame is.
    /// </summary>
    internal static ArcCapability Mounted(ArcCapability capability, PropertyBag definition, ArcDamageModel model, IReadOnlyList<StaticPart> staticParts,
        Lazy<IReadOnlyList<SkeletalSocket>> sockets)
    {
        if (capability.PartIds.Count > 0 || definition.Get("bCreatePerMatchingPart", ArcWeaponDefaults.CreatePerMatchingPart))
        {
            return capability;
        }

        GameplayTagQuery required = GameplayTagQuery.Of(definition.Get<PropertyBag>("RequiredTags"));
        StaticPart[] own = [.. staticParts.Where(part => required.Matches(part.Tags))];
        ArcMount[] mounts = [.. own.Select(Mount).OfType<ArcMount>()];
        return mounts.Length == own.Length ? capability with { PartIds = [.. mounts.Select(mount => mount.PartId)], Mounts = mounts } : capability;

        ArcMount? Mount(StaticPart part)
        {
            if (part.Socket is not { } socket)
            {
                return new ArcMount(model.FramePartId, null, part.Tags);
            }

            string bone = sockets.Value.FirstOrDefault(candidate => candidate.Name == socket)?.Bone ?? socket;
            return model.Parts.FirstOrDefault(candidate => candidate.Bone == bone) is { } carrier ? new ArcMount(carrier.PartId, socket, part.Tags) : null;
        }
    }

    /// <summary>
    /// The capabilities <paramref name="definitions"/> make, in id order, with the damage model's parts each belongs to and
    /// how many parts match its definition, among <paramref name="parts"/> and the static mesh parts with tags
    /// <paramref name="staticParts"/>. A definition makes one capability of all its matching parts, or with
    /// <c>bCreatePerMatchingPart</c> one per matching part, in part order with the static mesh parts last; it makes none,
    /// and takes no id, when no part matches.
    /// </summary>
    /// <exception cref="InvalidDataException">A definition's required tags or per-part flag do not decode.</exception>
    internal static List<(PropertyBag Definition, int[] PartIds, int MatchingParts)> Made(
        IEnumerable<PropertyBag> definitions,
        IReadOnlyList<ArcDamagePart> parts,
        IReadOnlyList<IReadOnlyList<string>> staticParts)
    {
        List<(PropertyBag Definition, int[] PartIds, int MatchingParts)> made = [];
        foreach (PropertyBag definition in definitions)
        {
            if (definition.Get<PropertyBag?>("RequiredTags", null) is not { } stored)
            {
                continue;
            }

            GameplayTagQuery required = GameplayTagQuery.Of(stored);
            int[] matching = [.. parts.Where(part => required.Matches(part.Tags)).Select(part => part.PartId)];
            int matchingStatic = staticParts.Count(required.Matches);
            int count = matching.Length + matchingStatic;
            if (definition.Get("bCreatePerMatchingPart", ArcWeaponDefaults.CreatePerMatchingPart))
            {
                made.AddRange(matching.Select(part => (definition, new[] { part }, count)));
                made.AddRange(Enumerable.Repeat((definition, Array.Empty<int>(), count), matchingStatic));
            }
            else if (count > 0)
            {
                made.Add((definition, matching, count));
            }
        }

        return made;
    }

    private ArcCapability Capability(string arcClass, int id, (PropertyBag Definition, int[] PartIds, int MatchingParts) made, CookedPackage package)
    {
        PropertyBag definition = made.Definition;
        ExportRef? ability = Reference(definition, "GrantedAbilityType", package);
        return new ArcCapability(
            arcClass,
            id,
            definition.Get("OptionalName", CookedPackage.NoneName),
            made.PartIds,
            made.MatchingParts,
            ArcDamageModelReader.Number(definition, "RequiredIntactnessUNorm", ArcWeaponDefaults.RequiredIntactness),
            definition.Get("bRequireTargetToStart", ArcWeaponDefaults.RequireTargetToStart),
            Reference(definition, "StateMachine", package),
            ability,
            ability is { } blueprint ? _sources.Layouts.NameOf(_blueprints.ScriptClass(blueprint), "U") : null)
        {
            Groups = definition.Get("Groups", Array.Empty<string>()),
        };
    }

    private ExportRef? Reference(PropertyBag definition, string member, CookedPackage package) =>
        definition.Get<ObjectReference?>(member, null) is { } reference ? _sources.Packages.Reference(package, reference.Value) : null;
}
