using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Cosmetics;
using Ares.Structs.Game.Experience;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Common.Testing;

/// <summary>
/// Builds tiny made-up game data for logic tests, never copied from extracted files. The default holds every name of
/// <see cref="GameNames"/> (so that the data resolves) and one map, <see cref="GameNames.Maps.Dam"/>, with one door,
/// ladder, loot socket and placed loot container and one player start; each customization tree root has one slot holding
/// one part; the character has the emotes of <see cref="SyntheticEmotes"/> and the skills of <see cref="SyntheticSkills"/>.
/// Values are invented: a test that depends on one sets it itself, through <see cref="AddItem"/>, <see cref="WithMap"/> or <see cref="With"/>.
/// </summary>
public sealed class SyntheticGameData
{
    /// <summary>Asset id of the first made-up item; the others follow.</summary>
    public const long FirstAssetId = 1_000_001;

    /// <summary>Container type of the made-up loot socket and its loot container class.</summary>
    public const string ContainerTag = "Socket.LootContainer.Synthetic";

    /// <summary>Tag of the made-up loose item socket.</summary>
    public const string LooseItemTag = "Socket.Loot.Synthetic";

    /// <summary>Class path of the made-up loot container class.</summary>
    public const string ContainerClass = "/Game/Synthetic/BP_Container.BP_Container_C";

    /// <summary>The interaction a search of <see cref="ContainerClass"/> counts as.</summary>
    public const string ContainerInteraction = "DA_InteractQuest_SearchContainer";

    /// <summary>The made-up raider's bone tree: a spine up to the head, and each leg down to its foot.</summary>
    public static IReadOnlyList<PlayerBone> RaiderBones { get; } =
    [
        new("root", null), new("pelvis", "root"), new("spine_01", "pelvis"), new("neck_01", "spine_01"), new("head", "neck_01"),
        new("thigh_l", "pelvis"), new("calf_l", "thigh_l"), new("foot_l", "calf_l"), new("thigh_r", "pelvis"), new("calf_r", "thigh_r"),
        new("foot_r", "calf_r"),
    ];

    private const string Cell = "/Game/Synthetic/Cells/Cell_0";

    private static readonly string[] s_items =
    [
        GameNames.Items.Unarmed, GameNames.Items.RaiderTool, GameNames.Items.FerroI, GameNames.Items.HeavyAmmo, GameNames.Items.SnapHook,
        GameNames.Items.LightShield, GameNames.Items.Coins, GameNames.Items.CombatMk1, GameNames.Items.LootingMk1, GameNames.Items.TacticalMk1,
        GameNames.Items.Zipline, GameNames.Items.SkillPoints, GameNames.Items.GrapplingHook,
    ];

    private readonly List<(string Name, Func<ItemDefinition, ItemDefinition> Configure)> _items =
    [
        .. s_items.Select(name => (name, name == GameNames.Items.SkillPoints ? static item => item with { Category = ItemCategory.Currency } : Same<ItemDefinition>())),
    ];

    private Func<MapContent, MapContent> _map = Same<MapContent>();
    private Func<GameDataContent, GameDataContent> _content = Same<GameDataContent>();

    /// <summary>The default made-up data.</summary>
    public static GameDataSet Create() => new SyntheticGameData().Build();

    /// <summary>
    /// Adds an item, or changes one of <see cref="GameNames.Items"/>. Usable indices follow the technical names' order
    /// ignoring case, as in the game; asset ids count from <see cref="FirstAssetId"/> in the order items were added.
    /// </summary>
    /// <param name="technicalName">The item's technical name.</param>
    /// <param name="configure">Changes the made-up item (a misc item of one, weighing 1); its usable index is set afterwards.</param>
    public SyntheticGameData AddItem(string technicalName, Func<ItemDefinition, ItemDefinition>? configure = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(technicalName);
        int existing = _items.FindIndex(item => item.Name == technicalName);
        (string, Func<ItemDefinition, ItemDefinition>) entry = (technicalName, configure ?? Same<ItemDefinition>());
        if (existing >= 0)
        {
            _items[existing] = entry;
        }
        else
        {
            _items.Add(entry);
        }

        return this;
    }

    /// <summary>Changes the map.</summary>
    public SyntheticGameData WithMap(Func<MapContent, MapContent> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        Func<MapContent, MapContent> previous = _map;
        _map = map => configure(previous(map));
        return this;
    }

    /// <summary>Changes the tables, last: anything the other methods do not cover.</summary>
    public SyntheticGameData With(Func<GameDataContent, GameDataContent> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        Func<GameDataContent, GameDataContent> previous = _content;
        _content = content => configure(previous(content));
        return this;
    }

