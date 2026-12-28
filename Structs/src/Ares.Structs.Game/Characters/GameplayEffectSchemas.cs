using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Inventory;

namespace Ares.Structs.Game.Characters;

/// <summary>
/// The native gameplay effect classes (<c>UGameplayEffect</c> and its effect components) and the native structs they
/// hold, as cooked unversioned property blocks index them. Members whose type is not known are <see langword="null"/>:
/// a block that stores one cannot be read past it. <see cref="GameplayEffect"/> is known up to its modifiers; the
/// effect's tags are read from its components.
/// </summary>
public static class GameplayEffectSchemas
{
    /// <summary>Script path of <c>UGameplayEffect</c>.</summary>
    public const string GameplayEffectClass = "/Script/GameplayAbilities.GameplayEffect";

    /// <summary>Script path of <c>UConstructableGameplayEffect</c>.</summary>
    public const string ConstructableGameplayEffectClass = "/Script/EmbarkConstructable.ConstructableGameplayEffect";

    /// <summary>Script path of <c>UAssetTagsGameplayEffectComponent</c>: the tags the effect itself has.</summary>
    public const string AssetTagsComponentClass = "/Script/GameplayAbilities.AssetTagsGameplayEffectComponent";

    /// <summary>Script path of <c>UTargetTagsGameplayEffectComponent</c>: the tags the effect grants its target.</summary>
    public const string TargetTagsComponentClass = "/Script/GameplayAbilities.TargetTagsGameplayEffectComponent";

    /// <summary>Script path of <c>UTargetTagRequirementsGameplayEffectComponent</c>: the tags the effect needs on its target.</summary>
    public const string TargetTagRequirementsComponentClass = "/Script/GameplayAbilities.TargetTagRequirementsGameplayEffectComponent";

    /// <summary>Script path of <c>URemoveOtherGameplayEffectComponent</c>: the effects the effect removes when applied.</summary>
    public const string RemoveOtherComponentClass = "/Script/GameplayAbilities.RemoveOtherGameplayEffectComponent";

    /// <summary><c>FCurveTableRowHandle</c>: a curve table and a row name.</summary>
    public static StructSchema CurveTableRowHandle { get; } = new("CurveTableRowHandle",
    [
        new PropertyField("CurveTable", PropertyType.Object),
        new PropertyField("RowName", PropertyType.Name),
    ]);

    /// <summary><c>FDataRegistryType</c>: a registry name.</summary>
    public static StructSchema DataRegistryType { get; } = new("DataRegistryType", [new PropertyField("Name", PropertyType.Name)]);

    /// <summary><c>FScalableFloat</c>: a value, optionally scaled by a curve row.</summary>
    public static StructSchema ScalableFloat { get; } = new("ScalableFloat",
    [
        new PropertyField("Value", PropertyType.Float),
        new PropertyField("Curve", PropertyType.StructOf(CurveTableRowHandle)),
        new PropertyField("RegistryType", PropertyType.StructOf(DataRegistryType)),
    ]);

    /// <summary><c>FGameplayEffectAttributeCaptureDefinition</c>: the attribute a magnitude reads, from source or target.</summary>
    public static StructSchema AttributeCaptureDefinition { get; } = new("GameplayEffectAttributeCaptureDefinition",
    [
        new PropertyField("AttributeToCapture", PropertyType.StructOf(ItemAssetSchemas.GameplayAttribute)),
        new PropertyField("AttributeSource", PropertyType.ByteEnum),
        new PropertyField("bSnapshot", PropertyType.Bool),
    ]);

