using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Ares.Common.Game.Codex;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Projects;
using Ares.Common.Game.Quests;
using Ares.Common.Game.RewardPasses;
using Ares.Common.Game.Store;
using Ares.Common.Game.Trials;
using Ares.Common.GameData;
using Ares.Host.Services.Content;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Platform;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Cosmetics;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Host.Services.Inventory;

/// <summary>The slots of a player's stash and carried containers.</summary>
public sealed record InventoryCapacities(int Stash, int Backpack, int QuickUse, int SafePockets);

/// <summary>
/// The item definitions Host serves and the places owned items take in them: the shared definitions built from the game
/// data and Host's content, with this Host's stash upgrade prices and Nomadic Envoys rotation. Built once at startup and
/// passed to what needs it.
/// </summary>
public sealed partial class InventoryCatalog
{
    private readonly Dictionary<long, string> _technicalNames;
    private readonly HashSet<string> _currencies;
    private readonly Dictionary<string, long> _stations;
    private readonly Dictionary<string, long> _scrappyLevels;
    private readonly Dictionary<long, InventoryPosition?> _branches;
    private readonly Dictionary<long, IReadOnlyList<ItemUpgradeDescription>> _upgrades;
    private readonly Dictionary<long, ItemRepairDescription> _repairs;
    private readonly Dictionary<long, OfferDescription> _offers;
    private readonly Dictionary<long, CosmeticItem> _cosmeticRewards;
    private readonly IReadOnlyDictionary<long, IReadOnlyList<string>> _displayTags;
    private readonly Dictionary<string, string> _itemDisplayNames;
    private readonly IReadOnlyList<OfferDescription> _permanentOffers;
    private readonly HashSet<long> _permanentOfferIds;
    private readonly double _fieldRepairMultiplier;
    private readonly IReadOnlyList<EnvoyWeek> _envoyWeeks;
    private readonly IReadOnlyList<ItemDescription> _servedItems;
    private readonly QuestTexts _questTexts;
    private readonly ProjectTexts _projectTexts;
    private readonly CodexTexts _codexTexts;
    private readonly StoreTexts _storeTexts;
    private readonly TrialTexts _trialTexts;
    private readonly LoadoutBranches _carried;
    private readonly int _walletCapacity;
    private readonly long _largestStashContainerAssetId;
    private readonly long _largestBonusContainerAssetId;
    private readonly HashSet<long> _stashContainers;
    private readonly HashSet<long> _bonusContainers;
    private readonly long[] _expeditionContainers;
    private readonly HashSet<long> _stashAccepts;
    private readonly Lock _servedLock = new();
    private ServedTables? _served;