    /// <summary>The tables.</summary>
    public GameDataContent BuildContent()
    {
        ItemDefinition[] made = [.. _items.Select((entry, index) => entry.Configure(Item(entry.Name, FirstAssetId + index)))];
        ImmutableArray<ItemDefinition> items = [.. made.OrderBy(item => item.TechnicalName, StringComparer.OrdinalIgnoreCase).Select((item, index) => item with { UsableIndex = index })];
        Dictionary<string, ItemDefinition> byName = items.ToDictionary(item => item.TechnicalName, StringComparer.Ordinal);

        LoadoutFrameDefinition standard = Frame(GameNames.ItemStructures.StandardLoadoutFrame, 2_000_001);
        AugmentDefinition[] augments =
        [
            .. new[] { GameNames.Items.CombatMk1, GameNames.Items.LootingMk1, GameNames.Items.TacticalMk1 }
                .Select((name, index) => new AugmentDefinition(name, Named(name).AssetId, 2_000_002 + index, 40.0 + (5 * index))),
        ];
        LoadoutFrameDefinition[] frames = [standard, .. augments.Select(augment => Frame(augment.TechnicalName + "_Frame", augment.FrameAssetId))];
        GameDataContent content = new()
        {
            UsableItems = items,
            ItemValues = [.. items.Select(item => new ItemValue(item.AssetId, item.TechnicalName, 10, -1))],
            WorldItemList = [.. items.Select(item => item.ItemClass)],
            Augments = [.. augments.OrderBy(augment => Named(augment.TechnicalName).UsableIndex)],
            LoadoutFrames = [.. frames.OrderBy(frame => frame.TechnicalName, StringComparer.Ordinal)],
            Firearms =
            [
                SyntheticFirearms.Ferro with
                {
                    ItemClass = Named(GameNames.Items.FerroI).ItemClass,
                    BaseReloadSeconds = 3,
                    PartialReload = true,
                    PartialReloadSteps = [new PartialReloadStep(0, 0.4, true, 1), new PartialReloadStep(-0.2, 1.0, false, 1), new PartialReloadStep(0.1, 1.65, false, 1)],
                    ModSlots = [3_000_001, 3_000_002, 3_000_003],
                    Damage = SyntheticFirearms.Ferro.Damage with { Falloff = [] },
                },
            ],
            AmmoTypes = [GameNames.Items.HeavyAmmo],
            Shields = [new ShieldDefinition(Named(GameNames.Items.LightShield).ItemClass, 40, 0.4, 0.2, [ArmorZone.Body, ArmorZone.Head, ArmorZone.Legs], new ShieldChargeUp(2, 0.25, 1), 1, 1)],
            MenuAugments =
            [
                .. augments.Select(augment => Menu(Named(augment.TechnicalName))),
                Structure(GameNames.ItemStructures.AugmentSlot, 3_000_004),
                Structure(GameNames.ItemStructures.AugmentContainer, 3_000_005),
                Structure(GameNames.ItemStructures.AugmentContentSlot, 3_000_006),
            ],
            MenuCurrency = [Menu(Named(GameNames.Items.Coins))],
            MenuGadgets = [Menu(Named(GameNames.Items.SnapHook))],
            MenuShields = [Menu(Named(GameNames.Items.LightShield))],
            MenuWeapons =
            [
                Menu(Named(GameNames.Items.FerroI)), Menu(Named(GameNames.Items.HeavyAmmo)),
                Structure(GameNames.ItemStructures.MuzzleModSlot, 3_000_001),
                Structure(GameNames.ItemStructures.UnderBarrelModSlot, 3_000_002),
                Structure(GameNames.ItemStructures.StockModSlot, 3_000_003),
            ],
            DodgeRolls = [.. Enum.GetValues<DodgeRollKind>().Select(kind => new DodgeRollSequence(300 + (int)kind, 600, 15, 0.1, 30, [0f, 1f], []))],
            VaultDefinitions = [.. MovementAssets.VaultPackages.Select(_ => new VaultDefinitionSet(1.0, [], [], [], 0, []))],
            HeavyLandingLevels = [],
            RecoveryLandingLevels = [],
            GraphStateTags = GraphStateTags(),
            CharacterGraph =
            [
                .. Enum.GetValues<CharacterGraphNode>().Select(CharacterGraphLayout.NodeClass),
                CharacterGraphLayout.TransitionClass,
                .. Enum.GetValues<CharacterGraphClips>().SelectMany(clips => Enumerable.Repeat(CharacterGraphLayout.ClipClass(clips),
                    clips == CharacterGraphClips.DodgeRoll ? Enum.GetValues<DodgeRollKind>().Length : 1)),
                // The run of clips ends with the ram's, which its reactions and the transition into them follow.
                .. Enumerable.Repeat(CharacterGraphLayout.DeathClipClass, RamParameters.Reactions),
                CharacterGraphLayout.TransitionClass,
                .. CharacterGraphLayout.Transitions.Select(transition => transition.ClassName),
            ],
            GameplayTags = NetworkTags(),
            SpreadSettings = new SpreadSettings(SpreadProfile.Default, new SpreadCurves([], [], [], [], [], [], [])),
            SnapHookItem = new SnapHookItemDefaults("/Game/Synthetic/DA_Item_SnapHook", 1800, 60),
            ZiplineDefaults = new ZiplineLineDefaults(500, new Transform(Quaternion.Identity, new Vector3D(0, 0, 225), Vector3D.One), new Vector3D(0, 0, -95), 270),
            PlayerHealth = new PlayerHealthDefinition("/Game/Synthetic/BP_Raider.BP_Raider_C", 100, 175, 1, false,
                [new PlayerBoneModifier("head", 2, true), new PlayerBoneModifier("thigh_l", 0.75, false), new PlayerBoneModifier("thigh_r", 0.75, false)], PlayerHealthDefaults.BoneArmorZones,
                RaiderBones),
            PlayerDowned = new PlayerDownedDefinition("/Game/Synthetic/BP_Raider.BP_Raider_C", 6, false,
                Effect("GE_DBNOBleed", 1, new GameplayEffectModifier("DBNOHealth", GameplayModifierOperation.AddBase, GameplayMagnitudeKind.AttributeBased, -1.75, 0, 0,
                    "DBNOBleedRateHealthPerSecond", GameplayAttributeSource.Source, false)),
                Effect("GE_DBNOBleed_Movement", 1, new GameplayEffectModifier("DBNOHealth", GameplayModifierOperation.AddBase, GameplayMagnitudeKind.AttributeBased, -0.35, 0,
                    0, "DBNOBleedRateHealthPerSecond", GameplayAttributeSource.Source, false)),
                Effect("GE_DBNOStatus", 0),
                Effect("GE_DBNOBleedBlock", 0),
                [], [], [], [], [GameNames.Items.Unarmed]),
            Emotes = SyntheticEmotes.Table,
            Experience = new ExperienceAssets(9_000_001,
            [
                new ExperienceCategoryAsset(GameNames.Experience.DamageArc, 9_000_100),
                new ExperienceCategoryAsset(GameNames.Experience.DamageRaider, 9_000_101),
                new ExperienceCategoryAsset(GameNames.Experience.Explore, 9_000_102),
                new ExperienceCategoryAsset(GameNames.Experience.Extract, 9_000_103),
                new ExperienceCategoryAsset(GameNames.Experience.KillArc, 9_000_104),
                new ExperienceCategoryAsset(GameNames.Experience.KillAssistArc, 9_000_105),
                new ExperienceCategoryAsset(GameNames.Experience.KillAssistRaider, 9_000_106),
                new ExperienceCategoryAsset(GameNames.Experience.KillRaider, 9_000_107),
                new ExperienceCategoryAsset(GameNames.Experience.QuestObjective, 9_000_108),
                new ExperienceCategoryAsset(GameNames.Experience.Scavenge, 9_000_109),
                new ExperienceCategoryAsset(GameNames.Experience.TimeOnSurface, 9_000_110),
            ]),
            CharacterSkills = SyntheticSkills.All,
            SprintBurstCurve = [new WeightedCurveKey(0f, 0f, 0f, 0f, 0f, 0f), new WeightedCurveKey(0.5f, 1f, 0f, 0f, 0f, 0f)],
            LootContainerTypes = [new LootContainerType(ContainerTag, [new ArchetypeClass(ContainerClass, "/Game/Synthetic/BP_Container.Default__BP_Container_C")], [], 2)],
            LootContainerClasses =
            [
                new LootContainerClass(new ArchetypeClass(ContainerClass, "/Game/Synthetic/BP_Container.Default__BP_Container_C"), "/Script/Angelscript.LootContainer",
                    [], new Vector3D(0, 0, 50), new Vector3D(0, 0, 50), null, 0.5, 1.0, 0.4, false, 200, 150, 8, null, null, [ContainerInteraction]),
            ],
            BreachItemLists = [new BreachItemList(GameNames.BreachItemLists.Door, "/Game/Synthetic/" + GameNames.BreachItemLists.Door, [new BreachItem(1, ItemTechnicalNames.MetalParts, 1)])],
            InteractionAnimationContainers =
            [
                new InteractionAnimationContainer(GameNames.InteractionAnimations.DoorBreach, InteractionAlignment.LookAtMatrixComponentUp, true, false, false, 50, false, false),
                new InteractionAnimationContainer(GameNames.InteractionAnimations.Knockout, InteractionAlignment.LookAtAlignment, false, false, false, 50, false, false),
            ],
            TaggedInteractionAnimationContainers = [new TaggedInteractionAnimationContainer([], GameNames.InteractionAnimations.DoorBreach)],
            Cosmetics =
            [
                Cosmetic(7_000_001, GameNames.CosmeticRoots.Character, CosmeticKind.Archetype, [7_000_003]),
                Cosmetic(7_000_002, GameNames.CosmeticRoots.Companion, CosmeticKind.Archetype, [7_000_004]),
                Cosmetic(7_000_003, "DA_OI_Synthetic_Slot", CosmeticKind.Slot, [7_000_005], 7_000_005),
                Cosmetic(7_000_004, "DA_OI_Synthetic_CompanionSlot", CosmeticKind.Slot, [7_000_006], 7_000_006),
                Cosmetic(7_000_005, "DA_OI_Synthetic_Part", CosmeticKind.Part, []),
                Cosmetic(7_000_006, "DA_OI_Synthetic_CompanionPart", CosmeticKind.Part, []),
            ],
            MapConditions = [Condition("NightRaid", 101) with { NoFreeLoadout = true }, Condition("HarvestSeason", -102)],
            RaidMaps = [new RaidMap(GameNames.Maps.Dam, $"/Game/Synthetic/Maps/{GameNames.Maps.Dam}", "GameMode.Location.TheDam", "TheDam", -636184135)],
            Maps = [_map(DefaultMap())],
        };
        return _content(content);

        ItemDefinition Named(string name) => byName[name];
    }

