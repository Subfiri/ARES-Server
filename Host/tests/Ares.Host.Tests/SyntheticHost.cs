using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Host.Tests;

/// <summary>
/// Tiny made-up game data and content that Host runs on, for tests that need no real items: the synthetic game data
/// (<see cref="SyntheticGameData"/>) with every item <see cref="ItemTechnicalNames"/> names (stacks of up to 1000), loadout frames of seven
/// branches and the augment structures, and content files written to a folder (so they load as operator overrides) with
/// a two-tier stash, the standard frame, one recycling yield, one trader offer, a workshop with one station and an offer for
/// another, a quest of one goal, a Scrappy of one level, find and food, one quality level, loot settings that spawn and fill nothing, and a cosmetic seed owning the synthetic cosmetic parts. Values are invented.
/// </summary>
internal static class SyntheticHost
{
    private static readonly string[] s_seedOwned = ["DA_OI_Synthetic_Part", "DA_OI_Synthetic_CompanionPart"];

    /// <summary>Asset id of the synthetic stash slot; the tiers, content slot and frame slot follow.</summary>
    private const long StashSlot = 4_000_001;

    internal const long FirstTier = 4_000_002;

    private const long SecondTier = 4_000_003;

    /// <summary>Asset id of the synthetic Bonus stash slot; its two tiers follow.</summary>
    private const long BonusSlot = 4_000_005;

    private const long FirstBonusTier = 4_000_006;

    private const long SecondBonusTier = 4_000_007;

    private const long FrameSlot = 4_000_010;

    /// <summary>Coin price of the synthetic stash upgrade.</summary>
    internal const long UpgradeCoins = 100;

    /// <summary>Coins a skill tree reset costs per point spent.</summary>
    internal const long SkillResetCoins = 50;

    /// <summary>Asset id of the synthetic offer.</summary>
    internal const long OfferId = 5_000_001;

    /// <summary>Asset id of the synthetic offer that installs <see cref="OfferedStation"/>, for ten coins.</summary>
    internal const long StationOfferId = 5_000_002;

    /// <summary>The offer id of a weapon skin the synthetic game data does not have.</summary>
    internal const long SkinOfferId = 5_000_007;

    /// <summary>Asset id of the synthetic workshop's root; its room slot, two-slot room and station slot follow.</summary>
    private const long WorkshopRoot = 4_000_020;

    /// <summary>The station the synthetic workshop starts with.</summary>
    private const long StartingStation = 4_000_024;

    /// <summary>The station the synthetic workshop offers.</summary>
    internal const long OfferedStation = 4_000_025;

    /// <summary>The synthetic Scrappy's only level. He keeps two raids of finds.</summary>
    private const long Scrappy = 4_000_030;

    /// <summary>What he finds in a raid of a minute the player extracted from: five Metal Parts.</summary>
    internal const long ScrappyFindId = 5_000_003;

    /// <summary>The one food he eats: Wires, for two Metal Parts and, as its only extra, a rubber duck.</summary>
    internal const long ScrappyFoodId = 5_000_004;

    /// <summary>The offer id of the recipe a raider crafts during a raid.</summary>
    internal const long FieldRecipeId = 5_000_005;

    /// <summary>The offer id of what salvaging a rubber duck gives.</summary>
    internal const long FieldSalvageId = 5_000_006;

    /// <summary>Asset id of an emote that is not on the default wheel.</summary>
    internal const long ExtraEmote = 8_000_003;

    private const int BranchCount = 7;