    /// <summary><c>FAttributeBasedFloat</c>: a magnitude computed from a captured attribute.</summary>
    public static StructSchema AttributeBasedFloat { get; } = new("AttributeBasedFloat",
    [
        new PropertyField("Coefficient", PropertyType.StructOf(ScalableFloat)),
        new PropertyField("PreMultiplyAdditiveValue", PropertyType.StructOf(ScalableFloat)),
        new PropertyField("PostMultiplyAdditiveValue", PropertyType.StructOf(ScalableFloat)),
        new PropertyField("BackingAttribute", PropertyType.StructOf(AttributeCaptureDefinition)),
        new PropertyField("AttributeCurve", PropertyType.StructOf(CurveTableRowHandle)),
        new PropertyField("AttributeCalculationType", PropertyType.ByteEnum),
        new PropertyField("FinalChannel", PropertyType.ByteEnum),
        new PropertyField("SourceTagFilter", PropertyType.StructOf(EngineStructs.GameplayTagContainer)),
        new PropertyField("TargetTagFilter", PropertyType.StructOf(EngineStructs.GameplayTagContainer)),
    ]);

    /// <summary><c>FCustomCalculationBasedFloat</c>: a magnitude a calculation class computes.</summary>
    public static StructSchema CustomCalculationBasedFloat { get; } = new("CustomCalculationBasedFloat",
    [
        new PropertyField("CalculationClassMagnitude", PropertyType.Object),
        new PropertyField("Coefficient", PropertyType.StructOf(ScalableFloat)),
        new PropertyField("PreMultiplyAdditiveValue", PropertyType.StructOf(ScalableFloat)),
        new PropertyField("PostMultiplyAdditiveValue", PropertyType.StructOf(ScalableFloat)),
        new PropertyField("FinalLookupCurve", PropertyType.StructOf(CurveTableRowHandle)),
    ]);

    /// <summary><c>FSetByCallerFloat</c>: a magnitude the applier sets by name or tag.</summary>
    public static StructSchema SetByCallerFloat { get; } = new("SetByCallerFloat",
    [
        new PropertyField("DataName", PropertyType.Name),
        new PropertyField("DataTag", PropertyType.StructOf(EngineStructs.GameplayTag)),
    ]);

    /// <summary><c>FGameplayEffectModifierMagnitude</c>: how a magnitude is computed, and each kind's settings.</summary>
    public static StructSchema ModifierMagnitude { get; } = new("GameplayEffectModifierMagnitude",
    [
        new PropertyField("MagnitudeCalculationType", PropertyType.ByteEnum),
        new PropertyField("ScalableFloatMagnitude", PropertyType.StructOf(ScalableFloat)),
        new PropertyField("AttributeBasedMagnitude", PropertyType.StructOf(AttributeBasedFloat)),
        new PropertyField("CustomMagnitude", PropertyType.StructOf(CustomCalculationBasedFloat)),
        new PropertyField("SetByCallerMagnitude", PropertyType.StructOf(SetByCallerFloat)),
    ]);

    /// <summary><c>FGameplayModEvaluationChannelSettings</c>: the evaluation channel of a modifier.</summary>
    public static StructSchema EvaluationChannelSettings { get; } = new("GameplayModEvaluationChannelSettings",
    [
        new PropertyField("Channel", PropertyType.ByteEnum),
    ]);

    /// <summary>
    /// <c>FGameplayTagRequirements</c>: tags that must be present, tags that must be absent and a tag query. The member
    /// between the absent tags and the query is not known.
    /// </summary>
    public static StructSchema TagRequirements { get; } = new("GameplayTagRequirements",
    [
        new PropertyField("RequireTags", PropertyType.StructOf(EngineStructs.GameplayTagContainer)),
        new PropertyField("IgnoreTags", PropertyType.StructOf(EngineStructs.GameplayTagContainer)),
        null,
        new PropertyField("TagQuery", PropertyType.StructOf(EngineStructs.GameplayTagQuery)),
    ]);

    /// <summary><c>FGameplayModifierInfo</c>: an attribute change the effect makes.</summary>
    public static StructSchema ModifierInfo { get; } = new("GameplayModifierInfo",
    [
        new PropertyField("Attribute", PropertyType.StructOf(ItemAssetSchemas.GameplayAttribute)),
        new PropertyField("ModifierOp", PropertyType.ByteEnum),
        new PropertyField("ModifierMagnitude", PropertyType.StructOf(ModifierMagnitude)),
        new PropertyField("EvaluationChannelSettings", PropertyType.StructOf(EvaluationChannelSettings)),
        new PropertyField("SourceTags", PropertyType.StructOf(TagRequirements)),
        new PropertyField("TargetTags", PropertyType.StructOf(TagRequirements)),
    ]);