    /// <summary>Builds the catalogue.</summary>
    /// <param name="data">The game data.</param>
    /// <param name="content">Host's content.</param>
    /// <param name="stashUpgrades">The stash upgrade prices, for the tiers of <paramref name="content"/>.</param>
    /// <param name="envoyRotation">When the Nomadic Envoys' weekly offers change; null for <see cref="EnvoyRotation.Default"/>.</param>
    /// <param name="skillResetCoins">Coins a skill tree reset costs per point spent.</param>
    /// <param name="itemSkins">Optional weapon/item skin catalog loaded from game data; null for empty.</param>
    /// <exception cref="AresContentException">
    /// The content does not fit the game data or the prices, an unlock item or workshop definition is also a game data item, an
    /// offer requires an item that is not served, costs or gives an item players cannot hold, or accepts an item players cannot
    /// hold as payment, an upgrade or repair is of, into or paid with such an item, or a quest gives or asks for one or sends
    /// players to an area the game does not have.
    /// </exception>
    public InventoryCatalog(GameDataSet data, AresContent content, StashUpgradePrices stashUpgrades, EnvoyRotation? envoyRotation = null,
        long skillResetCoins = HostSettings.DefaultSkillResetCoins, LegacyItemSkinCatalog? itemSkins = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(stashUpgrades);
        if (!stashUpgrades.Tiers.SequenceEqual(content.Stash.Tiers.Select(tier => tier.GameAssetId))
            || !stashUpgrades.BonusTiers.SequenceEqual(content.Stash.BonusTiers.Select(tier => tier.GameAssetId)))
        {
            throw new AresContentException("The stash upgrade prices are for other stash tiers than the content's.");
        }

        EnvoyRotation = envoyRotation ?? EnvoyRotation.Default;

        Items = content.ItemDefinitions(data);
        _technicalNames = Items.AssetIds.ToDictionary(pair => pair.Value, pair => pair.Key);
        Workshop = content.Workshop;
        Scrappy = content.Scrappy;
        Outpost = content.Outpost;
        IReadOnlyList<ItemDescription> structures = [.. Workshop.Definitions, .. Scrappy.Definitions];
        _stations = data.Items.All.Where(item => Workshop.IsStation(item.AssetId)).ToDictionary(item => item.TechnicalName, item => item.AssetId, StringComparer.Ordinal);
        _scrappyLevels = data.Items.All.Where(item => Scrappy.Levels.Contains(item.AssetId)).ToDictionary(item => item.TechnicalName, item => item.AssetId, StringComparer.Ordinal);
        _currencies = [.. data.Menu.Currency.AssetIds.Keys, .. Workshop.Currencies, .. content.Feats.Currencies, .. content.RewardPasses.Currencies, .. content.Expeditions.Currencies];
        _walletCapacity = _currencies.Count;
        _carried = content.Loadout.Branches;
        // Branches of the standard frame without a carried place stay empty: the melee branch.
        _branches = content.Loadout.FrameBranches.ToDictionary(branch => branch, InventoryPosition? (_) => null);
        _branches[_carried.Backpack] = new InventoryPosition(InventoryArea.Backpack, 0);
        _branches[_carried.SafePockets] = new InventoryPosition(InventoryArea.SafePockets, 0);
        _branches[_carried.QuickUse] = new InventoryPosition(InventoryArea.QuickUse, 0);
        _branches[_carried.MainWeapon] = new InventoryPosition(InventoryArea.MainWeapon, 0);
        _branches[_carried.SecondaryWeapon] = new InventoryPosition(InventoryArea.SecondaryWeapon, 0);
        _branches[_carried.Shield] = new InventoryPosition(InventoryArea.Shield, 0);
        // The Auxiliary slot branches of augment tiers above 1 map to the Auxiliary loadout area.
        foreach (long extra in Items.AugmentFrames.SelectMany(Items.ExtraBranches).Distinct())
        {
            _branches[extra] = new InventoryPosition(InventoryArea.Auxiliary, 0);
        }
        StashSlotAssetId = content.Stash.SlotAssetId;
        FirstStashContainerAssetId = content.Stash.FirstContainerAssetId;
        _largestStashContainerAssetId = content.Stash.Tiers[^1].GameAssetId;
        BonusStashSlotAssetId = content.Stash.BonusSlotAssetId;
        FirstBonusContainerAssetId = content.Stash.FirstBonusContainerAssetId;
        _largestBonusContainerAssetId = content.Stash.BonusTiers[^1].GameAssetId;
        _stashContainers = [.. content.Stash.Tiers.Select(tier => tier.GameAssetId)];
        _bonusContainers = [.. content.Stash.BonusTiers.Select(tier => tier.GameAssetId)];
        ExpeditionStashSlotAssetId = content.Stash.ExpeditionSlotAssetId ?? 0;
        _expeditionContainers = [.. content.Stash.ExpeditionTiers.Select(tier => tier.GameAssetId)];
        // An item may come to lie in any slot of the stashes.
        _stashAccepts =
        [
            .. content.Stash.Tiers.Concat(content.Stash.BonusTiers).Concat(content.Stash.ExpeditionTiers).Select(tier => ((ItemSlotArray)tier.SlotConfig!).SlotAssetId).Distinct()
                .Select(slot => ByAsset[slot].SlotConfig is SingleItemSlot single ? single.AllowedSlotAssetIds : [])
                .Aggregate((IEnumerable<long> all, IEnumerable<long> more) => all.Intersect(more)),
        ];
        AugmentContentSlotAssetId = data.Names.AugmentContentSlotAssetId;
        long coins = CoinsAssetId = data.Names.Coins.AssetId;
        _upgrades = content.Stash.Tiers.Zip(stashUpgrades.Coins).ToDictionary(pair => pair.First.GameAssetId, IReadOnlyList<ItemUpgradeDescription> (pair) =>
        [
            pair.First.Upgrade! with
            {
                CostPackage = new OfferCostPackage([new OfferCostItem(coins, pair.Second, OwnedItem.FullDurability)]),
                Cost = new ItemAmountsOfferCost([new ItemAssetAmount(coins, pair.Second)]),
            },
        ]);
        foreach ((ItemDescription tier, long value) in content.Stash.BonusTiers.Zip(stashUpgrades.BonusValues))
        {
            _upgrades.Add(tier.GameAssetId,
            [
                tier.Upgrade! with
                {
                    CostPackage = new OfferCostPackage([]),
                    Cost = (ItemScrapValueOfferCost)tier.Upgrade.Cost with { Value = value },
                },
            ]);
        }

        foreach (ItemDescription definition in structures.Where(definition => definition.Upgrade is not null))
        {
            if (!_upgrades.TryAdd(definition.GameAssetId, [definition.Upgrade!]))
            {
                throw new AresContentException($"{AresContent.WorkshopFile} or {AresContent.ScrappyFile} upgrades item {definition.GameAssetId}, which another content file has too.");
            }
        }

        foreach (ItemUpgradeRow row in content.ItemUpgrades.Values)
        {
            if (!Holds(row.GameAssetId) || row.Upgrades.Any(upgrade => !Holds(upgrade.NextItemGameAssetId) || upgrade.Cost.Any(price => !Holds(price.GameAssetId)))
                || !_upgrades.TryAdd(row.GameAssetId,
                [
                    .. row.Upgrades.Select(upgrade => new ItemUpgradeDescription(upgrade.NextItemGameAssetId, CostPackage(upgrade.Cost), new ItemAmountsOfferCost(upgrade.Cost),
                        new ItemUpgradeRequirements(upgrade.Requirements ?? [], []))),
                ]))
            {
                throw new AresContentException($"The upgrade of item {row.GameAssetId} of {AresContent.ItemUpgradesFile} is of, into or paid with an item players cannot hold.");
            }
        }

        _repairs = content.ItemRepairs.Values.ToDictionary(row => row.GameAssetId, row => new ItemRepairDescription(CostPackage(row.Cost), row.Durability));
        if (content.ItemRepairs.Values.FirstOrDefault(row => !Holds(row.GameAssetId) || row.Cost.Any(price => !Holds(price.GameAssetId))) is { } unrepairable)
        {
            throw new AresContentException($"The repair of item {unrepairable.GameAssetId} of {AresContent.ItemRepairsFile} is of or paid with an item players cannot hold.");
        }

        CosmeticRules = new CosmeticRules(data, content);
        ItemSkins = itemSkins ?? LegacyItemSkinCatalog.Empty;
        ItemSkinRules = new ItemSkinRules(ItemSkins);
        _cosmeticRewards = CosmeticRules.Grantable.ToDictionary(item => item.AssetId);
        EmoteRules = new EmoteRules(data.Emotes);
        _displayTags = data.Items.DisplayTags;
        // Game data extracted before it held the item skins has no weapon to put one on, so nothing of them is offered.
        IReadOnlyList<OfferDescription> skinOffers = Items.Skins.All.IsEmpty ? [] : content.SkinOffers;
        // What Scrappy finds, and what a raider crafts and salvages during a raid, are served as offers but never sold.
        _permanentOfferIds =
        [
            .. content.TraderOffers.Concat(content.WorkshopOffers).Concat(content.OutpostOffers).Append(Outpost.MoveIn).Concat(skinOffers).Concat(Scrappy.Offers).Select(offer => offer.OfferId).Where(offer => !Scrappy.IsFind(offer)),
        ];
        _permanentOffers = [.. content.TraderOffers, .. content.WorkshopOffers, .. skinOffers, .. Scrappy.Offers, .. content.FieldCrafting.Recipes, .. content.FieldCrafting.Salvages, .. content.OutpostOffers, Outpost.MoveIn];
        _fieldRepairMultiplier = content.FieldCrafting.RepairMultiplier;
        _envoyWeeks = content.EnvoyWeeks;
        Skills = new SkillCatalog(content.SkillTree(data), data, skillResetCoins);
        IReadOnlyDictionary<long, (long First, int Upgrades)> chains = UpgradeChains.Of(content.ItemUpgrades);
        _servedItems =
        [
            .. Items.All.Select(definition => definition with
            {
                BaseGameAssetId = chains.TryGetValue(definition.GameAssetId, out (long First, int Upgrades) place) ? place.First : definition.BaseGameAssetId,
                QualityLevel = chains.ContainsKey(definition.GameAssetId) ? place.Upgrades : definition.QualityLevel,
                Upgrade = Upgrades(definition.GameAssetId) is [{ } next, ..] ? next : definition.Upgrade,
                Upgrades = content.ItemUpgrades.ContainsKey(definition.GameAssetId) ? Upgrades(definition.GameAssetId) : null,
                Repair = Repair(definition.GameAssetId),
            }),
            .. CosmeticDescriptions.Of(data.Cosmetics),
            .. EmoteDescriptions.Of(data.Emotes),
            .. content.UnlockItems,
            .. content.RecipeUnlocks,
            .. content.RewardPasses.Items,
            .. content.Trials.Enabled ? [content.Trials.UnlockItem] : Array.Empty<ItemDescription>(),
            content.Expeditions.UnlockItem,
            .. structures.Select(definition => definition.Upgrade is { } upgrade ? definition with { Upgrades = [upgrade] } : definition),
            .. Outpost.Definitions,
            .. Skills.Descriptions,
        ];
        HashSet<long> existingItemIds = [.. _servedItems.Select(item => item.GameAssetId)];
        ItemDescription[] skinDescriptions = [.. ItemSkinDescriptions.Of(ItemSkins, existingItemIds)];
        if (skinDescriptions.Length > 0)
        {
            _servedItems = [.. _servedItems, .. skinDescriptions];
        }
        UnlockItems = [.. content.UnlockItems.Select(item => item.GameAssetId)];
        RecipeUnlocks = [.. content.RecipeUnlocks.Select(item => item.GameAssetId)];
        Levels = new LevelTracks(content.Experience.Levels, data.Experience.ItemAssetId, Skills.LevelReward, Outpost, content.Trials);
        Quests = content.Quests;
        _questTexts = content.QuestTexts;
        QuestBook = new QuestBook(Quests);
        Feats = content.Feats;
        FeatBook = new FeatBook(Feats);
        Events = new EventBook(content.Events);
        RewardPasses = content.RewardPasses;
        RewardPassUnlocks = [.. RewardPasses.Items.Select(item => item.GameAssetId)];
        RewardPassBook = new RewardPassBook(RewardPasses, Events, AssetId);
        Projects = content.Projects;
        _projectTexts = content.ProjectTexts;
        ProjectBook = new ProjectBook(Projects, Events);
        long[] projectRewards = [.. Projects.All.SelectMany(project => project.Rewards).SelectMany(package => package.RewardedItems ?? []).Select(reward => reward.GameAssetId)];
        IEnumerable<long> projectTargets = Projects.All.SelectMany(project => project.Goals).Where(goal => goal.GoalType != ProjectGoalTypes.CompleteQuests).SelectMany(goal => goal.TargetIds);
        if (projectRewards
                .Where(asset => asset != Levels.ExperienceItemAssetId && !_cosmeticRewards.ContainsKey(asset) && !IsUnlock(asset) && !IsSkin(asset))
                .Concat(projectTargets).Where(asset => !Holds(asset)).Cast<long?>().FirstOrDefault() is { } unheld)
        {
            throw new AresContentException($"{AresContent.ProjectsFile} gives or asks for item {unheld}, which players cannot hold.");
        }

        Codex = content.Codex;
        _codexTexts = content.CodexTexts;
        CodexBook = new CodexBook(Codex);
        Researches = AmplifiedResearch.Of(Quests, content.WorkshopOffers);
        foreach (QuestDescription quest in AllQuests.Select(quest => quest.Description))
        {
            IEnumerable<long> given = new[] { quest.AcceptRewardPackage, quest.CompleteRewardPackage, quest.OptionalsCompleteRewardPackage }
                .SelectMany(package => package?.RewardedItems ?? []).Select(reward => reward.GameAssetId)
                .Where(asset => asset != Levels.ExperienceItemAssetId && !_cosmeticRewards.ContainsKey(asset) && !IsUnlock(asset));
            IEnumerable<long> wanted = quest.QuestObjectiveNodes.Where(node => node.Action?.Type is QuestActionTypes.Deliver or QuestActionTypes.Obtain)
                .SelectMany(node => node.Action!.Parameters).Where(parameter => parameter.Name == QuestParameters.Item)
                .Select(parameter => long.Parse(parameter.Value, CultureInfo.InvariantCulture));
            if (given.Concat(wanted).Where(asset => !Holds(asset)).Cast<long?>().FirstOrDefault() is { } unknown)
            {
                throw new AresContentException($"Quest {quest.GameAssetId} ({quest.Title}) of {AresContent.QuestsFile}, {AresContent.FeatsFile} or {AresContent.ProjectsFile} gives or asks for item {unknown}, which players cannot hold.");
            }
        }

        CheckAreas([.. AllQuests], data.QuestTargets);
        if (RewardPasses.Passes.SelectMany(pass => pass.Entries).FirstOrDefault(entry =>
                entry.Rewards.SelectMany(reward => reward.All).Any(reward => !Holds(reward.Item) && !_cosmeticRewards.ContainsKey(reward.Item) && !IsUnlock(reward.Item))) is { } ungivable)
        {
            throw new AresContentException($"Entry {ungivable.EntryId} of {AresContent.RewardPassesFile} gives an item players cannot hold.");
        }

        Store = content.Store;
        _storeTexts = content.StoreTexts;
        if (Store.Products.Select(Store.CurrencyOf).Append(Store.Currency).FirstOrDefault(currency => !IsCurrency(currency)) is { } foreign)
        {
            throw new AresContentException($"{AresContent.StoreFile} sells for {foreign}, which is no currency.");
        }

        if (Store.Products.FirstOrDefault(product => (product.Rewards ?? []).SelectMany(reward => reward.All)
                .Any(reward => !Holds(reward.Item) && !_cosmeticRewards.ContainsKey(reward.Item) && !IsUnlock(reward.Item))) is { } unsellable)
        {
            throw new AresContentException($"Product {unsellable.ProductId} ({unsellable.Name}) of {AresContent.StoreFile} gives an item players cannot hold.");
        }

        Trials = content.Trials;
        _trialTexts = content.TrialTexts;
        if (Trials.Rewards.Values.SelectMany(lots => lots).Select(lot => lot.Item).FirstOrDefault(asset => !Holds(asset)) is not 0 and var unstashed)
        {
            throw new AresContentException($"{AresContent.TrialsFile} has a star give item {unstashed}, which players cannot hold.");
        }

        if (Trials.Ranks.FirstOrDefault(rank => (rank.Rewards ?? []).SelectMany(reward => reward.All)
                .Any(reward => !Holds(reward.Item) && !_cosmeticRewards.ContainsKey(reward.Item) && !IsUnlock(reward.Item))) is { } unrewarding)
        {
            throw new AresContentException($"Rank {unrewarding.Id} of {AresContent.TrialsFile} gives an item players cannot hold.");
        }

        if (Trials.Enabled && Trials.Level > Levels.LastPlayerLevel)
        {
            throw new AresContentException($"{AresContent.TrialsFile} opens the Trials at level {Trials.Level}, and the last one is {Levels.LastPlayerLevel}.");
        }

        CheckAreas(Trials.Goals, data.QuestTargets);
        TrialBook = new TrialBook(Trials, _trialTexts);
        Expeditions = content.Expeditions;
        ExpeditionBook = new ExpeditionBook(Expeditions, Projects, Events);
        Blueprints = BlueprintsOf(content);
        CheckExpeditions();
        StoreBook = new StoreBook(Store, _storeTexts, AssetId);
        IReadOnlyList<ItemDescription> descriptions = BackendContent.GameData([], [], _servedItems, Levels, Skills.Tree.Table, Codex.Table, RewardPassBook.Table(0), ProjectBook.Table(0)).ItemDescriptions.ItemDescriptions;
        ILookup<long, ItemDescription> byAsset = descriptions.ToLookup(item => item.GameAssetId);
        foreach ((IEnumerable<long> assets, string file) in new[]
                 {
                     (UnlockItems, AresContent.UnlockItemsFile), (RecipeUnlocks, AresContent.RecipeUnlocksFile),
                     (RewardPasses.Items.Select(item => item.GameAssetId), AresContent.RewardPassesFile),
                     (Trials.Enabled ? [Trials.UnlockItem.GameAssetId] : [], AresContent.TrialsFile), ([Expeditions.UnlockItem.GameAssetId], AresContent.ExpeditionsFile),
                     (Workshop.Definitions.Select(definition => definition.GameAssetId), AresContent.WorkshopFile), (Scrappy.Levels, AresContent.ScrappyFile),
                     (Outpost.Definitions.Select(definition => definition.GameAssetId), AresContent.OutpostFile),
                 })
        {
            if (assets.Any(asset => byAsset[asset].Count() != 1))
            {
                throw new AresContentException($"{file} defines an item the game data or another content file has too.");
            }
        }

        // Skills and skill points are shown as items, but a player owns none: nothing can require them.
        HashSet<long> served = [.. descriptions.Select(item => item.GameAssetId).Except(Skills.Descriptions.Select(item => item.GameAssetId))];
        if (_upgrades.Values.SelectMany(upgrades => upgrades).SelectMany(upgrade => upgrade.Requirements.ItemRequirements)
                .FirstOrDefault(required => !served.Contains(required.GameAssetId)) is { } unserved)
        {
            throw new AresContentException($"An upgrade requires item {unserved.GameAssetId}, which is not served.");
        }

        if (structures.Where(definition => definition.Upgrade is not null)
                .FirstOrDefault(definition => ((ItemAmountsOfferCost)definition.Upgrade!.Cost).ItemAmounts.Any(price => !Holds(price.GameAssetId))) is { } unaffordable)
        {
            throw new AresContentException(
                $"The upgrade of {unaffordable.GameAssetId} of {(Scrappy.Levels.Contains(unaffordable.GameAssetId) ? AresContent.ScrappyFile : AresContent.WorkshopFile)} costs an item players cannot hold.");
        }

        _offers = [];
        HashSet<long> fieldRequirements = [.. Skills.Descriptions.Select(item => item.GameAssetId).Concat(RecipeUnlocks)];
        foreach ((OfferDescription offer, string file) in content.TraderOffers.Select(offer => (offer, AresContent.TraderOffersFile))
                     .Concat(content.WorkshopOffers.Select(offer => (offer, AresContent.WorkshopOffersFile)))
                     .Concat(content.OutpostOffers.Select(offer => (offer, AresContent.OutpostOffersFile)))
                     .Concat(skinOffers.Select(offer => (offer, AresContent.SkinOffersFile)))
                     .Concat(Scrappy.Offers.Select(offer => (offer, AresContent.ScrappyFile)))
                     .Concat(content.FieldCrafting.Recipes.Select(offer => (offer, AresContent.FieldCraftingFile)))
                     .Concat(content.FieldCrafting.Salvages.Select(offer => (offer, AresContent.FieldSalvageFile)))
                     .Concat(content.EnvoyWeeks.SelectMany(week => week.Offers).Select(offer => (offer, AresContent.EnvoyOffersFile))))
        {
            // A raid knows the skills and recipe unlocks of its players, not what else they own.
            if (offer.RequiredItems.Any(required => file == AresContent.FieldCraftingFile
                    ? !fieldRequirements.Contains(required.ItemGameAssetId)
                    : !served.Contains(required.ItemGameAssetId)))
            {
                throw new AresContentException($"Offer {offer.OfferId} of {file} requires an item that is not served.");
            }

            if (offer.Cost is ItemAmountsOfferCost cost && cost.ItemAmounts.Any(price => !Holds(price.GameAssetId) && (!GivesPiece(offer) || !IsUnlock(price.GameAssetId)))
                || offer.RewardPackage.RewardedItems.Any(reward => !Holds(reward.GameAssetId) && !_cosmeticRewards.ContainsKey(reward.GameAssetId)
                    && !Workshop.IsStation(reward.GameAssetId) && !IsUnlock(reward.GameAssetId)
                    && (file != AresContent.OutpostOffersFile || !Outpost.IsPiece(reward.GameAssetId) && reward.GameAssetId != Outpost.RoomCounterAssetId)
                    && (file != AresContent.SkinOffersFile || SkinOf(offer) != reward.GameAssetId)))
            {
                throw new AresContentException($"Offer {offer.OfferId} ({offer.Title}) of {file} costs or gives an item players cannot hold.");
            }

            if (offer.Cost is ItemScrapValueOfferCost scrap && scrap.ItemIds.Any(asset => !Holds(asset)))
            {
                throw new AresContentException($"Offer {offer.OfferId} ({offer.Title}) of {file} accepts an item players cannot hold as payment.");
            }

            CheckRandomRewards(offer, file);
            _offers.Add(offer.OfferId, offer);
        }

        _offers.Add(Outpost.MoveIn.OfferId, Outpost.MoveIn);

        if (Scrappy.Offers.FirstOrDefault(offer => offer.RewardPackage.RewardedItems.Select(reward => reward.GameAssetId).Concat(Scrappy.Extras(offer.OfferId)).Any(asset => !Holds(asset)))
            is { } unstorable)
        {
            throw new AresContentException($"Offer {unstorable.OfferId} ({unstorable.Title}) of {AresContent.ScrappyFile} gives something that cannot go to the stash.");
        }

        if (content.Stash.BonusTiers.SkipLast(1).FirstOrDefault(tier => ((ItemScrapValueOfferCost)tier.Upgrade!.Cost).ItemIds.Any(asset => !Holds(asset))) is { } bonus)
        {
            throw new AresContentException($"The upgrade of Bonus stash tier {bonus.GameAssetId} of {AresContent.StashFile} accepts an item players cannot hold as payment.");
        }

        ItemNames = new ReadOnlyCollection<string>([.. Items.AssetIds.Keys]);
        _itemDisplayNames = Items.AssetIds.Where(item => data.Items.DisplayNames.ContainsKey(item.Value))
            .ToDictionary(item => item.Key, item => data.Items.DisplayNames[item.Value], StringComparer.Ordinal);
    }