    /// <summary>The checked and indexed data.</summary>
    public GameDataSet Build() => GameDataSet.Create(BuildContent());

    private static Func<T, T> Same<T>() => value => value;

    private static RoundConfiguration Condition(string key, long assetId) =>
        new(key, $"/Game/Synthetic/{key}", $"Online.RoundConfiguration.{key}", assetId, false, new GameplayTagQuery([], []), new GameplayTagQuery([], []), [], []);

    // An infinite effect with a period (0 for none) and the given modifiers, without tags.
    private static GameplayEffectDefinition Effect(string name, double period, params GameplayEffectModifier[] modifiers) =>
        new($"/Game/Synthetic/{name}.{name}_C", GameplayEffectDurationPolicy.Infinite, null, period, false, GameplayPeriodInhibitionPolicy.NeverReset, modifiers, [], [],
            [], [], []);

    // The network tag list: every name of GameNames.NetworkTags, GameNames.BurningTags, GameNames.GrabbedTags and
    // GameNames.FreezingTags and their parents, in network order.
    private static ImmutableArray<string> NetworkTags() =>
        [.. GameplayTagNetwork.Order(new[] { typeof(GameNames.NetworkTags), typeof(GameNames.BurningTags), typeof(GameNames.GrabbedTags), typeof(GameNames.FreezingTags) }
            .SelectMany(names => names.GetFields()).Select(field => (string)field.GetRawConstantValue()!), [])];

