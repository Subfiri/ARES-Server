using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.World;

/// <summary>
/// Extracted CDO definition for an incendiary fire-spread launcher (<c>APhysicsSpreadEffectWorldItem</c>).
/// Only properties explicitly present in the extracted CDO chain are populated; unset properties remain null.
/// </summary>
/// <param name="ArchetypePath">Full class default object path.</param>
/// <param name="ApplyGameplayEffectTickRate">Seconds between gameplay effect applications (<c>ApplyGameplayEffectTickRate</c>).</param>
/// <param name="GameplayEffect">Gameplay effect class path applied on overlap (<c>GameplayEffect</c>).</param>
/// <param name="EffectAsset">Explosion/effect data asset path (<c>EffectAsset</c>).</param>
/// <param name="SpreadComponentClass">Spread component blueprint class path (<c>SpreadComponentClass</c>).</param>
/// <param name="ObjectTypes">Collision object type queries (<c>ObjectTypes</c>).</param>
/// <param name="IgnoreOverlapWithConstructableId">Constructable ids ignored on overlap (<c>IgnoreOverlapWithConstructableId</c>).</param>
/// <param name="FireEffect">Niagara fire effect asset path (<c>FireEffect</c>).</param>
/// <param name="FireStartSound">Start sound asset path (<c>FireStartSound</c>), or null when cleared.</param>
/// <param name="FireSound">Looping fire sound asset path (<c>FireSound</c>).</param>
/// <param name="Lifetime">Fire lifetime in seconds (<c>Lifetime</c>), when overridden.</param>
/// <param name="MaxParticles">Maximum spawned spread particles (<c>MaxParticles</c>), when overridden.</param>
/// <param name="InstanceRadius">Radius per spread instance in centimetres (<c>InstanceRadius</c>), when overridden.</param>
/// <param name="SpreadSpawnSpeedMin">Minimum spread spawn speed in centimetres per second (<c>SpreadSpawnSpeed.Min</c>), when overridden.</param>
/// <param name="IgnoreParentDamageEffects">Whether parent damage effects are ignored (<c>bIgnoreParentDamageEffects</c>), when overridden.</param>
/// <param name="ItemDataAsset">Associated item data asset path (<c>ItemDataAsset</c>), when set.</param>
public sealed record IncendiaryFireSpreadDefinition(
    string ArchetypePath,
    double ApplyGameplayEffectTickRate,
    string GameplayEffect,
    string EffectAsset,
    string SpreadComponentClass,
    IReadOnlyList<string> ObjectTypes,
    IReadOnlyList<long> IgnoreOverlapWithConstructableId,
    string FireEffect,
    string? FireStartSound,
    string FireSound,
    double? Lifetime = null,
    int? MaxParticles = null,
    double? InstanceRadius = null,
    double? SpreadSpawnSpeedMin = null,
    bool? IgnoreParentDamageEffects = null,
    string? ItemDataAsset = null)
{
    /// <summary>The blueprint class path corresponding to <see cref="ArchetypePath"/> (without <c>Default__</c>).</summary>
    public string ClassPath => ArchetypePath.Replace(".Default__", ".", StringComparison.Ordinal);
}

/// <summary>
/// Extracted CDO definitions for <c>BP_WItem_PhysicsFireSpread_Base</c> and its six child incendiary fire-spread launchers.
/// Values are grounded directly in <c>incendiary-spread-v2.json</c> extracted using the <c>APreloadableEmbarkActor</c>
/// schema chain fix.
/// </summary>
public static class IncendiaryFireSpread
{
    /// <summary>Class whose replication layout incendiary fire-spread launchers use.</summary>
    public const string ActorClass = ClassPaths.PhysicsSpreadEffectWorldItem;

    /// <summary>Base <c>BP_WItem_PhysicsFireSpread_Base</c> CDO.</summary>
    public static IncendiaryFireSpreadDefinition Base { get; } = new(
        ArchetypePath: "/Game/Pioneer/Core/Gameplay/Damage/BP_WItem_PhysicsFireSpread_Base.Default__BP_WItem_PhysicsFireSpread_Base_C",
        ApplyGameplayEffectTickRate: 0.5,
        GameplayEffect: GameNames.BurningEffects.Fire,
        EffectAsset: "/Game/Pioneer/Effects/DataAssets/Explosions/Grenades/DA_FireGrenade.DA_FireGrenade",
        SpreadComponentClass: "/Game/Pioneer/Items/Throwable/DoTGrenade/BP_IncendaryPhysSpread.BP_IncendaryPhysSpread_C",
        ObjectTypes:
        [
            "ObjectTypeQuery2",
            "ObjectTypeQuery1",
            "ObjectTypeQuery8",
            "ObjectTypeQuery7",
            "ObjectTypeQuery3",
            "ObjectTypeQuery9",
            "ObjectTypeQuery4",
        ],
        IgnoreOverlapWithConstructableId:
        [
            -352140120,
            1143392102,
            -504231823,
            299263764,
        ],
        FireEffect: "/Game/Pioneer/Effects/Systems/Items/Fire/NS_FireGrenade_New.NS_FireGrenade_New",
        FireStartSound: "/Game/Pioneer/Audio/Explosions/Explosion_Incendiary_Grenade.Explosion_Incendiary_Grenade",
        FireSound: "/Game/Pioneer/Audio/GamePlayEffects/Fires/Fire_Ground.Fire_Ground");