    /// <summary>The shared item definitions.</summary>
    public LoadoutDefinitions Items { get; }

    /// <summary>When the Nomadic Envoys' weekly offers change.</summary>
    public EnvoyRotation EnvoyRotation { get; }

    /// <summary>The level groups, and a player's level from their experience.</summary>
    public LevelTracks Levels { get; }

    /// <summary>The skill tree and what it takes to show a player theirs.</summary>
    public SkillCatalog Skills { get; }

    /// <summary>The quests, in serving order.</summary>
    public IReadOnlyList<QuestDefinition> Quests { get; }

    /// <summary>Which of the quests a player has, and how far they are.</summary>
    internal QuestBook QuestBook { get; }

    /// <summary>The feats and the milestones, and when they change.</summary>
    public FeatContent Feats { get; }

    /// <summary>Which feats a player has, and how far they are.</summary>
    internal FeatBook FeatBook { get; }

    /// <summary>Which live events are on.</summary>
    public EventBook Events { get; }

    /// <summary>The Reward Passes.</summary>
    public RewardPassContent RewardPasses { get; }

    /// <summary>What a player has of the Reward Passes.</summary>
    internal RewardPassBook RewardPassBook { get; }

    /// <summary>What the store sells.</summary>
    internal StoreContent Store { get; }