    // The graph's tag list: every name of GameNames.GraphTags, those the upper tag word holds after made-up tags that fill
    // the graph tag word (GraphStateFlags groups each tag in its word), and last the tag of the made-up skill that is on or off.
    private static ImmutableArray<string> GraphStateTags()
    {
        string[] upper =
        [
            GameNames.GraphTags.AbilityBlockEquipItemInteract, GameNames.GraphTags.AbilityBlockFirePrimaryInteract, GameNames.GraphTags.AbilityBlockFireSecondaryInteract,
            GameNames.GraphTags.AbilityBlockJumpInteract, GameNames.GraphTags.AbilityBlockReloadInteract, GameNames.GraphTags.StatusImmobilizedInteract,
            GameNames.GraphTags.UiSkillStateActiveSprintBoost, GameNames.GraphTags.UiSkillStateActiveFirearmBash, GameNames.GraphTags.UiSkillStateAvailableFirearmBash,
            GameNames.GraphTags.StatusExhausted,
            .. SyntheticSkills.Whistle.Effect.GrantedTags,
        ];
        string[] lower =
        [
            .. typeof(GameNames.GraphTags).GetFields().Select(field => (string)field.GetRawConstantValue()!).Except(upper).Order(StringComparer.Ordinal),
        ];
        return [.. lower, .. Enumerable.Range(0, MovementAssets.GraphTagWordBits - lower.Length).Select(index => $"Synthetic.Tag{index}"), .. upper];
    }

