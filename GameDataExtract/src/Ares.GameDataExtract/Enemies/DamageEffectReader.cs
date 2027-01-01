using Ares.GameDataExtract.Characters;
using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;

namespace Ares.GameDataExtract.Enemies;

/// <summary>
/// Reads the damage a gameplay effect Blueprint deals through its damage calculation: its class default's executions
/// (<c>UGameplayEffect.Executions</c>), whose modifiers each set one captured damage attribute to a fixed amount, or to an
/// amount for the speed of the ARC that deals it. Modifiers of another kind are refused rather than misread.
/// </summary>
internal sealed class DamageEffectReader
{
    // The script effect that runs the damage calculation; it stores no more than the effect it derives from.
    private const string DefaultDamageEffect = "/Script/Angelscript.PioneerDefaultDamageEffect";

    // The script effect that deals the damage another effect gives it, by damage tag.
    private const string TaggedDamageEffect = "/Script/Angelscript.PioneerSimpleTagOnlyDamageEffect";

    // The magnitude calculation that gives the share of its wanted speed an ARC has, 1 at most.
    private const string SpeedCalculation = "/Script/Angelscript.PioneerVelocityDamageModMagnitudeCalculation";

    private const string Executions = "Executions";
    private const string CalculationModifiers = "CalculationModifiers";
    private const string CapturedAttribute = "CapturedAttribute";
    private const string PhysicalDamage = "PhysicalDamage";
    private const string ShieldBypass = "ArmorBypass";

    /// <summary><c>FGameplayEffectExecutionScopedModifierInfo</c>: a change to an attribute only its calculation sees.</summary>
    private static readonly StructSchema s_scopedModifier = new("GameplayEffectExecutionScopedModifierInfo",
    [
        new PropertyField(CapturedAttribute, PropertyType.StructOf(GameplayEffectSchemas.AttributeCaptureDefinition)),
        new PropertyField("TransientAggregatorIdentifier", PropertyType.StructOf(EngineStructs.GameplayTag)),
        new PropertyField("AggregatorType", PropertyType.ByteEnum),
        new PropertyField("ModifierOp", PropertyType.ByteEnum),
        new PropertyField("ModifierMagnitude", PropertyType.StructOf(GameplayEffectSchemas.ModifierMagnitude)),
        new PropertyField("EvaluationChannelSettings", PropertyType.StructOf(GameplayEffectSchemas.EvaluationChannelSettings)),
        new PropertyField("SourceTags", PropertyType.StructOf(GameplayEffectSchemas.TagRequirements)),
        new PropertyField("TargetTags", PropertyType.StructOf(GameplayEffectSchemas.TagRequirements)),
    ]);

    /// <summary><c>FConditionalGameplayEffect</c>: an effect that follows when the source has the tags.</summary>
    private static readonly StructSchema s_conditionalEffect = new("ConditionalGameplayEffect",
    [
        new PropertyField("EffectClass", PropertyType.Object),
        new PropertyField("RequiredSourceTags", PropertyType.StructOf(EngineStructs.GameplayTagContainer)),
    ]);

    /// <summary><c>FGameplayEffectExecutionDefinition</c>: a calculation the effect runs and what it passes in.</summary>
    private static readonly StructSchema s_execution = new("GameplayEffectExecutionDefinition",
    [
        new PropertyField("CalculationClass", PropertyType.Object),
        new PropertyField("PassedInTags", PropertyType.StructOf(EngineStructs.GameplayTagContainer)),
        new PropertyField(CalculationModifiers, PropertyType.ArrayOf(PropertyType.StructOf(s_scopedModifier))),
        new PropertyField("ConditionalGameplayEffects", PropertyType.ArrayOf(PropertyType.StructOf(s_conditionalEffect))),
    ]);

    /// <summary><c>UGameplayEffect</c> up to its executions.</summary>
    private static readonly StructSchema s_effect = new(GameplayEffectSchemas.GameplayEffect.Name,
        [.. GameplayEffectSchemas.GameplayEffect.Members, new PropertyField(Executions, PropertyType.ArrayOf(PropertyType.StructOf(s_execution)))]);

