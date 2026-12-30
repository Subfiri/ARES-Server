using Ares.Common.GameData;
using Ares.GameDataExtract.Characters;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;

namespace Ares.GameDataExtract.Enemies;

/// <summary>
/// Reads what walking ARCs do to a player their body or a leg runs into: from the component of their class that applies
/// effects on contact, its one effect, and the effect that one applies in turn, which keeps the player from being hit again.
/// </summary>
internal sealed class ArcBodyHitReader
{
    private const string ComponentClass = "/Script/Angelscript.ConstructableCollisionGameplayEffectApplicatorComponent";
    private const string ImmunityTag = "Status.Immunity.ConstructableCollision";

    // Engine values: the shape stops bodies, alone or for traces too, which is what a shape does that says nothing.
    private const byte PhysicsOnly = 2;
    private const byte QueryAndPhysics = 3;

    // Engine value: the shape stops traces alone.
    private const byte QueryOnly = 1;

    private static readonly Transform s_inPlace = new(Quaternion.Identity, default, new Vector3D(1, 1, 1));

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;
    private readonly ArcBalancing _balancing;
    private readonly DamageEffectReader _damage;
    private readonly GameplayEffectReader _effects;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcBodyHitReader(ItemSources sources)
    {
        _sources = sources;
        _blueprints = new ArcBlueprints(sources);
        _balancing = new ArcBalancing(sources);
        _damage = new DamageEffectReader(sources);
        _effects = new GameplayEffectReader(sources);
    }

    /// <summary>What the body of an ARC does to players.</summary>
    /// <param name="classExport">The ARC's class.</param>
    /// <param name="model">Its damage model.</param>
    /// <param name="shapes">The shapes of its parts that move with a body, by the id of the body's part.</param>
    /// <returns>It, or null for an ARC without the component.</returns>
    /// <exception cref="InvalidDataException">The component's data does not decode or is of a kind that is not known.</exception>
    public ArcBodyHit? Read(ExportRef classExport, ArcDamageModel model, IReadOnlyList<ArcBodyShape> shapes)
    {
        if (_blueprints.Template(classExport, ComponentClass) is not { } component)
        {
            return null;
        }

        if (_blueprints.ScriptHolder(component, "Mappings") is not ({ } holder, { } package) || holder.Get<object[]>("Mappings", []) is not [PropertyBag mapping]
            || mapping.Get<object[]>("Effects", []) is not [ObjectReference reference] || _sources.Packages.Reference(package, reference.Value) is not { } effect)
        {
            throw new InvalidDataException($"{component.Path} does not apply one effect for one group of parts");
        }

        GameplayTagQuery parts = GameplayTagQuery.Of(mapping.Get<PropertyBag>("PartQuery"));
        PropertyBag values = _blueprints.ScriptMembers(component);
        PropertyBag? curve = values.Get<PropertyBag?>("VelocityToDamageCurve", null);
        if (curve?.Get("ExternalCurve", new ObjectReference(0)).Value is not (null or 0))
        {
            throw new InvalidDataException($"{component.Path} keeps its curve in an asset");
        }

        return new ArcBodyHit(
            _damage.Scale(effect, TraceProjectileReader.AttackDamage([Attacking(mapping, model).Tags], TraceProjectileReader.DamageSections(_balancing.Entry(model.ArcClass)))),
            curve?.Get<PropertyBag?>("EditorCurveData", null) is { } keys && keys.Contains("Keys") ? [.. keys.Get<object[]>("Keys").Cast<FloatCurveKey>()] : ArcBodyHitDefaults.Shares,
            ImmuneSeconds(effect),
            ArcDamageModelReader.Number(values, "MinKnockbackVelocity", ArcBodyHitDefaults.PushSpeed),
            BlastPushReader.Strength(values, "MinKnockbackMagnitude", ArcBodyHitDefaults.Push),
            ArcDamageModelReader.Number(values, "MaxKnockbackVelocity", ArcBodyHitDefaults.HardPushSpeed),
            BlastPushReader.Strength(values, "MaxKnockbackMagnitude", ArcBodyHitDefaults.HardPush),
            [.. shapes.Where(shape => parts.Matches(model.Parts[shape.BodyPartId].Tags))]);
    }