    /// <summary><c>BP_WItem_IncendiarySpread_Ascended</c> CDO (<c>Lifetime = 4</c>, <c>MaxParticles = 6</c>).</summary>
    public static IncendiaryFireSpreadDefinition IncendiarySpreadAscended { get; } = Base with
    {
        ArchetypePath = "/Game/Pioneer/Items/Shared/Damage/BP_WItem_IncendiarySpread_Ascended.Default__BP_WItem_IncendiarySpread_Ascended_C",
        Lifetime = 4,
        MaxParticles = 6,
    };

    /// <summary><c>BP_WItem_IncendiarySpread</c> CDO (inherits all properties from <see cref="Base"/>).</summary>
    public static IncendiaryFireSpreadDefinition IncendiarySpread { get; } = Base with
    {
        ArchetypePath = "/Game/Pioneer/Items/Shared/Damage/BP_WItem_IncendiarySpread.Default__BP_WItem_IncendiarySpread_C",
    };

    /// <summary>
    /// <c>BP_Peppermint_WItem_IncendiaryPhysicsSpread</c> CDO (<c>InstanceRadius = 150</c>, <c>MaxParticles = 16</c>,
    /// <c>bIgnoreParentDamageEffects = true</c>, <c>ObjectTypes = ["ObjectTypeQuery9"]</c>).
    /// </summary>
    public static IncendiaryFireSpreadDefinition PeppermintIncendiaryPhysicsSpread { get; } = IncendiarySpread with
    {
        ArchetypePath = "/Game/Pioneer/Enemies/Shared/Capabilities/IncendiarySpread/BP_Peppermint_WItem_IncendiaryPhysicsSpread.Default__BP_Peppermint_WItem_IncendiaryPhysicsSpread_C",
        IgnoreParentDamageEffects = true,
        InstanceRadius = 150,
        MaxParticles = 16,
        ObjectTypes = ["ObjectTypeQuery9"],
    };

    /// <summary><c>BP_WItem_Shared_Fireball_IncendiarySpread</c> CDO (<c>Lifetime = 5</c>).</summary>
    public static IncendiaryFireSpreadDefinition SharedFireballIncendiarySpread { get; } = Base with
    {
        ArchetypePath = "/Game/Pioneer/Enemies/Shared/Capabilities/IncendiarySpread/BP_WItem_Shared_Fireball_IncendiarySpread.Default__BP_WItem_Shared_Fireball_IncendiarySpread_C",
        Lifetime = 5,
    };

    /// <summary>
    /// <c>BP_WItem_Tarragon_IncendiarySpread</c> CDO (<c>Lifetime = 6</c>, <c>MaxParticles = 8</c>,
    /// <c>SpreadSpawnSpeed.Min = 400</c>, <c>FireStartSound = null</c>).
    /// </summary>
    public static IncendiaryFireSpreadDefinition TarragonIncendiarySpread { get; } = Base with
    {
        ArchetypePath = "/Game/Pioneer/Enemies/Tarragon/Capabilities/FirePatches/BP_WItem_Tarragon_IncendiarySpread.Default__BP_WItem_Tarragon_IncendiarySpread_C",
        Lifetime = 6,
        MaxParticles = 8,
        SpreadSpawnSpeedMin = 400,
        FireStartSound = null,
    };

    /// <summary>
    /// <c>BP_WItem_Salvage_FireballPart_IncendiarySpread</c> CDO (<c>InstanceRadius = 75</c>, <c>MaxParticles = 3</c>,
    /// custom <c>EffectAsset</c>, <c>SpreadComponentClass</c>, and <c>ItemDataAsset</c>).
    /// </summary>
    public static IncendiaryFireSpreadDefinition SalvageFireballPartIncendiarySpread { get; } = Base with
    {
        ArchetypePath = "/Game/Pioneer/Items/Salvage/FireballPart_01/BP_WItem_Salvage_FireballPart_IncendiarySpread.Default__BP_WItem_Salvage_FireballPart_IncendiarySpread_C",
        EffectAsset = "/Game/Pioneer/Items/Salvage/FireballPart_01/DA_Explosion_FireballPart.DA_Explosion_FireballPart",
        InstanceRadius = 75,
        MaxParticles = 3,
        SpreadComponentClass = "/Game/Pioneer/Items/Salvage/FireballPart_01/BP_Salvage_FireballPart_IncendaryPhysSpread.BP_Salvage_FireballPart_IncendaryPhysSpread_C",
        ItemDataAsset = "/Game/Pioneer/Items/Salvage/FireballPart_01/DA_Item_Salvage_FireballPart.DA_Item_Salvage_FireballPart",
    };

    /// <summary>All extracted child launchers (six total).</summary>
    public static IReadOnlyList<IncendiaryFireSpreadDefinition> Children { get; } =
    [
        IncendiarySpreadAscended,
        IncendiarySpread,
        PeppermintIncendiaryPhysicsSpread,
        SharedFireballIncendiarySpread,
        TarragonIncendiarySpread,
        SalvageFireballPartIncendiarySpread,
    ];

    /// <summary>Looks up a launcher definition by its archetype path or blueprint class path (base or child).</summary>
    /// <param name="path">Full class default object path or blueprint class path, or null.</param>
    /// <returns>The matching definition, or null if unknown.</returns>
    public static IncendiaryFireSpreadDefinition? Of(string? path) =>
        path is null
            ? null
            : Matches(Base, path)
                ? Base
                : Children.FirstOrDefault(child => Matches(child, path));

    private static bool Matches(IncendiaryFireSpreadDefinition definition, string path) =>
        definition.ArchetypePath.Equals(path, StringComparison.Ordinal)
        || definition.ClassPath.Equals(path, StringComparison.Ordinal);
}