    /// <summary><c>FInheritedTagContainer</c>: the resulting tags, and those added and removed over the parent's.</summary>
    public static StructSchema InheritedTagContainer { get; } = new("InheritedTagContainer",
    [
        new PropertyField("CombinedTags", PropertyType.StructOf(EngineStructs.GameplayTagContainer)),
        new PropertyField("Added", PropertyType.StructOf(EngineStructs.GameplayTagContainer)),
        new PropertyField("Removed", PropertyType.StructOf(EngineStructs.GameplayTagContainer)),
    ]);

    /// <summary><c>FGameplayEffectQuery</c>: which active effects match, by tag queries, attribute, source or definition.</summary>
    public static StructSchema EffectQuery { get; } = new("GameplayEffectQuery",
    [
        new PropertyField("CustomMatchDelegate_BP", PropertyType.Delegate),
        new PropertyField("OwningTagQuery", PropertyType.StructOf(EngineStructs.GameplayTagQuery)),
        new PropertyField("EffectTagQuery", PropertyType.StructOf(EngineStructs.GameplayTagQuery)),
        new PropertyField("SourceTagQuery", PropertyType.StructOf(EngineStructs.GameplayTagQuery)),
        new PropertyField("SourceAggregateTagQuery", PropertyType.StructOf(EngineStructs.GameplayTagQuery)),
        new PropertyField("ModifyingAttribute", PropertyType.StructOf(ItemAssetSchemas.GameplayAttribute)),
        new PropertyField("EffectSource", PropertyType.Object),
        new PropertyField("EffectDefinition", PropertyType.Object),
    ]);

    /// <summary>
    /// <c>UGameplayEffect</c> up to its modifiers: duration policy and magnitude, period, whether the first period runs
    /// on application, what happens to the period when the effect stops being inhibited, and the modifiers. The member
    /// between the duration magnitude and the period is not known.
    /// </summary>
    public static StructSchema GameplayEffect { get; } = new("GameplayEffect",
    [
        new PropertyField("DurationPolicy", PropertyType.ByteEnum),
        new PropertyField("DurationMagnitude", PropertyType.StructOf(ModifierMagnitude)),
        null,
        new PropertyField("Period", PropertyType.StructOf(ScalableFloat)),
        new PropertyField("bExecutePeriodicEffectOnApplication", PropertyType.Bool),
        new PropertyField("PeriodicInhibitionPolicy", PropertyType.ByteEnum),
        new PropertyField("Modifiers", PropertyType.ArrayOf(PropertyType.StructOf(ModifierInfo))),
    ]);

    /// <summary>
    /// <c>UConstructableGameplayEffect</c>: five members of its own (matching <c>DamageEffectReader</c>; the fourth holds
    /// tags such as how strong a stun is), followed by <see cref="GameplayEffect"/>.
    /// </summary>
    public static StructSchema ConstructableGameplayEffect { get; } = new(ConstructableGameplayEffectClass,
        [null, null, null, new PropertyField("StatusTags", PropertyType.StructOf(InheritedTagContainer)), null],
        GameplayEffect);

    /// <summary><c>UAssetTagsGameplayEffectComponent</c>.</summary>
    public static StructSchema AssetTagsComponent { get; } = new("AssetTagsGameplayEffectComponent",
    [
        new PropertyField("InheritableAssetTags", PropertyType.StructOf(InheritedTagContainer)),
    ]);

    /// <summary><c>UTargetTagsGameplayEffectComponent</c>.</summary>
    public static StructSchema TargetTagsComponent { get; } = new("TargetTagsGameplayEffectComponent",
    [
        new PropertyField("InheritableGrantedTagsContainer", PropertyType.StructOf(InheritedTagContainer)),
    ]);