    /// <summary>The store as the client gets it.</summary>
    internal StoreBook StoreBook { get; }

    /// <summary>The Trials.</summary>
    public TrialContent Trials { get; }

    /// <summary>The weeks and tables of the Trials.</summary>
    internal TrialBook TrialBook { get; }

    /// <summary>Whether the player has the level that opens the Trials.</summary>
    internal bool OpensTrials(PlayerInventory inventory) => Trials.Enabled && inventory.Experience >= Levels.ExperienceAt(Trials.Level);

    /// <summary>What to do for a Trial, in English.</summary>
    internal string TrialTitle(Trial trial) => _trialTexts.EnglishDescription(trial.Id);

    /// <summary>The name of a rank of the Trials, in English.</summary>
    internal string RankTitle(TrialRank rank) => _trialTexts.EnglishRank(rank.Id);

    /// <summary>The projects.</summary>
    public ProjectContent Projects { get; }

    /// <summary>Which projects a player began, and how far they are.</summary>
    internal ProjectBook ProjectBook { get; }

    /// <summary>The English title of a project.</summary>
    /// <param name="project">The project.</param>
    public string ProjectTitle(ProjectDefinition project) => _projectTexts.Title(project.Id);

    // Everything the game takes for a quest.
    private IEnumerable<QuestDefinition> AllQuests => Quests.Concat(Feats.All).Concat(Projects.Quests);