    /// <summary>The effect classes a damage effect may derive from. A stored value of an unknown member is refused.</summary>
    private static readonly Dictionary<string, StructSchema> s_bases = new(StringComparer.Ordinal)
    {
        [GameplayEffectSchemas.GameplayEffectClass] = s_effect,
        [DefaultDamageEffect] = s_effect,
        [GameplayEffectSchemas.ConstructableGameplayEffectClass] =
            new StructSchema(GameplayEffectSchemas.ConstructableGameplayEffectClass, GameplayEffectSchemas.ConstructableGameplayEffect.Members, s_effect),
    };

    /// <summary>The damage type each attacker attribute deals.</summary>
    private static readonly Dictionary<string, ArcDamageType> s_types = new(StringComparer.Ordinal)
    {
        [PhysicalDamage] = ArcDamageType.Blunt,
        ["ExplosiveDamage"] = ArcDamageType.Explosive,
        ["FireDamage"] = ArcDamageType.Thermal,
        ["ElectricDamage"] = ArcDamageType.Shock,
        ["MeleeDamage"] = ArcDamageType.Melee,
    };

    /// <summary>The damage type each damage tag deals, of those an ARC's effect is known to use.</summary>
    private static readonly Dictionary<string, ArcDamageType> s_taggedTypes = new(StringComparer.Ordinal) { ["Attribute.Damage.ArmorOnly"] = ArcDamageType.ArmorOnly };

    private readonly ItemSources _sources;
    private readonly ClassSchemas _classes;
    private readonly GameplayEffectReader _attributes;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public DamageEffectReader(ItemSources sources)
    {
        _sources = sources;
        _attributes = new GameplayEffectReader(sources);
        _classes = new ClassSchemas(sources.Packages, s_bases.GetValueOrDefault);
    }

    /// <summary>The damage of each type the effect class <paramref name="effectClass"/> (a Blueprint class export) deals, in stored order.</summary>
    /// <exception cref="UnsupportedCapabilityException">The effect deals no damage, or damage that is no fixed amount of a damage attribute.</exception>
    /// <exception cref="InvalidDataException">The class derives from another effect, or its executions cannot be read.</exception>
    public IReadOnlyList<ArcAttackDamage> Read(ExportRef effectClass)
    {
        (ArcAttackDamage[] damage, bool bySpeed) = ReadAtSpeed(effectClass);
        return bySpeed ? throw new UnsupportedCapabilityException($"{effectClass.Path} deals its damage by the speed of who deals it") : damage;
    }

    /// <summary>
    /// The effect classes a list member of an ability names and the damage they deal together; those that deal none, such as
    /// one that only pushes, are among the classes. A stun can bring damage with it, which counts as its own.
    /// </summary>
    /// <param name="blueprints">Finds the member.</param>
    /// <param name="defaults">The ability's class default object.</param>
    /// <param name="member">The list of effects.</param>
    /// <param name="own">The damage the attacking part has itself, which an effect may multiply.</param>
    /// <returns>The class paths and the damage.</returns>
    /// <exception cref="UnsupportedCapabilityException">No effect deals any damage.</exception>
    public (string[] Effects, ArcAttackDamage[] Damage) ReadAll(ArcBlueprints blueprints, ExportRef defaults, string member, Func<ArcAttackDamage> own) =>
        blueprints.ScriptHolder(defaults, member) is ({ } holder, { } package) ? ReadAll(defaults.Path, holder, package, member, own)
            : throw new UnsupportedCapabilityException($"{defaults.Path} has no {member}");

    /// <summary>The effect classes a list of <paramref name="holder"/>, stored in <paramref name="package"/>, names and the damage they deal together.</summary>
    /// <exception cref="UnsupportedCapabilityException">No effect deals any damage.</exception>
    public (string[] Effects, ArcAttackDamage[] Damage) ReadAll(string owner, PropertyBag holder, CookedPackage package, string member, Func<ArcAttackDamage> own)
    {
        ExportRef[] effects = [.. holder.Get<object[]>(member, []).Cast<ObjectReference>().Select(reference => _sources.Packages.Reference(package, reference.Value)).OfType<ExportRef>()];
        List<ArcAttackDamage> damage = [];
        foreach (ExportRef effect in effects)
        {
            PropertyBag[] modifiers = Modifiers(effect);
            if (modifiers.Length == 0)
            {
                damage.AddRange(Tagged(effect));
                continue;
            }

            damage.AddRange(Dealt(effect, own));
        }

        return damage.Count > 0 ? ([.. effects.Select(effect => effect.Path)], [.. damage]) : throw new UnsupportedCapabilityException($"{owner} has no {member} that deal damage");
    }