    /// <summary>The corners of the shapes of a physics body that stop other bodies, in the space of its bone. A round one counts as the box around it.</summary>
    /// <param name="body">The body.</param>
    /// <param name="every">Whether to take the shapes that stop no body as well.</param>
    /// <param name="traced">Whether to take the shapes that stop traces, such as those of shots, instead of the ones that stop bodies.</param>
    /// <returns>The corners of each shape.</returns>
    public static IEnumerable<Vector3D[]> Shapes(PropertyBag body, bool every = false, bool traced = false)
    {
        PropertyBag? all = body.Get<PropertyBag?>("AggGeom", null);
        return
        [
            .. Of("ConvexElems").Select(Corners),
            .. Of("BoxElems").Select(static shape => Corners(shape, Number(shape, "X") / 2, Number(shape, "Y") / 2, Number(shape, "Z") / 2)),
            .. Of("SphereElems").Select(static shape => Corners(shape, Number(shape, "Radius"), Number(shape, "Radius"), Number(shape, "Radius"))),
            .. Of("SphylElems").Select(static shape => Corners(shape, Number(shape, "Radius"), Number(shape, "Radius"), Number(shape, "Radius") + (Number(shape, "Length") / 2))),
        ];

        static double Number(PropertyBag shape, string member) => ArcDamageModelReader.Number(shape, member, 1);

        IEnumerable<PropertyBag> Of(string kind) => (all?.Get<object[]>(kind, []) ?? []).Cast<PropertyBag>()
            .Where(shape => every || (shape.Get("CollisionEnabled", QueryAndPhysics) is var enabled && (enabled == QueryAndPhysics || enabled == (traced ? QueryOnly : PhysicsOnly))));
    }

    // The corners of a convex shape.
    private static Vector3D[] Corners(PropertyBag shape)
    {
        Transform place = shape.Contains("Transform") ? TransformMath.Read(shape.Get<PropertyBag>("Transform")) : s_inPlace;
        return [.. shape.Get<object[]>("VertexData", []).Select(corner => TransformMath.Compose(s_inPlace with { Translation = (Vector3D)corner }, place).Translation)];
    }

    // The corners of a box, or of the box around a ball or a capsule.
    private static Vector3D[] Corners(PropertyBag shape, double x, double y, double z)
    {
        Transform place = TransformMath.FromParts(shape.Get("Center", default(Vector3D)), shape.Contains("Rotation") ? shape.Get<Rotator>("Rotation") : default, new Vector3D(1, 1, 1));
        return
        [
            .. from i in new[] { -1, 1 }
               from j in new[] { -1, 1 }
               from k in new[] { -1, 1 }
               select TransformMath.Compose(s_inPlace with { Translation = new Vector3D(x * i, y * j, z * k) }, place).Translation,
        ];
    }

    // The part whose damage it deals: the first its query names, else the first part of all.
    private static ArcDamagePart Attacking(PropertyBag mapping, ArcDamageModel model) =>
        (mapping.Get<PropertyBag?>("DamagingPartTagQuery", null) is { } query && query.Get<object[]>("TagDictionary", []).Length > 0
            ? model.Parts.FirstOrDefault(part => GameplayTagQuery.Of(query).Matches(part.Tags)) : null) ?? model.Parts[model.FramePartId];

    // How long the effect that a hit applies in turn keeps the player from being hit again.
    private double ImmuneSeconds(ExportRef effect)
    {
        GameplayEffectDefinition[] applied = [.. _effects.Applies(effect).Select(_effects.Read)];
        return applied is [{ Duration: { } seconds } immunity] && immunity.GrantedTags.Contains(ImmunityTag)
            ? seconds
            : throw new InvalidDataException($"{effect.Path} does not keep whom it hits from being hit again");
    }
}
