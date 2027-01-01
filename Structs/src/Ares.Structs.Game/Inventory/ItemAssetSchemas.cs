using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Inventory;

/// <summary>
/// The item data asset classes: script paths of the classes the item tables read, and the property chains of their
/// native bases and native structs, as cooked unversioned property blocks index them (each class's own members first,
/// then its super class's). The script classes' own chains come from <see cref="Scripts.ScriptTypeSchemas"/> over
/// <see cref="Natives"/>.
/// </summary>
public static class ItemAssetSchemas
{
    /// <summary>Script path of <c>UItemDataAsset</c>.</summary>
    public const string ItemDataAssetClass = "/Script/Angelscript.ItemDataAsset";

    /// <summary>Script path of <c>UAugmentItemDataAsset</c>.</summary>
    public const string AugmentItemDataAssetClass = "/Script/Angelscript.AugmentItemDataAsset";

    /// <summary>Script path of <c>UItemWithQualityRedirectorAsset</c>.</summary>
    public const string ItemWithQualityRedirectorAssetClass = "/Script/Angelscript.ItemWithQualityRedirectorAsset";

    /// <summary>Script path of <c>UWeaponRedirectorAsset</c>.</summary>
    public const string WeaponRedirectorAssetClass = "/Script/Angelscript.WeaponRedirectorAsset";

    /// <summary>Script path of <see cref="UiGameplayItemMetaDataItem"/>.</summary>
    public const string UiGameplayItemMetaDataItemClass = "/Script/Angelscript.UIGameplayItemMetaDataItem";

    /// <summary><c>UDataAsset</c>: its native class.</summary>
    public static StructSchema DataAsset { get; } = new("DataAsset",
    [
        new PropertyField("NativeClass", PropertyType.Object),
    ]);

    /// <summary><c>UOptionalPrimaryDataAsset</c>: an optional primary asset type override.</summary>
    public static StructSchema OptionalPrimaryDataAsset { get; } = new("OptionalPrimaryDataAsset",
    [
        new PropertyField("OverridePrimaryAssetType", PropertyType.StructOf(EngineStructs.PrimaryAssetType)),
    ], DataAsset);

    /// <summary><c>UEmbarkStreamingDataAsset</c>: streaming references and filter.</summary>
    public static StructSchema EmbarkStreamingDataAsset { get; } = new("EmbarkStreamingDataAsset",
    [
        new PropertyField("LoadedAssetPtrs", PropertyType.MapOf(PropertyType.StructOf(EngineStructs.SoftObjectPath), PropertyType.Object)),
        new PropertyField("bEnableSoftReferenceScanning", PropertyType.Bool),
        new PropertyField("StreamingFilter", PropertyType.ByteEnum),
    ], OptionalPrimaryDataAsset);

    /// <summary><c>UItemDataAssetBaseNative</c>: stack size, item class and inventory item type tags.</summary>
    public static StructSchema ItemDataAssetBaseNative { get; } = new("ItemDataAssetBaseNative",
    [
        new PropertyField("MaxStackCount", PropertyType.Int32),
        new PropertyField("ItemClass", PropertyType.StructOf(EngineStructs.SoftClassPath)),
        new PropertyField("InventoryItemTypeTags", PropertyType.StructOf(EngineStructs.GameplayTagContainer)),
        new PropertyField("ResolvedItemClass", PropertyType.Object),
    ], EmbarkStreamingDataAsset);

    /// <summary>
    /// <c>UUIGameplayItemMetaDataItem</c> (script): an item's menu metadata. Only its first members are known; read it
    /// up to the first unknown one.
    /// </summary>
    public static StructSchema UiGameplayItemMetaDataItem { get; } = new("UIGameplayItemMetaDataItem",
    [
        new PropertyField("PersistenceDataAsset", PropertyType.Object),
        new PropertyField("bOverrideAssetId", PropertyType.Bool),
        new PropertyField("OverrideAssetId", PropertyType.Int64),
        new PropertyField("ItemName", PropertyType.Text),
        new PropertyField("Description", PropertyType.Text),
        new PropertyField("QualityLevel", PropertyType.Byte),
        new PropertyField("UpgradeLevel", PropertyType.Byte),
        new PropertyField("DisplayTags", PropertyType.StructOf(EngineStructs.GameplayTagContainer)),
        new PropertyField("TinyIcon", PropertyType.SoftObject),
        new PropertyField("Icon", PropertyType.SoftObject),
    ]);