    /// <summary>
    /// The damage of each type the effect class <paramref name="effectClass"/> deals, as <see cref="Read"/>, and whether that
    /// is what it deals at the full speed of who deals it: a share of it at a lower speed.
    /// </summary>
    /// <exception cref="UnsupportedCapabilityException">
    /// The effect deals no damage, or damage of one type by speed and of another as a fixed amount, or neither of these.
    /// </exception>
    /// <exception cref="InvalidDataException">The class derives from another effect, or its executions cannot be read.</exception>
    public (ArcAttackDamage[] Damage, bool BySpeed) ReadAtSpeed(ExportRef effectClass)
    {
        (ArcAttackDamage Damage, bool BySpeed)[] read = [.. Modifiers(effectClass).Select(modifier => Damage(effectClass, ArcBlueprints.ClassDefault(effectClass).Package, modifier))];
        return read.Select(damage => damage.BySpeed).Distinct().Count() switch
        {
            0 => throw new UnsupportedCapabilityException($"{effectClass.Path} deals no damage"),
            1 => ([.. read.Select(damage => damage.Damage)], read[0].BySpeed),
            _ => throw new UnsupportedCapabilityException($"{effectClass.Path} deals only some of its damage by speed"),
        };
    }

    /// <summary>
    /// What the effect class <paramref name="effectClass"/> makes of the damage <paramref name="own"/> that the attacking
    /// part has itself: its modifiers may only multiply the damage of a type.
    /// </summary>
    /// <exception cref="UnsupportedCapabilityException">A modifier does something else.</exception>
    /// <exception cref="InvalidDataException">The class derives from another effect, or its executions cannot be read.</exception>
    public ArcAttackDamage Scale(ExportRef effectClass, ArcAttackDamage own)
    {
        double amount = own.Amount;
        foreach (PropertyBag modifier in Modifiers(effectClass))
        {
            PropertyBag? magnitude = modifier.Get<PropertyBag?>("ModifierMagnitude", null);
            if (Operation(modifier) != GameplayModifierOperation.MultiplyAdditive || Kind(magnitude) != GameplayMagnitudeKind.ScalableFloat
                || Fixed(magnitude?.Get<PropertyBag?>("ScalableFloatMagnitude", null), 0) is not { } factor)
            {
                throw new UnsupportedCapabilityException($"{effectClass.Path} does more than multiply its part's damage");
            }

            if (Type(effectClass, modifier) == own.Type)
            {
                amount *= factor;
            }
        }

        return own with { Amount = amount };
    }

    /// <summary>
    /// The damage the effect class <paramref name="effectClass"/> deals: what it makes of the damage of the attacking part when it
    /// only multiplies that (<see cref="Scale"/>), else what it sets itself (<see cref="Read"/>).
    /// </summary>
    /// <param name="effectClass">The effect.</param>
    /// <param name="own">The damage the attacking part has itself.</param>
    /// <returns>The damage of each type.</returns>
    /// <exception cref="UnsupportedCapabilityException">A modifier does something else.</exception>
    /// <exception cref="InvalidDataException">The class derives from another effect, or its executions cannot be read.</exception>
    public IReadOnlyList<ArcAttackDamage> Dealt(ExportRef effectClass, Func<ArcAttackDamage> own) =>
        Array.TrueForAll(Modifiers(effectClass), modifier => Operation(modifier) == GameplayModifierOperation.MultiplyAdditive) ? [Scale(effectClass, own())] : Read(effectClass);

