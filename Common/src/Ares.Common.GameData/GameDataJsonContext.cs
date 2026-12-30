using System.Text.Json.Serialization;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Cosmetics;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Experience;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Skills;
using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>
/// Source-generated JSON metadata of the game data files: camelCase members, every constructor parameter without a
/// default required (one with a default can be left out), nullable annotations enforced, unknown members rejected, nulls
/// written (so a nullable member without a default, which is required, reads back), and members computed from the others
/// (properties without a setter) left out. Table row types are listed here with their own
/// <see cref="JsonSerializableAttribute"/>; their only JSON attributes are the <see cref="JsonIgnoreAttribute"/>s of
/// members that few rows have, which the others leave out, and the names of the kinds of a member that has several
/// (<see cref="FirearmMechanism"/>).
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    IgnoreReadOnlyProperties = true,
    NumberHandling = JsonNumberHandling.Strict,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(GameDataManifest))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(MapWorldObjects))]
[JsonSerializable(typeof(PlacedLevel))]
[JsonSerializable(typeof(LootSocketMesh))]
[JsonSerializable(typeof(LootSocket))]
[JsonSerializable(typeof(LooseItemSocket))]
[JsonSerializable(typeof(PlacedLootContainer))]
[JsonSerializable(typeof(PlayerStart))]
[JsonSerializable(typeof(LadderPlacement))]
[JsonSerializable(typeof(ArchetypeClass))]
[JsonSerializable(typeof(ZiplinePlacement))]
[JsonSerializable(typeof(ActivatableZiplinePlacement))]
[JsonSerializable(typeof(ItemDefinition))]
[JsonSerializable(typeof(ItemValue))]
[JsonSerializable(typeof(ItemDisplayTags))]
[JsonSerializable(typeof(ItemDisplayName))]
[JsonSerializable(typeof(MenuItem))]
[JsonSerializable(typeof(AugmentDefinition))]
[JsonSerializable(typeof(LoadoutFrameDefinition))]
[JsonSerializable(typeof(FirearmDefinition))]
[JsonSerializable(typeof(WeaponModDefinition))]
[JsonSerializable(typeof(SpreadSettings))]
[JsonSerializable(typeof(ShieldDefinition))]
[JsonSerializable(typeof(HealingItemDefinition))]
[JsonSerializable(typeof(GadgetItemDefinition))]
[JsonSerializable(typeof(CameraItemDefinition))]
[JsonSerializable(typeof(JumpMineDefinition))]
[JsonSerializable(typeof(BarricadeDefinition))]
[JsonSerializable(typeof(DeployableZiplineDefinition))]
[JsonSerializable(typeof(DeployableTrapDefinition))]
[JsonSerializable(typeof(ThrowableDefinition))]
[JsonSerializable(typeof(HealthSprayDefinition))]
[JsonSerializable(typeof(FlameSprayDefinition))]
[JsonSerializable(typeof(EmperorBeaconDefinition))]
[JsonSerializable(typeof(MeleeAttackDefinition))]
[JsonSerializable(typeof(PickupBody))]
[JsonSerializable(typeof(CarryableDefinition))]
[JsonSerializable(typeof(CrashedArc))]
[JsonSerializable(typeof(LandedProbe))]
[JsonSerializable(typeof(ProbeLandings))]
[JsonSerializable(typeof(BuriedLoot))]
[JsonSerializable(typeof(PingInfo))]
[JsonSerializable(typeof(ItemPingInfo))]
[JsonSerializable(typeof(DodgeRollSequence))]
[JsonSerializable(typeof(VaultDefinitionSet))]
[JsonSerializable(typeof(HeavyLandingLevel))]
[JsonSerializable(typeof(KnockbackLevel))]
[JsonSerializable(typeof(RamSequence))]
[JsonSerializable(typeof(SnapHookItemDefaults))]
[JsonSerializable(typeof(WeightedCurveKey))]
[JsonSerializable(typeof(InteractionAnimationContainer))]
[JsonSerializable(typeof(TaggedInteractionAnimationContainer))]
[JsonSerializable(typeof(InteractNodeContainer))]
[JsonSerializable(typeof(LootContainerType))]
[JsonSerializable(typeof(LootContainerClass))]
[JsonSerializable(typeof(StaticValueLootTable))]
[JsonSerializable(typeof(SkillLootTable))]
[JsonSerializable(typeof(BreachItemList))]
[JsonSerializable(typeof(PointOfInterest))]
[JsonSerializable(typeof(LootLimiter))]
[JsonSerializable(typeof(DynamicLootSpawner))]
[JsonSerializable(typeof(DynamicLootGroupEntry))]
[JsonSerializable(typeof(DynamicLootValueGroup))]
[JsonSerializable(typeof(DataLayer))]
[JsonSerializable(typeof(MapGameMode))]
[JsonSerializable(typeof(DoorPlacement))]
[JsonSerializable(typeof(ExploitPreventionAreaPlacement))]
[JsonSerializable(typeof(SplinePathPlacement))]
[JsonSerializable(typeof(PlayableAreaPlacement))]
[JsonSerializable(typeof(IndoorVolumePlacement))]
[JsonSerializable(typeof(DistantLandingsPlacement))]
[JsonSerializable(typeof(RaidMap))]
[JsonSerializable(typeof(RoundConfiguration))]
[JsonSerializable(typeof(LightingScenario))]
[JsonSerializable(typeof(RoundLightingGroup))]
[JsonSerializable(typeof(ExtractionPointModel))]
[JsonSerializable(typeof(ExtractionPointPlacement))]
[JsonSerializable(typeof(ExtractionHatch))]
[JsonSerializable(typeof(HatchPlacement))]
[JsonSerializable(typeof(StormPoint))]
[JsonSerializable(typeof(FrigatePose))]
[JsonSerializable(typeof(HiddenBunker))]
[JsonSerializable(typeof(PowerCircuit))]
[JsonSerializable(typeof(PowerGenerator))]
[JsonSerializable(typeof(PowerStation))]
[JsonSerializable(typeof(SignalCircuit))]
[JsonSerializable(typeof(Harvester))]
[JsonSerializable(typeof(ExtractorLandings))]
[JsonSerializable(typeof(BeaconPanels))]
[JsonSerializable(typeof(LaunchTowerBoxes))]
[JsonSerializable(typeof(Husks))]
[JsonSerializable(typeof(SupplyDepots))]
[JsonSerializable(typeof(FlashFreezes))]
[JsonSerializable(typeof(IceBlocker))]
[JsonSerializable(typeof(QuestObject))]
[JsonSerializable(typeof(QuestArea))]
[JsonSerializable(typeof(QuestPhotoTarget))]
[JsonSerializable(typeof(QuestTarget))]
[JsonSerializable(typeof(QuestEnemy))]
[JsonSerializable(typeof(QuestItemGroups))]
[JsonSerializable(typeof(QuestClass))]
[JsonSerializable(typeof(BridgeGroup))]
[JsonSerializable(typeof(MovableLift))]
[JsonSerializable(typeof(BirdFlock))]
[JsonSerializable(typeof(MultiProbeModel))]
[JsonSerializable(typeof(MultiProbePlacement))]
[JsonSerializable(typeof(ZiplineLineDefaults))]
[JsonSerializable(typeof(ArcDamageModel))]
[JsonSerializable(typeof(CosmeticItem))]
[JsonSerializable(typeof(ArcWeaponSet))]
[JsonSerializable(typeof(ArcExplosionSet))]
[JsonSerializable(typeof(ArcFlameSet))]
[JsonSerializable(typeof(ArcLaserSet))]
[JsonSerializable(typeof(ArcRamSet))]
[JsonSerializable(typeof(ArcJumpSet))]
[JsonSerializable(typeof(ArcShrapnelSet))]
[JsonSerializable(typeof(ArcWalker))]
[JsonSerializable(typeof(ArcSpawnNode))]
[JsonSerializable(typeof(EnemyTable))]
[JsonSerializable(typeof(ArcSpawnCost))]
[JsonSerializable(typeof(PlayerHealthDefinition))]
[JsonSerializable(typeof(PlayerDownedDefinition))]
[JsonSerializable(typeof(EmoteTable))]
[JsonSerializable(typeof(DeathAnimationTable))]
[JsonSerializable(typeof(ExperienceAssets))]
[JsonSerializable(typeof(CharacterSkillDefinition))]
public sealed partial class GameDataJsonContext : JsonSerializerContext;