    /// <summary>
    /// <c>FWeaponStatModifier</c> (native): how a weapon quality level changes a stat, as a property block of three
    /// floats (added, added as a multiple, multiplied).
    /// </summary>
    public static StructSchema WeaponStatModifier { get; } = new("WeaponStatModifier",
    [
        new PropertyField("Add", PropertyType.Float),
        new PropertyField("AddMultiply", PropertyType.Float),
        new PropertyField("Multiply", PropertyType.Float),
    ]);

    /// <summary>
    /// <c>FGameplayAttribute</c> (native): the attribute a gameplay effect changes, as a property block of its name, the
    /// field path of the attribute property and the attribute set class that owns it.
    /// </summary>
    public static StructSchema GameplayAttribute { get; } = new("GameplayAttribute",
    [
        new PropertyField("AttributeName", PropertyType.String),
        new PropertyField("Attribute", PropertyType.FieldPath),
        new PropertyField("AttributeOwner", PropertyType.Object),
    ]);

    /// <summary>Script path of <see cref="ProjectileMovement"/>.</summary>
    public const string ProjectileMovementClass = "/Script/Engine.ProjectileMovementComponent";

    /// <summary><c>ProjectileGravityScale</c>: the member of <see cref="ProjectileMovement"/> that scales the world's gravity.</summary>
    public const string ProjectileGravityScale = "ProjectileGravityScale";

    /// <summary>
    /// <c>UProjectileMovementComponent</c>: a projectile's movement, up to its gravity scale. The members between the first
    /// flag and the gravity scale are unknown.
    /// </summary>
    public static StructSchema ProjectileMovement { get; } = new("ProjectileMovementComponent",
    [
        new PropertyField("InitialSpeed", PropertyType.Float),
        new PropertyField("MaxSpeed", PropertyType.Float),
        new PropertyField("bRotationFollowsVelocity", PropertyType.Bool),
        .. new PropertyField?[16],
        new PropertyField(ProjectileGravityScale, PropertyType.Float),
    ]);

    /// <summary>
    /// <c>FPartDamageEventCallback</c> (native delegate): the listener bound to a part damage event trigger, stored as an
    /// object reference and function name.
    /// </summary>
    public static StructSchema PartDamageEventCallback { get; } = StructSchema.NativeStruct("PartDamageEventCallback", NativeLayout.Delegate);

    /// <summary><c>FSecondOrderDynamicParameters</c>: how a value follows another one like a spring, which the gait of a giant holds for its knees.</summary>
    public static StructSchema SpringParameters { get; } = new("SecondOrderDynamicParameters",
    [
        new PropertyField("Frequency", PropertyType.Float),
        new PropertyField("Damping", PropertyType.Float),
        new PropertyField("Response", PropertyType.Float),
    ]);

    /// <summary>
    /// The native classes and structs the item data asset script classes chain to or hold, by name with prefix (the
    /// natives of <see cref="Scripts.ScriptTypeSchemas"/>).
    /// </summary>
    public static IReadOnlyDictionary<string, StructSchema> Natives { get; } = new Dictionary<string, StructSchema>(StringComparer.Ordinal)
    {
        ["UItemDataAssetBaseNative"] = ItemDataAssetBaseNative,
        ["UOptionalPrimaryDataAsset"] = OptionalPrimaryDataAsset,
        ["UDataAsset"] = DataAsset,
        ["FWeaponStatModifier"] = WeaponStatModifier,
        ["FGameplayAttribute"] = GameplayAttribute,
        ["FPartDamageEventCallback"] = PartDamageEventCallback,
        ["FSecondOrderDynamicParameters"] = SpringParameters,
        ["FBlackboardKeySelector"] = ArcBehaviorStructs.KeySelector,
        ["UBTTask_BlueprintBase"] = ArcBehaviorStructs.Task,
        ["UBTDecorator_UtilityCalculationBase"] = ArcBehaviorStructs.UtilityDecorator,
        [LootContainerBlueprintMembers.ComponentSelectionStruct] = LootContainerBlueprintMembers.ComponentSelection,
        [FrigateMembers.EffectHandleName] = FrigateMembers.EffectHandle,
    };
}