    private static readonly Lazy<GameDataSet> s_data = new(BuildData, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Technical names of the currencies of two synthetic Reward Passes, and of the one that becomes theirs.</summary>
    internal static IReadOnlyList<string> PassCurrencies { get; } = ["DA_Item_Synthetic_PassPoints_1", "DA_Item_Synthetic_PassPoints_2", "DA_Item_Synthetic_PassPoints"];

    /// <summary>The synthetic game data.</summary>
    internal static GameDataSet Data => s_data.Value;

    /// <summary>Writes the synthetic content files to <paramref name="directory"/> (created when missing) and loads them.</summary>
    internal static AresContent Content(string directory)
    {
        Directory.CreateDirectory(directory);
        GameDataSet data = Data;
        long[] items = [.. data.Items.All.Select(item => item.AssetId)];
        long coins = data.Names.Coins.AssetId;
        long standard = data.Names.StandardLoadoutFrame.AssetId;
        long[] branches = [.. Branches(standard)];
        const long ContentSlot = 4_000_004;
        Write(directory, AresContent.StashFile, new
        {
            stashSlot = StashSlot,
            firstContainer = FirstTier,
            bonusStashSlot = BonusSlot,
            firstBonusContainer = FirstBonusTier,
            definitions = new[]
            {
                Structure(BonusSlot, new SingleItemSlot([FirstBonusTier, SecondBonusTier], true, FirstBonusTier)),
                Structure(FirstBonusTier, new ItemSlotArray(ContentSlot, 0)) with
                {
                    Upgrade = new ItemUpgradeDescription(SecondBonusTier, new OfferCostPackage([]),
                        new ItemScrapValueOfferCost([Asset(ItemTechnicalNames.MetalParts)], [], 1000), new ItemUpgradeRequirements([], [])),
                },
                Structure(SecondBonusTier, new ItemSlotArray(ContentSlot, 2)),
                Structure(StashSlot, new SingleItemSlot([FirstTier, SecondTier], true, FirstTier)),
                Structure(FirstTier, new ItemSlotArray(ContentSlot, 4)) with
                {
                    Upgrade = new ItemUpgradeDescription(SecondTier, new OfferCostPackage([new OfferCostItem(coins, UpgradeCoins, 1.0)]),
                        new ItemAmountsOfferCost([new ItemAssetAmount(coins, UpgradeCoins)]), new ItemUpgradeRequirements([], [])),
                },
                Structure(SecondTier, new ItemSlotArray(ContentSlot, 6)),
                Structure(ContentSlot, new SingleItemSlot(items, false, 0)),
            },
        });
        Write(directory, AresContent.LoadoutFile, new
        {
            frameSlot = FrameSlot,
            standardFrame = standard,
            branches = new
            {
                backpack = branches[0],
                quickUse = branches[1],
                safePockets = branches[2],
                mainWeapon = branches[3],
                secondaryWeapon = branches[4],
                shield = branches[5],
                melee = branches[6],
            },
            definitions = (ItemDescription[])
            [
                Structure(FrameSlot, new SingleItemSlot([standard, .. data.Menu.Augments.FrameAssetIds.Values], true, standard)),
                .. Frame(standard, items).Select(row => row.Description),
            ],
        });
        Write(directory, AresContent.RecyclingFile, new[]
        {
            new { gameAssetId = Asset(ItemTechnicalNames.RubberDuck), outputs = new[] { new ItemAssetAmount(Asset(ItemTechnicalNames.MetalParts), 2) } },
        });
        Write(directory, AresContent.TraderOffersFile, new[]
        {
            new OfferDescription(OfferId, "NPC", "Metal Parts", "", 6_000_001, 0, true, [],
                new OfferCostPackage([new OfferCostItem(coins, 10, 1.0)]), new ItemAmountsOfferCost([new ItemAssetAmount(coins, 10)]),
                new OfferRewardPackage([new OfferRewardedItem(Asset(ItemTechnicalNames.MetalParts), 1, 1.0, [], "", 0, false)]),
                1, OfferDescription.NoDate, OfferDescription.NoDate, new OfferLimit(0, 0)),
        });
        Write(directory, AresContent.EnvoyOffersFile, new { weeks = Array.Empty<EnvoyWeek>() });
        Write(directory, AresContent.WorkshopFile, new
        {
            root = WorkshopRoot,
            roomSlot = WorkshopRoot + 1,
            room = WorkshopRoot + 2,
            startingStations = new[] { StartingStation },
            currencies = Array.Empty<string>(),
            definitions = new[]
            {
                Structure(WorkshopRoot, new StructuralItemSlots([WorkshopRoot + 1])),
                Structure(WorkshopRoot + 1, new SingleItemSlot([WorkshopRoot + 2], true, WorkshopRoot + 2)),
                Structure(WorkshopRoot + 2, new ItemSlotArray(WorkshopRoot + 3, 2)),
                Structure(WorkshopRoot + 3, new SingleItemSlot([StartingStation, OfferedStation], false, 0)),
                Structure(StartingStation, new NoItemSlots()),
                Structure(OfferedStation, new NoItemSlots()),
            },
        });
        Write(directory, AresContent.WorkshopOffersFile, new[]
        {
            new
            {
                owner = 6_000_002,
                name = "Stations",
                offerType = "Chamber",
                offers = new[]
                {
                    new
                    {
                        offerId = StationOfferId,
                        title = "Station",
                        orderIndex = 1,
                        cost = new[] { new ItemAssetAmount(coins, 10) },
                        rewards = new[] { new ItemAssetAmount(OfferedStation, 1) },
                    },
                },
            },
        });
        // The synthetic game data has no item skins, like a folder extracted before there were any, so this one is not offered.
        Write(directory, AresContent.SkinOffersFile, new[]
        {
            new
            {
                owner = 6_000_003,
                name = "Weapon skins",
                offerType = "Crafting",
                offers = new[]
                {
                    new
                    {
                        offerId = SkinOfferId,
                        title = "Skin",
                        orderIndex = 1,
                        cost = new[] { new ItemAssetAmount(coins, 10) },
                        rewards = new[] { new ItemAssetAmount(4_000_099, 1) },
                    },
                },
            },
        });
        Write(directory, AresContent.RecipeUnlocksFile, Array.Empty<ItemDescription>());
        Write(directory, AresContent.ScrappyFile, new
        {
            storedRounds = 2,
            foodQueue = 3,
            levels = new[]
            {
                new
                {
                    gameAssetId = Scrappy,
                    upgradeCost = Array.Empty<ItemAssetAmount>(),
                    finds = new[] { new { offerId = ScrappyFindId, minutes = 1, extracted = true, items = new[] { new ItemAssetAmount(Asset(ItemTechnicalNames.MetalParts), 5) } } },
                },
            },
            foods = new[]
            {
                new
                {
                    offerId = ScrappyFoodId,
                    title = "Wires",
                    minutes = 1,
                    food = Asset(ItemTechnicalNames.Wires),
                    items = new[] { new ItemAssetAmount(Asset(ItemTechnicalNames.MetalParts), 2) },
                    extras = new[] { new { gameAssetId = Asset(ItemTechnicalNames.RubberDuck), amount = 1, weight = 1 } },
                },
            },
        });
        Write(directory, AresContent.FieldCraftingFile, new
        {
            owner = 6_000_003,
            craftTimeoutSeconds = 10,
            repairMultiplier = 0.5,
            recipes = new[]
            {
                new
                {
                    offerId = FieldRecipeId,
                    title = "Wires",
                    orderIndex = 0,
                    cost = new[] { new ItemAssetAmount(Asset(ItemTechnicalNames.MetalParts), 2) },
                    rewards = new[] { new ItemAssetAmount(Asset(ItemTechnicalNames.Wires), 1) },
                    requiredItems = new[] { new ItemAssetAmount(SyntheticSkills.Strength.AssetId, 1) },
                },
            },
        });
        Write(directory, AresContent.FieldSalvageFile, new
        {
            owner = 6_000_004,
            items = new[] { new { offerId = FieldSalvageId, title = "Rubber duck", gameAssetId = Asset(ItemTechnicalNames.RubberDuck), outputs = new[] { new ItemAssetAmount(Asset(ItemTechnicalNames.MetalParts), 1) } } },
        });
        Write(directory, AresContent.ItemUpgradesFile, Array.Empty<ItemUpgradeRow>());
        Write(directory, AresContent.ItemRepairsFile, Array.Empty<ItemRepairRow>());
        Write(directory, AresContent.QualityLevelsFile, new Dictionary<string, long> { [ItemTechnicalNames.RubberDuck] = 1 });
        Write(directory, AresContent.FreeLoadoutFile, new
        {
            augment = ItemTechnicalNames.RubberDuck,
            shield = ItemTechnicalNames.Wires,
            kits = new[]
            {
                new
                {
                    weapon = ItemTechnicalNames.MetalParts,
                    backpack = new[] { new { item = ItemTechnicalNames.Wires, quantity = 1 } },
                    quickUse = new[] { new { item = ItemTechnicalNames.MetalParts, quantity = 1 } },
                },
            },
        });
        Write(directory, AresContent.LootSpawnFile, new
        {
            chances = new Dictionary<string, double>(),
            areaMultipliers = new Dictionary<string, double>(),
            groupCaps = true,
            maxPerGroup = 2,
            limiters = true,
            limiterDefaults = new { shape = "Sphere", radius = 1000, unlimited = true, limit = 0 },
            spawnerClasses = Array.Empty<string>(),
            spawnerCount = 1,
            looseChances = new Dictionary<string, double>(),
        });
        Write(directory, AresContent.LootContentsFile, new
        {
            excludedDropTags = Array.Empty<string>(),
            tiers = new[] { new { name = "Other", weight = 1 } },
            firstStackTier = (string?)null,
            targetStacks = new[] { new { target = 1, weight = 1 } },
            tablePools = Array.Empty<object>(),
            extraStack = new { chance = 0, entries = Array.Empty<object>() },
            typePools = Array.Empty<object>(),
            profiles = Array.Empty<object>(),
            looseItems = new { tables = Array.Empty<string>(), amount = new { min = 1, max = 1 }, pools = Array.Empty<object>() },
        });
        Write(directory, AresContent.MapConditionsFile, new
        {
            turnMinutes = 60,
            maps = new { TheDam = new { regular = new[] { null, "HarvestSeason" }, optional = new[] { null, "NightRaid" } } },
        });
        Write(directory, AresContent.LootRulesFile, new { rules = Array.Empty<object>() });
        Write(directory, AresContent.ArcLootFile, new
        {
            enabled = true,
            openSeconds = 0.5,
            revealDelaySeconds = 1,
            removeEmptiedSeconds = 30,
            @default = new { guaranteed = new[] { new { item = ItemTechnicalNames.MetalParts } }, extraStacks = new { min = 0, max = 0 }, extra = Array.Empty<object>() },
            arcs = new Dictionary<string, object>(),
        });
        Write(directory, AresContent.BreachItemsFile, new { draws = new { min = 1, max = 1 }, placement = "ground" });
        Directory.CreateDirectory(Path.Combine(directory, AresContent.MapsFolder, GameNames.Maps.Dam));
        Write(directory, AresContent.ArcSpawnersFile(GameNames.Maps.Dam), Array.Empty<object>());
        Write(directory, AresContent.BulletImpactsFile, new
        {
            @default = "verySmall",
            firearms = new Dictionary<string, string>(),
        });
        Write(directory, AresContent.SkillTreeFile, new { pointsPerLevel = 1, firstRoundPoints = 0, tree = SyntheticSkills.Tree });
        TestQuests.Write(directory, TestQuests.Quest(1, [], TestQuests.Goal(10, QuestActionTypes.Ping)));
        TestRewardPasses.Write(directory, ItemTechnicalNames.Coins);
        TestStore.Write(directory, ItemTechnicalNames.Coins);
        TestEvents.Write(directory);
        TestExpeditions.Write(directory);
        TestTrials.Write(directory, Asset(ItemTechnicalNames.MetalParts), enabled: false);
        TestCodex.Write(directory, TestCodex.After(1, 1), TestCodex.Find(2, CodexObjectiveTypes.Extract));
        Write(directory, AresContent.CosmeticSeedFile, new
        {
            owned = s_seedOwned,
            look = new Dictionary<string, string> { ["DA_OI_Synthetic_Slot"] = "DA_OI_Synthetic_Part" },
        });
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.ArcPopulationFile), Path.Combine(directory, AresContent.ArcPopulationFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.ArcDamageFile), Path.Combine(directory, AresContent.ArcDamageFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.VisibilityBlockersFile), Path.Combine(directory, AresContent.VisibilityBlockersFile), overwrite: true);
        Directory.CreateDirectory(Path.Combine(directory, AresContent.ArcsFolder));
        foreach (string file in Arcs.All.Select(AresContent.ArcFile))
        {
            File.Copy(Path.Combine(ShippedContent.Directory, file), Path.Combine(directory, file), overwrite: true);
        }

        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.UnlockItemsFile), Path.Combine(directory, AresContent.UnlockItemsFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.PlayerDamageFile), Path.Combine(directory, AresContent.PlayerDamageFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.DownedFlareFile), Path.Combine(directory, AresContent.DownedFlareFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.CarryingFile), Path.Combine(directory, AresContent.CarryingFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.MinesFile), Path.Combine(directory, AresContent.MinesFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.EmperorBeaconsFile), Path.Combine(directory, AresContent.EmperorBeaconsFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.BullRushFile), Path.Combine(directory, AresContent.BullRushFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.AugmentSkillsFile), Path.Combine(directory, AresContent.AugmentSkillsFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.GrapplingHookFile), Path.Combine(directory, AresContent.GrapplingHookFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.ThrownMissilesFile), Path.Combine(directory, AresContent.ThrownMissilesFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.FlashFreezesFile), Path.Combine(directory, AresContent.FlashFreezesFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.BridgesFile), Path.Combine(directory, AresContent.BridgesFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.OnboardingFile), Path.Combine(directory, AresContent.OnboardingFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.DistantLandingsFile), Path.Combine(directory, AresContent.DistantLandingsFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.ExtractionCapsulesFile), Path.Combine(directory, AresContent.ExtractionCapsulesFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.HiddenBunkerFile), Path.Combine(directory, AresContent.HiddenBunkerFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.LandedExtractorsFile), Path.Combine(directory, AresContent.LandedExtractorsFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.ArcProbesFile), Path.Combine(directory, AresContent.ArcProbesFile), overwrite: true);
        File.Copy(Path.Combine(ShippedContent.Directory, AresContent.ExperienceFile), Path.Combine(directory, AresContent.ExperienceFile), overwrite: true);
        return AresContent.Load(directory);
    }

    /// <summary>A catalogue of the synthetic game data and content, with the content's stash upgrade prices.</summary>
    internal static InventoryCatalog Catalog(string directory) => CatalogOf(Content(directory));

    /// <summary>
    /// A catalogue of the synthetic game data and <paramref name="content"/>, with the content's stash upgrade prices and
    /// <paramref name="skillResetCoins"/> per point of a skill tree reset.
    /// </summary>
    internal static InventoryCatalog CatalogOf(AresContent content, long skillResetCoins = SkillResetCoins) =>
        new(Data, content, StashUpgradePrices.Of(content.Stash), skillResetCoins: skillResetCoins);

    internal static long Asset(string technicalName) => Data.Items.ByTechnicalName[technicalName].AssetId;

    private static GameDataSet BuildData()
    {
        SyntheticGameData data = new SyntheticGameData().WithEmote(ExtraEmote, "DA_Emote_Synthetic_Extra");
        foreach (string name in ItemTechnicalNames.All)
        {
            _ = data.AddItem(name, item => item with { MaxStack = 1000 });
        }

        foreach (string name in PassCurrencies)
        {
            _ = data.AddItem(name, item => item with { Category = ItemCategory.Currency, MaxStack = 1000 });
        }

        return data.With(content =>
        {
            LoadoutFrameDefinition[] frames =
            [
                .. content.LoadoutFrames.Select(frame => frame with { Containers = [.. Branches(frame.AssetId).Select((branch, type) => new LoadoutFrameContainer(type, branch))] }),
            ];
            long[] items = [.. content.UsableItems.Select(item => item.AssetId)];
            long[] augments = [.. content.Augments.Select(augment => augment.AssetId)];
            MenuItem[] structures = [.. content.MenuAugments.Where(row => !content.Augments.Any(augment => augment.TechnicalName == row.TechnicalName))];
            long slot = Named(GameNames.ItemStructures.AugmentSlot);
            long container = Named(GameNames.ItemStructures.AugmentContainer);
            long contentSlot = Named(GameNames.ItemStructures.AugmentContentSlot);
            return content with
            {
                LoadoutFrames = [.. frames],
                MenuAugments =
                [
                    .. content.MenuAugments.Where(row => content.Augments.Any(augment => augment.TechnicalName == row.TechnicalName)),
                    new MenuItem(GameNames.ItemStructures.AugmentSlot, Structure(slot, new SingleItemSlot([container], true, container))),
                    new MenuItem(GameNames.ItemStructures.AugmentContainer, Structure(container, new ItemSlotArray(contentSlot, 1))),
                    new MenuItem(GameNames.ItemStructures.AugmentContentSlot, Structure(contentSlot, new SingleItemSlot(augments, false, 0))),
                    .. content.Augments.SelectMany(augment => Frame(augment.FrameAssetId, items)),
                ],
            };

            long Named(string name) => structures.Single(row => row.TechnicalName == name).Description.GameAssetId;
        }).Build();
    }

    // The branch of each container type of a frame.
    private static IEnumerable<long> Branches(long frame) => Enumerable.Range(0, BranchCount).Select(type => (frame * 10) + type);

    // A frame, its branches, each branch's container and the container's content slot. Each container holds two items,
    // except the safe pockets, weapons and shield, which hold one.
    private static IEnumerable<MenuItem> Frame(long frame, long[] items)
    {
        long[] branches = [.. Branches(frame)];
        yield return new MenuItem($"Synthetic_Frame_{frame}", Structure(frame, new StructuralItemSlots(branches)));
        foreach ((long branch, int type) in branches.Select((branch, type) => (branch, type)))
        {
            long container = branch * 10;
            yield return new MenuItem($"Synthetic_Branch_{branch}", Structure(branch, new SingleItemSlot([container], true, container)));
            yield return new MenuItem($"Synthetic_Container_{container}", Structure(container, new ItemSlotArray(container + 1, type < 2 ? 2 : 1)));
            yield return new MenuItem($"Synthetic_Slot_{container + 1}", Structure(container + 1, new SingleItemSlot(items, false, 0)));
        }
    }

    /// <summary>A structure node, as the content files define them.</summary>
    internal static ItemDescription Structure(long assetId, ItemSlotConfiguration slots) =>
        new(assetId, "InventoryStructure", 1, false, true, [], []) { SlotConfig = slots };

    private static void Write<T>(string directory, string file, T value) =>
        File.WriteAllText(Path.Combine(directory, file), JsonSerializer.Serialize(value, BackendJson.Options));
}