    /// <summary>
    /// The damage the effect class <paramref name="effectClass"/> gives something that has none yet, such as a grenade whose
    /// attributes it sets up: the fixed amount it adds to a damage attribute or puts in its place.
    /// </summary>
    /// <exception cref="UnsupportedCapabilityException">It does not change exactly one damage attribute, by a fixed amount.</exception>
    /// <exception cref="InvalidDataException">The class derives from no known effect class itself, or a value cannot be read.</exception>
    public ArcAttackDamage Given(ExportRef effectClass)
    {
        IReadOnlyList<GameplayEffectModifier> modifiers = _attributes.Read(effectClass).Modifiers;
        return modifiers is [{ MagnitudeKind: GameplayMagnitudeKind.ScalableFloat, Operation: GameplayModifierOperation.AddBase or GameplayModifierOperation.Override } only]
            && s_types.TryGetValue(only.Attribute, out ArcDamageType type)
            ? new ArcAttackDamage(type, only.Coefficient)
            : throw new UnsupportedCapabilityException($"{effectClass.Path} does not give one damage attribute a fixed amount");
    }

    /// <summary>
    /// What the damage calculation of the effect class <paramref name="effectClass"/> does to the health of who an item applies it to:
    /// the damage it deals past their shield, and the health they get, which the game stores as damage below zero.
    /// </summary>
    /// <exception cref="InvalidDataException">It does anything else, or its executions cannot be read.</exception>
    public (double Damage, double Health) OnHealth(ExportRef effectClass)
    {
        (double dealt, double given) = (0, 0);
        foreach (PropertyBag modifier in Modifiers(_attributes.Stored(effectClass, [Executions], _classes)))
        {
            PropertyBag? magnitude = modifier.Get<PropertyBag?>("ModifierMagnitude", null);
            double? amount = Sets(modifier) && Kind(magnitude) == GameplayMagnitudeKind.ScalableFloat ? Fixed(magnitude?.Get<PropertyBag?>("ScalableFloatMagnitude", null), 0) : null;
            switch (Attribute(modifier), amount)
            {
                case (ShieldBypass, >= 0):
                    dealt += amount.Value;
                    break;
                case (PhysicalDamage, <= 0):
                    given -= amount.Value;
                    break;
                default:
                    throw new InvalidDataException($"{effectClass.Path} changes the health by {Attribute(modifier)} in a way that is not read");
            }
        }

        return (dealt, given);
    }

    // The damage of the effects an effect applies along with itself, such as that of a stun. The script effect that deals it
    // only has the amount of each damage tag, which is left to the effect that applies it.
    private IEnumerable<ArcAttackDamage> Tagged(ExportRef effectClass)
    {
        ExportRef defaults = ArcBlueprints.ClassDefault(effectClass);
        string prefix = defaults.Path + ":";
        return from component in defaults.Package.Exports.Select(export => new ExportRef(defaults.Package, export))
               where component.Path.StartsWith(prefix, StringComparison.Ordinal)
                   && _sources.Packages.ScriptPath(component.Export.Class) == GameplayEffectSchemas.TaggedEffectsComponentClass
               from applied in PropertyReader.ReadPrefix(component.Package, CookedPackage.StartOf(component.Export), GameplayEffectSchemas.TaggedEffectsComponent, out _)
                   .Get<object[]>("Effects", []).Cast<PropertyBag>()
               where Script(component.Package, applied.Get("EffectClass", new ObjectReference(0)).Value) == TaggedDamageEffect
               from amount in applied.Get<object[]>("Amounts", []).Cast<PropertyBag>()
               select new ArcAttackDamage(
                   amount.Get<PropertyBag?>("Tag", null)?.Get("TagName", "") is { } tag && s_taggedTypes.TryGetValue(tag, out ArcDamageType type)
                       ? type
                       : throw new UnsupportedCapabilityException($"{effectClass.Path} deals damage of no known type"),
                   ArcDamageModelReader.Number(amount, "Amount", 0));
    }

    // The script path of what a package names; null when that is no script object.
    private string? Script(CookedPackage package, int reference) =>
        package.IsImportReference(reference) ? _sources.Packages.ScriptPath(package.Header.Imports[-reference - 1]) : null;

    // The modifiers of an effect's executions, in stored order.
    private PropertyBag[] Modifiers(ExportRef effectClass)
    {
        if (effectClass.Export.Super.Kind != PackageObjectKind.ScriptImport
            || _sources.Packages.ScriptPath(effectClass.Export.Super) is not { } super || !s_bases.ContainsKey(super))
        {
            throw new InvalidDataException($"{effectClass.Path} does not derive from {string.Join(" or ", s_bases.Keys)} itself");
        }

        ExportRef defaults = ArcBlueprints.ClassDefault(effectClass);
        return Modifiers(SchemaPrefix.Read(defaults.Package, defaults.Export, _classes.ForObject(defaults), [Executions]));
    }