    /// <summary>The Codex.</summary>
    public CodexDefinition Codex { get; }

    /// <summary>Which texts of the Codex a player has unlocked.</summary>
    internal CodexBook CodexBook { get; }

    /// <summary>The words Host's definitions use, in the language of a client: those of the quests, the Codex, the projects, the store and the Trials.</summary>
    /// <param name="language">The language, such as <c>pt-BR</c>.</param>
    public LocalizationResponse Localization(string? language) => new(
    [
        .. QuestLocalization(language).Entries,
        .. _codexTexts.Of(language).Select(text => new LocalizationEntry(LocalizationNamespaces.Codex, text.Key, text.English, text.Text)),
        .. _projectTexts.Of(language).Select(text => new LocalizationEntry(LocalizationNamespaces.Projects, text.Key, text.English, text.Text)),
        .. _storeTexts.Of(language).Select(text => new LocalizationEntry(LocalizationNamespaces.Store, text.Key, text.English, text.Text)),
        .. _trialTexts.Of(language).Select(text => new LocalizationEntry(LocalizationNamespaces.Trials, text.Key, text.English, text.Text)),
    ]);

    /// <summary>The amplified researches of the Research Station, in the order it offers them.</summary>
    public IReadOnlyList<AmplifiedResearch> Researches { get; }

    /// <summary>
    /// The words of the quests, feats and quests of projects in the language of a client, in English where there are none in it. The definitions carry the
    /// English text, so it is both the key and the original of each entry.
    /// </summary>
    /// <param name="language">The language, such as <c>pt-BR</c>.</param>
    public LocalizationResponse QuestLocalization(string? language) => new(
        [.. _questTexts.Translations(AllQuests, language).Select(text => new LocalizationEntry(LocalizationNamespaces.Quest, text.Key, text.Key, text.Value))]);

    /// <summary>
    /// The definition tables Host serves at <paramref name="now"/>: every supported item and stash tier with its upgrades and
    /// repair, every cosmetic item, the unlock items and recipe unlocks, the workshop structure, the trader and workshop
    /// offers, the Nomadic Envoys' offers of the current week and the next (<see cref="EnvoyOffers"/>), the level groups
    /// with their tracking items, the skill tree with its skills, the Codex, and the Trials with their seasons as they are dated now.
    /// </summary>
    public GameDataResponse GameData(DateTimeOffset now) => Served(now).Data;

    /// <summary>The hash the client's manifest compares to decide whether its cached <see cref="GameData"/> is current.</summary>
    public string DefinitionHash(DateTimeOffset now) => Served(now).Hash;

    /// <summary>Technical names of the supported items.</summary>
    public IReadOnlyList<string> ItemNames { get; }

    /// <summary>Technical names of the workshop station levels an operator can give.</summary>
    public IReadOnlyList<string> StationNames => [.. _stations.Keys];

    /// <summary>Asset id of the workshop station level <paramref name="technicalName"/>; null when it is not one.</summary>
    public long? StationAssetId(string technicalName) => _stations.TryGetValue(technicalName, out long station) ? station : null;

    /// <summary>Technical name of the workshop station level <paramref name="assetId"/>; null when it is not one.</summary>
    public string? StationName(long assetId) => _stations.FirstOrDefault(station => station.Value == assetId).Key;

    /// <summary>Technical names of Scrappy's levels, which an operator can give him.</summary>
    public IReadOnlyList<string> ScrappyNames => [.. _scrappyLevels.Keys];

    /// <summary>Asset id of Scrappy's level <paramref name="technicalName"/>; null when it is not one.</summary>
    internal long? ScrappyLevel(string technicalName) => _scrappyLevels.TryGetValue(technicalName, out long level) ? level : null;

    /// <summary>
    /// The settings Host gives the client: how much Scrappy stores, how much food can wait for him, what a skill tree reset
    /// costs per point, and what share of a workshop repair one in a raid restores.
    /// </summary>
    public GameSettingsResponse GameSettings => new(
    [
        new GameSetting(GameSettingKeys.ScrappyStoredRounds, Scrappy.StoredRounds.ToString(CultureInfo.InvariantCulture)),
        new GameSetting(GameSettingKeys.ScrappyFoodQueue, Scrappy.FoodQueue.ToString(CultureInfo.InvariantCulture)),
        new GameSetting(GameSettingKeys.SkillRefundCoinCost, Skills.ResetCoins.ToString(CultureInfo.InvariantCulture)),
        new GameSetting(GameSettingKeys.FieldRepairMultiplier, _fieldRepairMultiplier.ToString(CultureInfo.InvariantCulture)),
    ]);

    /// <summary>The display name of supported item <paramref name="technicalName"/>; null when it is not one or has no display name.</summary>
    public string? ItemDisplayName(string technicalName) => _itemDisplayNames.GetValueOrDefault(technicalName);