    /// <summary><c>UTargetTagRequirementsGameplayEffectComponent</c>.</summary>
    public static StructSchema TargetTagRequirementsComponent { get; } = new("TargetTagRequirementsGameplayEffectComponent",
    [
        new PropertyField("ApplicationTagRequirements", PropertyType.StructOf(TagRequirements)),
        new PropertyField("OngoingTagRequirements", PropertyType.StructOf(TagRequirements)),
        new PropertyField("RemovalTagRequirements", PropertyType.StructOf(TagRequirements)),
    ]);

    /// <summary><c>URemoveOtherGameplayEffectComponent</c>.</summary>
    public static StructSchema RemoveOtherComponent { get; } = new("RemoveOtherGameplayEffectComponent",
    [
        new PropertyField("RemoveGameplayEffectQueries", PropertyType.ArrayOf(PropertyType.StructOf(EffectQuery))),
    ]);

    /// <summary>Script path of <c>UAdditionalEffectsGameplayEffectComponent</c>: the effects the effect applies along with itself.</summary>
    public const string AdditionalEffectsComponentClass = "/Script/GameplayAbilities.AdditionalEffectsGameplayEffectComponent";

    /// <summary><c>UAdditionalEffectsGameplayEffectComponent</c> up to the effects applied when the effect itself is. It is not in <see cref="ByPath"/>, since what follows is not known.</summary>
    public static StructSchema AdditionalEffectsComponent { get; } = new("AdditionalEffectsGameplayEffectComponent",
    [
        new PropertyField("bOnApplicationCopyDataFromOriginalSpec", PropertyType.Bool),
        new PropertyField("OnApplicationGameplayEffects", PropertyType.ArrayOf(PropertyType.StructOf(new StructSchema("ConditionalGameplayEffect",
        [
            new PropertyField("EffectClass", PropertyType.Object),
            new PropertyField("RequiredSourceTags", PropertyType.StructOf(EngineStructs.GameplayTagContainer)),
        ])))),
    ]);

    /// <summary>Script path of the component whose effects are applied along with the effect itself, each with amounts by gameplay tag.</summary>
    public const string TaggedEffectsComponentClass = "/Script/EmbarkAbilitySystem.AdditionalEffectsWithSetByCallerGameplayEffectComponent";

    /// <summary>
    /// The component of <see cref="TaggedEffectsComponentClass"/> up to its effects. The names of its members are not known, and
    /// neither is what its first one is. It is not in <see cref="ByPath"/>, since what follows is not known.
    /// </summary>
    public static StructSchema TaggedEffectsComponent { get; } = new("AdditionalEffectsWithSetByCallerGameplayEffectComponent",
    [
        null,
        new PropertyField("Effects", PropertyType.ArrayOf(PropertyType.StructOf(new StructSchema("AdditionalEffectWithSetByCaller",
        [
            new PropertyField("EffectClass", PropertyType.Object),
            new PropertyField("Amounts", PropertyType.ArrayOf(PropertyType.StructOf(new StructSchema("SetByCallerAmount",
            [
                new PropertyField("Tag", PropertyType.StructOf(EngineStructs.GameplayTag)),
                new PropertyField("Amount", PropertyType.Float),
            ])))),
        ])))),
    ]);

    /// <summary>
    /// The native effect classes script effect classes derive from, by name with prefix. None is known to add a member of its
    /// own to <see cref="GameplayEffect"/>.
    /// </summary>
    public static IReadOnlyDictionary<string, StructSchema> ScriptBases { get; } = new Dictionary<string, StructSchema>(StringComparer.Ordinal)
    {
        ["UPioneerSkillGameplayEffectBase"] = GameplayEffect,
    };

    /// <summary>The classes above by script path.</summary>
    public static IReadOnlyDictionary<string, StructSchema> ByPath { get; } = new Dictionary<string, StructSchema>(StringComparer.Ordinal)
    {
        [GameplayEffectClass] = GameplayEffect,
        [ConstructableGameplayEffectClass] = ConstructableGameplayEffect,
        [AssetTagsComponentClass] = AssetTagsComponent,
        [TargetTagsComponentClass] = TargetTagsComponent,
        [TargetTagRequirementsComponentClass] = TargetTagRequirementsComponent,
        [RemoveOtherComponentClass] = RemoveOtherComponent,
    };
}