    private static ItemDefinition Item(string name, long assetId) => new(0, name, $"/Game/Synthetic/{name}", assetId, assetId, [], ItemCategory.Misc, ItemRarity.Common, 1,
        1.0, false, false, false, [], [], [], [], [], $"/Game/Synthetic/BP_{name}.BP_{name}_C", 0.2, 0.2, 0.2, 0.2);

    private static CosmeticItem Cosmetic(long assetId, string name, CosmeticKind kind, long[] children, long? defaultChild = null) =>
        new(assetId, name, kind, [], children, defaultChild, kind is CosmeticKind.Part or CosmeticKind.Skin ? name.Replace("DA_OI_", "", StringComparison.Ordinal).Replace('_', ' ') : null);

    private static LoadoutFrameDefinition Frame(string name, long assetId) => new(name, assetId, [new LoadoutFrameContainer(0, assetId * 10), new LoadoutFrameContainer(1, (assetId * 10) + 1)]);

    private static MenuItem Menu(ItemDefinition item) => new(item.TechnicalName, new ItemDescription(item.AssetId, item.ItemType, item.MaxStack, item.Stackable, item.Unique, [], []));

    private static MenuItem Structure(string name, long assetId) => new(name, new ItemDescription(assetId, "InventoryStructure", 1, false, true, [], []));

    private static MapContent DefaultMap()
    {
        const string Map = GameNames.Maps.Dam;
        return new MapContent
        {
            World = new MapWorldObjects(Map, "PersistentLevel", $"{Map}_C_1", $"/Game/Synthetic/Maps/{Map}.{Map}_C", "WorldDataLayers"),
            GameMode = new MapGameMode("/Game/Synthetic/BP_GameMode.BP_GameMode_C",
                new ArchetypeClass("/Script/Angelscript.SyntheticGameState", "/Script/Angelscript.Default__SyntheticGameState"), "GameMode.Location.Synthetic"),
            StreamingCells = [Cell],
            LootSocketMeshes = [new LootSocketMesh("/Game/Synthetic/SM_Shelf.SM_Shelf", [null])],
            LootSockets = [new LootSocket(Cell, "Shelf_1", "StaticMeshComponent0", "LootSocket_1", ContainerTag, new Vector3D(100, 0, 0), new Rotator(0, 0, 0), Vector3D.One, 0, [], null)],
            LooseItemSockets = [new LooseItemSocket(Cell, "Table_1", "StaticMeshComponent0", "LootSocket_1", LooseItemTag, new Vector3D(150, 0, 80), new Rotator(0, 45, 0), LooseItemOptions.None, null)],
            PlacedLoot = [new PlacedLootContainer(Cell, "Container_1", ContainerClass, new Vector3D(200, 0, 0), new Rotator(0, 90, 0), Vector3D.One, null)],
            PlayerStarts = [new PlayerStart("PlayerStart_1", "PlayerStart", [], "CollisionCapsule", new Vector3D(0, 0, 100), new Rotator(0, 0, 0), [], null)],
            Ladders = [new LadderPlacement(Cell, "Ladder_1", 400, new Vector3D(300, 0, 0), 180)],
            LadderLogic = new ArchetypeClass("/Game/Synthetic/BP_Ladder_Logic.BP_Ladder_Logic_C", "/Game/Synthetic/BP_Ladder_Logic.Default__BP_Ladder_Logic_C"),
            Doors = [new DoorPlacement(Cell, "Door_1")],
            ExtractionModels =
            [
                new ExtractionPointModel(ExtractionPointKind.Elevator, "GameMode.Salvage.ExtractionPoint.Elevator", "/Game/Synthetic/DA_ExtractionPointSettings",
                    new ExtractionSettings(2, 5), new Vector3D(500, 400, 160), new Vector3D(0, 0, 60), new Rotator(0, 0, 0), -1, -1, 5, 0, null, []),
            ],
            ExtractionHatch = new ExtractionHatch("GameMode.Salvage.ExtractionPoint.Hatch", new HatchInteraction(0, 0.5, null),
                [new DoorUnlockItem("/Game/Synthetic/BP_Item_HatchKey.BP_Item_HatchKey_C", 1, true)], new HatchInteraction(0, 2, null)),
        };
    }
}