    /// <summary>Technical names of the supported items whose display name is <paramref name="displayName"/> (ignoring case), ordered.</summary>
    public IReadOnlyList<string> ItemNamesFor(string displayName) =>
    [
        .. _itemDisplayNames.Where(item => string.Equals(item.Value, displayName, StringComparison.OrdinalIgnoreCase)).Select(item => item.Key)
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>
    /// The offers on sale at <paramref name="now"/> with a stock (<see cref="OfferDescription.Limited"/>), in serving order:
    /// the limited trader offers and the current week's Nomadic Envoys offers.
    /// </summary>
    public IReadOnlyList<OfferDescription> LimitedOffers(DateTimeOffset now)
    {
        long seconds = now.ToUnixTimeSeconds();
        return [.. Served(now).Data.OfferDescriptions.OfferDescriptions.Where(offer => offer.Limited.MaxAmount > 0 && OnSale(offer, seconds))];
    }

    /// <summary>
    /// The Nomadic Envoys' offers served at <paramref name="now"/>: the current week's, sold until the window ends, and,
    /// when the rotation has more than one week, the next week's, sold from then on. Each offer's start and end are its
    /// window's. Empty when the content has no Envoy weeks; a week without offers sells nothing.
    /// </summary>
    public IReadOnlyList<OfferDescription> EnvoyOffers(DateTimeOffset now)
    {
        if (_envoyWeeks.Count == 0)
        {
            return [];
        }

        long window = EnvoyRotation.Window(now);
        return [.. Enumerable.Range(0, _envoyWeeks.Count > 1 ? 2 : 1).SelectMany(next => Dated(window + next))];

        IEnumerable<OfferDescription> Dated(long sold) => _envoyWeeks[EnvoyRotation.Week(sold, _envoyWeeks.Count)].Offers.Select(offer => offer with
        {
            StartDate = EnvoyRotation.WindowStart(sold),
            EndDate = EnvoyRotation.WindowStart(sold + 1),
        });
    }

    /// <summary>
    /// Asset ids of the unlock items, in serving order. They sit in no container; each owned one is a top-level item of the
    /// inventory.
    /// </summary>
    internal IReadOnlyList<long> UnlockItems { get; }

    /// <summary>
    /// Asset ids of the recipe unlocks, in serving order. An owned one sits in the inventory like an unlock item, but a player
    /// owns it only after an offer gave it.
    /// </summary>
    internal IReadOnlyList<long> RecipeUnlocks { get; }

    /// <summary>Asset ids of the items of the Reward Passes, which are owned like an unlock item.</summary>
    private HashSet<long> RewardPassUnlocks { get; }

    /// <summary>The workshop structure and its stations.</summary>
    internal WorkshopContent Workshop { get; }

    /// <summary>The Outpost.</summary>
    internal OutpostContent Outpost { get; }

    /// <summary>Whether <paramref name="offer"/> gives a room or furniture of the Outpost.</summary>
    internal bool GivesPiece(OfferDescription offer) => offer.RewardPackage.RewardedItems.Any(reward => Outpost.IsPiece(reward.GameAssetId));

    /// <summary>Scrappy: his levels, what he gathers and what he eats.</summary>
    internal ScrappyContent Scrappy { get; }

    /// <summary>The stash slot, the root holding the owned container tier.</summary>
    internal long StashSlotAssetId { get; }

    /// <summary>The container tier a new stash starts with.</summary>
    internal long FirstStashContainerAssetId { get; }

    /// <summary>The Bonus stash slot, the root holding the owned Bonus container tier.</summary>
    internal long BonusStashSlotAssetId { get; }

    /// <summary>The Bonus container tier every stash starts with.</summary>
    internal long FirstBonusContainerAssetId { get; }

    /// <summary>The coins item.</summary>
    internal long CoinsAssetId { get; }

    /// <summary>The augment container's content slot.</summary>
    internal long AugmentContentSlotAssetId { get; }

    internal IReadOnlyDictionary<long, ItemDescription> ByAsset => Items.ByAsset;

    /// <summary>Technical names of the cosmetic parts and skins an operator can grant.</summary>
    public IReadOnlyList<string> CosmeticNames => CosmeticRules.GrantableNames;

    /// <summary>The display name of grantable cosmetic <paramref name="technicalName"/>; null when it is not one or has no display name.</summary>
    public string? CosmeticDisplayName(string technicalName) =>
        CosmeticRules.Catalog.ByName.GetValueOrDefault(technicalName) is { Kind: CosmeticKind.Part or CosmeticKind.Skin } item ? item.DisplayName : null;

    /// <summary>Technical names of the grantable cosmetics whose display name is <paramref name="displayName"/> (ignoring case), ordered.</summary>
    public IReadOnlyList<string> CosmeticNamesFor(string displayName) =>
    [
        .. CosmeticRules.Grantable.Where(item => string.Equals(item.DisplayName, displayName, StringComparison.OrdinalIgnoreCase)).Select(item => item.TechnicalName),
    ];

    /// <summary>The customization trees of the inventory and the cosmetics a new inventory starts with.</summary>
    internal CosmeticRules CosmeticRules { get; }

    /// <summary>Weapon/item skin catalog (skins, slots, recipes, unlocks).</summary>
    public LegacyItemSkinCatalog ItemSkins { get; }

    /// <summary>Weapon/item skin validation and lookup rules.</summary>
    public ItemSkinRules ItemSkinRules { get; }

    /// <summary>The emotes an operator can give, by technical name.</summary>
    public IReadOnlyList<EmoteDefinition> Emotes => EmoteRules.Grantable;

    /// <summary>The emotes of the inventory and their wheel.</summary>
    internal EmoteRules EmoteRules { get; }

    /// <summary>The slots of a player's stash and carried containers.</summary>
    public InventoryCapacities Capacities(PlayerInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        return new InventoryCapacities(StashCapacity(inventory.Stash), LoadoutCapacity(inventory.Loadout, InventoryArea.Backpack),
            LoadoutCapacity(inventory.Loadout, InventoryArea.QuickUse), LoadoutCapacity(inventory.Loadout, InventoryArea.SafePockets));
    }

    internal int Capacity(PlayerInventory inventory, InventoryArea area) => area switch
    {
        InventoryArea.Stash => StashCapacity(inventory.Stash),
        InventoryArea.Wallet => _walletCapacity,
        // Its items are counted by the slots they stand in.
        InventoryArea.Outpost => int.MaxValue,
        _ => LoadoutCapacity(inventory.Loadout, area),
    };

    /// <summary>Slots of the stash: those of its container tier, its Bonus container tier and its Expedition container; zero for an uninitialized stash.</summary>
    internal int StashCapacity(PlayerStash stash) => checked(BoughtStashCapacity(stash) + ContainerSlots(ExpeditionStashSlotAssetId, stash.ExpeditionContainerAssetId));

    /// <summary>Slots of the stash's two containers that upgrades enlarge, which come before the Expedition container's.</summary>
    internal int BoughtStashCapacity(PlayerStash stash) => checked(MainStashCapacity(stash) + ContainerSlots(BonusStashSlotAssetId, stash.BonusContainerAssetId));

    /// <summary>Slots of the stash with the largest tier of every container.</summary>
    internal int LargestStashCapacity => StashCapacity(new PlayerStash(_largestStashContainerAssetId, [])
    {
        BonusContainerAssetId = _largestBonusContainerAssetId,
        ExpeditionContainerAssetId = ExpeditionContainer(int.MaxValue),
    });

    /// <summary>Slots of the stash's container tier alone, which come before the Bonus container's.</summary>
    internal int MainStashCapacity(PlayerStash stash) => ContainerSlots(StashSlotAssetId, stash.ContainerAssetId);

    /// <summary>Whether the item is a currency, owned in the wallet rather than in a container.</summary>
    internal bool IsCurrency(string name) => _currencies.Contains(name);

    /// <summary>Whether the item <paramref name="assetId"/> is a currency.</summary>
    internal bool IsCurrency(long assetId) => _technicalNames.TryGetValue(assetId, out string? name) && IsCurrency(name);

    /// <summary>Whether <paramref name="assetId"/> is an unlock item, a recipe unlock, one of a Reward Pass, an emote, or a skin unlock, owned once and in no container.</summary>
    internal bool IsUnlock(long assetId) =>
        UnlockItems.Contains(assetId) || RecipeUnlocks.Contains(assetId) || RewardPassUnlocks.Contains(assetId) || EmoteRules.Catalog.Find(assetId) is not null || ItemSkins.Unlocks.Any(u => u.AssetId == assetId);

    /// <summary>Whether <paramref name="assetId"/> is the skin of a weapon, which only comes on one.</summary>
    internal bool IsSkin(long assetId) => Items.Skins.Find(assetId)?.AssetId == assetId;

    internal long FrameAssetId(PlayerLoadoutState loadout) => Items.FrameAssetId(loadout.Augment is { } augment ? AssetId(augment.Type) : null);

    internal int LoadoutCapacity(PlayerLoadoutState loadout, InventoryArea area) => area switch
    {
        InventoryArea.Backpack => CapacityOf(loadout, _carried.Backpack),
        InventoryArea.QuickUse => CapacityOf(loadout, _carried.QuickUse),
        InventoryArea.SafePockets => CapacityOf(loadout, _carried.SafePockets),
        InventoryArea.Auxiliary => Items.ExtraBranches(FrameAssetId(loadout)) is [var branch, ..] ? CapacityOf(loadout, branch) : 0,
        InventoryArea.Augment or InventoryArea.Shield or InventoryArea.MainWeapon or InventoryArea.SecondaryWeapon => 1,
        _ => throw new ArgumentOutOfRangeException(nameof(area)),
    };

    /// <summary>
    /// Whether <paramref name="loadout"/> fits inside the client's fixed container and slot arrays when carried into a raid,
    /// counting the Auxiliary container and each carried weapon or armor item's mod container.
    /// </summary>
    internal bool FitsInRaid(PlayerLoadoutState loadout)
    {
        long frame = FrameAssetId(loadout);
        IReadOnlyList<long> extra = Items.ExtraBranches(frame);
        int containers = 5;
        int slots = 5
            + Items.ContainerSlots(frame, _carried.Backpack)
            + Items.ContainerSlots(frame, _carried.QuickUse)
            + Items.ContainerSlots(frame, _carried.SafePockets)
            + (extra.Count > 0 ? Items.ContainerSlots(frame, extra[0]) : 0);
        IEnumerable<OwnedItem> carried = new[] { loadout.MainWeapon, loadout.SecondaryWeapon, loadout.Shield }
            .OfType<OwnedItem>()
            .Concat(loadout.Backpack.Items)
            .Concat(loadout.QuickUse.Items)
            .Concat(loadout.SafePockets.Items)
            .Concat(loadout.Auxiliary.Items);
        foreach (OwnedItem item in carried)
        {
            long assetId = AssetId(item.Type);
            if (Items.CarriedItems.FirstOrDefault(entry => entry.AssetId == assetId) is not { Category: ItemCategory.Launcher or ItemCategory.Rifle or ItemCategory.Armor })
            {
                continue;
            }

            containers++;
            slots += Items.ModSlots(assetId).Count;
        }

        return ItemContainerState.Fit(containers, slots);
    }

    internal long AssetId(string name) => Items.AssetIds.TryGetValue(name, out long assetId) ? assetId
        : throw new InvalidDataException($"Unknown inventory item technical name: {name}");

    internal string TechnicalName(long assetId) => _technicalNames.TryGetValue(assetId, out string? name) ? name
        : throw new InvalidDataException($"Unsupported inventory item asset: {assetId}");

    /// <summary>
    /// The place an equipment branch holds; null for a branch that stays empty: the melee branch.
    /// </summary>
    internal InventoryPosition? Branch(long assetId) => _branches.GetValueOrDefault(Items.StandardBranch(assetId));

    /// <summary>The upgrades of an item, a stash tier, a workshop room or a station level, the default one first; empty for none.</summary>
    internal IReadOnlyList<ItemUpgradeDescription> Upgrades(long assetId) => _upgrades.GetValueOrDefault(assetId) ?? [];

    /// <summary>What repairing an item costs and restores, or null when it cannot be repaired.</summary>
    internal ItemRepairDescription? Repair(long assetId) => _repairs.GetValueOrDefault(assetId);

    /// <summary>
    /// The offer of an offer id as the content defines it (an Envoy offer without its dates), or null when no offer has it.
    /// </summary>
    internal OfferDescription? Offer(long offerId) => _offers.GetValueOrDefault(offerId);

    /// <summary>
    /// The offer of an offer id as served at <paramref name="now"/> (Unix seconds), or null when it is not on sale then: a
    /// trader or workshop offer, or an Envoy offer of the current week with its window's dates.
    /// </summary>
    internal OfferDescription? OfferOnSale(long offerId, long now) =>
        Offer(offerId) is not { } offer ? null
        : _permanentOfferIds.Contains(offerId) ? offer
        : EnvoyOffers(DateTimeOffset.FromUnixTimeSeconds(now)).FirstOrDefault(dated => dated.OfferId == offerId && OnSale(dated, now));

    /// <summary>The item skins a player can learn from a stencil, in the order of the game data; none without skins in it.</summary>
    public IReadOnlyList<ItemSkin> LearnableSkins =>
        [.. Items.Skins.All.Where(skin => skin.RecipeAssetId is { } stencil && ByAsset.ContainsKey(stencil) && skin.UnlockAssetId is { } unlock && RecipeUnlocks.Contains(unlock))];

    /// <summary>The item skin <paramref name="offer"/> puts on an item, its only reward; null for any other offer.</summary>
    internal long? SkinOf(OfferDescription offer) =>
        offer.RewardPackage.RewardedItems is [{ Amount: 1 } reward] && Items.Skins.Find(reward.GameAssetId) is { } skin ? skin.AssetId : null;

    /// <summary>The cosmetic part or skin an offer reward of <paramref name="assetId"/> grants, or null when the reward is an item.</summary>
    internal CosmeticItem? CosmeticReward(long assetId) => _cosmeticRewards.GetValueOrDefault(assetId);

    /// <summary>
    /// The value of <paramref name="amount"/> of item <paramref name="assetId"/> at <paramref name="durability"/> as a scrap
    /// value payment: the coins its sale gives, times the amount.
    /// </summary>
    internal long ScrapValue(long assetId, double durability, long amount) => checked(ByAsset[assetId].Scrap is { } scrap
        ? scrap.RewardPackage.RewardedItems.Where(reward => IsCurrency(TechnicalName(reward.GameAssetId)))
            .Sum(reward => ItemRewardPackages.SaleUnitPrice(reward.Amount, durability)) * amount
        : 0);

    /// <summary>
    /// Whether a scrap value <paramref name="cost"/> accepts item <paramref name="assetId"/>: it lists the item, or one of the
    /// item's display tags is an accepted tag or lies below one.
    /// </summary>
    internal bool Accepts(ItemScrapValueOfferCost cost, long assetId) => cost.ItemIds.Contains(assetId)
        || _displayTags.TryGetValue(assetId, out IReadOnlyList<string>? tags) && tags.Any(tag => cost.ItemTags.Any(accepted =>
            tag.StartsWith(accepted, StringComparison.Ordinal) && (tag.Length == accepted.Length || tag[accepted.Length] == '.')));

    /// <summary>Whether players can hold item <paramref name="assetId"/>: a supported item with a served definition.</summary>
    internal bool Holds(long assetId) => _technicalNames.ContainsKey(assetId) && Items.ByAsset.ContainsKey(assetId);

    // Every area a goal sends the player to must be one of the game. Game data from before it held the areas can't tell.
    private static void CheckAreas(IReadOnlyList<QuestDefinition> quests, QuestTargets targets)
    {
        if (targets.ById.Count == 0)
        {
            return;
        }

        foreach ((QuestDefinition quest, QuestGoal goal) in quests.SelectMany(quest => quest.Goals.Values, (quest, goal) => (quest, goal)))
        {
            if (goal.Action is { Type: QuestActionTypes.VisitPoi } visit && targets.ById.GetValueOrDefault(visit.Number(QuestParameters.Area))?.Kind != QuestTargetKind.Area)
            {
                throw new AresContentException(
                    $"Quest {quest.Id} ({quest.Description.Title}) of {AresContent.QuestsFile} has goal {goal.Id} to visit area {visit.Number(QuestParameters.Area)}, which the game does not have.");
            }
        }
    }

    // Item amounts as the menus' upgrade and repair confirmations read them.
    private static OfferCostPackage CostPackage(IReadOnlyList<ItemAssetAmount> cost) =>
        new([.. cost.Select(price => new OfferCostItem(price.GameAssetId, price.Amount, OwnedItem.FullDurability))]);

    // Whether an offer is on sale at now (Unix seconds): from its start date, if any, until its end date, if any.
    private static bool OnSale(OfferDescription offer, long now) => (offer.StartDate == OfferDescription.NoDate || now >= offer.StartDate)
        && (offer.EndDate == OfferDescription.NoDate || now < offer.EndDate);

    // The tables served at now, and their hash; they change with the Envoy window, when the weeks of the Trials come round again, when an event is
    // switched and, for one that is on by hand, every day (UTC), so the last ones are kept.
    private ServedTables Served(DateTimeOffset now)
    {
        long seconds = now.ToUnixTimeSeconds();
        long window = _envoyWeeks.Count == 0 ? 0 : EnvoyRotation.Window(now);
        long round = TrialBook.Round(seconds);
        long day = seconds / 86_400;
        lock (_servedLock)
        {
            object switched = Events.Switched;
            if (_served is { } current && current.Window == window && current.Round == round && current.Day == day && current.Switched == switched)
            {
                return current;
            }

            GameDataResponse data = BackendContent.GameData([.. AllQuests.Select(quest => quest.Description)], [.. _permanentOffers, .. EnvoyOffers(now)], _servedItems, Levels, Skills.Tree.Table, Codex.Table, RewardPassBook.Table(seconds),
                ProjectBook.Table(seconds, project => ExpeditionBook.IsHidden(project, seconds)) with { ExpeditionWindows = ExpeditionBook.Windows(seconds) }) with
            {
                Expeditions = ExpeditionBook.Config,
                Trials = TrialBook.Table,
                Ranks = TrialBook.Ranks,
                Seasons = TrialBook.Seasons(round),
            };
            ServedTables served = new(window, round, day, switched, data,
                "ares-host-" + Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(data, BackendJson.Options))));
            _served = served;
            return served;
        }
    }

    /// <summary>
    /// The inventory with the largest stash size in place of one that is none of the content's, as after an operator took out a size they had added:
    /// whoever bought it owned every size before it. The Expedition container is the one of the player's departures. The same inventory when its
    /// sizes are those already.
    /// </summary>
    internal PlayerInventory WithKnownContainers(PlayerInventory inventory)
    {
        PlayerStash stash = inventory.Stash;
        bool known = stash.ContainerAssetId == 0 || _stashContainers.Contains(stash.ContainerAssetId);
        bool knownBonus = stash.BonusContainerAssetId == 0 || _bonusContainers.Contains(stash.BonusContainerAssetId);
        long expedition = ExpeditionContainer(inventory.Expeditions?.Departed ?? 0);
        return known && knownBonus && stash.ExpeditionContainerAssetId == expedition ? inventory : inventory with
        {
            Stash = stash with
            {
                ExpeditionContainerAssetId = expedition,
                ContainerAssetId = known ? stash.ContainerAssetId : _largestStashContainerAssetId,
                BonusContainerAssetId = knownBonus ? stash.BonusContainerAssetId : _largestBonusContainerAssetId,
            },
        };
    }

    /// <summary>Whether the game data has an item of that technical name that players can have.</summary>
    internal bool Knows(string name) => Items.AssetIds.ContainsKey(name);

    /// <summary>Whether <paramref name="offerId"/> is an offer with a stock, whose purchases are counted.</summary>
    internal bool IsLimited(long offerId) => Offer(offerId) is { Limited.MaxAmount: > 0 };

    /// <summary>The most of an item in one stack.</summary>
    internal long StackLimit(string name) => ByAsset[AssetId(name)] is { Stackable: true, MaxAmount: > 1 and var most } ? most : 1;

    /// <summary>Whether the stash takes an item.</summary>
    internal bool StashAccepts(string name) => !IsCurrency(name) && _stashAccepts.Contains(AssetId(name));

    /// <summary>Whether a mod's slot is one of <paramref name="weapon"/> and takes the mod.</summary>
    internal bool TakesMod(OwnedItem weapon, OwnedItem mod)
    {
        IReadOnlyList<long> slots = Items.ModSlots(AssetId(weapon.Type));
        return mod.Slot is not { } slot || slot < slots.Count && (slot < 0 || ByAsset[slots[slot]].SlotConfig is SingleItemSlot single && single.AllowedSlotAssetIds.Contains(AssetId(mod.Type)));
    }

    /// <summary>
    /// Whether an area has the place a known item is in and takes the item there. A place no content ever had, such as a negative slot, is not
    /// looked at here: an inventory with one is refused.
    /// </summary>
    internal bool Takes(PlayerInventory inventory, InventoryArea area, OwnedItem item)
    {
        // A currency is only ever in the wallet: an inventory with one elsewhere is refused.
        if (IsCurrency(item.Type))
        {
            return true;
        }

        long asset = AssetId(item.Type);
        return area switch
        {
            InventoryArea.Stash => _stashAccepts.Contains(asset),
            InventoryArea.Wallet => false,
            InventoryArea.Outpost => inventory.Outpost is { } outpost && OutpostBranch.Displays(Outpost, outpost, item.InstanceId, asset),
            InventoryArea.Augment => Items.SupportsAugment(asset) && ContentSlotTakes(Items.AugmentSlotAssetId, asset),
            _ => !(item.Slot >= LoadoutCapacity(inventory.Loadout, area)) && CarriedBranch(inventory.Loadout, area) is { } branch && ContentSlotTakes(branch, asset),
        };
    }

    // The branch of the carried frame with an area's slots, or null when the frame has none.
    private long? CarriedBranch(PlayerLoadoutState loadout, InventoryArea area)
    {
        long frame = FrameAssetId(loadout);
        return area switch
        {
            InventoryArea.Shield => Items.TryBranch(frame, _carried.Shield),
            InventoryArea.MainWeapon => Items.TryBranch(frame, _carried.MainWeapon),
            InventoryArea.SecondaryWeapon => Items.TryBranch(frame, _carried.SecondaryWeapon),
            InventoryArea.Backpack => Items.TryBranch(frame, _carried.Backpack),
            InventoryArea.QuickUse => Items.TryBranch(frame, _carried.QuickUse),
            InventoryArea.SafePockets => Items.TryBranch(frame, _carried.SafePockets),
            InventoryArea.Auxiliary => Items.ExtraBranches(frame) is [var extra, ..] ? extra : null,
            _ => null,
        };
    }

    // Whether the slots of a branch's container take an item.
    private bool ContentSlotTakes(long branch, long asset) =>
        ByAsset[branch].SlotConfig is SingleItemSlot { DefaultSlotAssetId: var container } && ByAsset[container].SlotConfig is ItemSlotArray slots
        && ByAsset[slots.SlotAssetId].SlotConfig is SingleItemSlot slot && slot.AllowedSlotAssetIds.Contains(asset);

    // Slots of the container tier a stash slot holds, or zero when it holds none.
    private int ContainerSlots(long slotAssetId, long containerAssetId) => containerAssetId == 0 ? 0
        : checked((int)(Container(slotAssetId, containerAssetId) ?? throw new InvalidDataException("Unsupported stash container")).NumberOfSlots);

    // The container a stash slot can hold, or null when the content has no such container for it.
    private ItemSlotArray? Container(long slotAssetId, long containerAssetId) =>
        ((SingleItemSlot)ByAsset[slotAssetId].SlotConfig!).AllowedSlotAssetIds.Contains(containerAssetId)
            ? ByAsset.GetValueOrDefault(containerAssetId)?.SlotConfig as ItemSlotArray : null;

    private int CapacityOf(PlayerLoadoutState loadout, long branch) => Items.ContainerSlots(FrameAssetId(loadout), branch);
}

/// <summary>
/// The definition tables served during one day of an Envoy window and of a round of the Trials, until an event is switched
/// (<see cref="EventBook.Switched"/>), and their hash.
/// </summary>
internal sealed record ServedTables(long Window, long Round, long Day, object Switched, GameDataResponse Data, string Hash);