    private static PropertyBag[] Modifiers(PropertyBag effect) =>
    [
        .. effect.Get<object[]>(Executions, []).Cast<PropertyBag>()
            .SelectMany(execution => execution.Get<object[]>(CalculationModifiers, []).Cast<PropertyBag>()),
    ];

    private static ArcDamageType Type(ExportRef effectClass, PropertyBag modifier)
    {
        string attribute = Attribute(modifier);
        return s_types.TryGetValue(attribute, out ArcDamageType type)
            ? type
            : throw new UnsupportedCapabilityException($"{effectClass.Path} changes {(attribute.Length > 0 ? attribute : "no attribute")}, which is no known damage");
    }

    private static string Attribute(PropertyBag modifier) =>
        modifier.Get<PropertyBag?>(CapturedAttribute, null)?.Get<PropertyBag?>("AttributeToCapture", null)?.Get("AttributeName", "") ?? "";

    private static GameplayModifierOperation Operation(PropertyBag modifier) =>
        (GameplayModifierOperation)modifier.Get("ModifierOp", (byte)GameplayModifierOperation.AddBase);

    // The attributes of who deals the damage hold none of their own, so replacing one and adding to it come to the same.
    private static bool Sets(PropertyBag modifier) => Operation(modifier) is GameplayModifierOperation.AddBase or GameplayModifierOperation.Override;

    private static GameplayMagnitudeKind Kind(PropertyBag? magnitude) =>
        (GameplayMagnitudeKind)(magnitude?.Get("MagnitudeCalculationType", (byte)GameplayMagnitudeKind.ScalableFloat) ?? (byte)GameplayMagnitudeKind.ScalableFloat);

    private (ArcAttackDamage Damage, bool BySpeed) Damage(ExportRef effectClass, CookedPackage package, PropertyBag modifier)
    {
        ArcDamageType type = Type(effectClass, modifier);

        PropertyBag? magnitude = modifier.Get<PropertyBag?>("ModifierMagnitude", null);
        GameplayMagnitudeKind kind = Kind(magnitude);
        double? amount = kind switch
        {
            GameplayMagnitudeKind.ScalableFloat => Fixed(magnitude?.Get<PropertyBag?>("ScalableFloatMagnitude", null), 0),
            GameplayMagnitudeKind.CustomCalculationClass => AtSpeed(package, magnitude?.Get<PropertyBag?>("CustomMagnitude", null)),
            _ => null,
        };
        return Sets(modifier) && amount is { } dealt
            ? (new ArcAttackDamage(type, dealt), kind == GameplayMagnitudeKind.CustomCalculationClass)
            : throw new UnsupportedCapabilityException($"{effectClass.Path} does not set {Attribute(modifier)} to a fixed amount");
    }

    // What a magnitude that depends on speed is at full speed: its calculation gives the share of that speed and its
    // coefficient the rest. Null for one of another calculation or with more to it.
    private double? AtSpeed(CookedPackage package, PropertyBag? custom)
    {
        int calculation = custom?.Get("CalculationClassMagnitude", new ObjectReference(0)).Value ?? 0;
        bool bySpeed = Script(package, calculation) == SpeedCalculation;
        bool plain = Fixed(custom?.Get<PropertyBag?>("PreMultiplyAdditiveValue", null), 0) is 0 && Fixed(custom?.Get<PropertyBag?>("PostMultiplyAdditiveValue", null), 0) is 0
            && !Scaled(custom?.Get<PropertyBag?>("FinalLookupCurve", null));
        return bySpeed && plain ? Fixed(custom?.Get<PropertyBag?>("Coefficient", null), 1) : null;
    }

    // The value of a scalable float, or null when a curve scales it.
    private static double? Fixed(PropertyBag? number, double otherwise) =>
        number is null ? otherwise : Scaled(number.Get<PropertyBag?>("Curve", null)) ? null : ArcDamageModelReader.Number(number, "Value", otherwise);

    private static bool Scaled(PropertyBag? curve) => curve?.Get("CurveTable", new ObjectReference(0)).Value is not (null or 0);
}
