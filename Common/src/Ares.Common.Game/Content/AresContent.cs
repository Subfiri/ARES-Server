using System.Collections.Frozen;
using System.Collections.ObjectModel;
using Ares.Common.Game.Codex;
using Ares.Common.Game.Enemies;
using Ares.Common.Game.Events;
using Ares.Common.Game.Expeditions;
using Ares.Common.Game.Experience;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Loot;
using Ares.Common.Game.Players;
using Ares.Common.Game.Projects;
using Ares.Common.Game.Quests;
using Ares.Common.Game.Raids;
using Ares.Common.Game.RewardPasses;
using Ares.Common.Game.Store;
using Ares.Common.Game.Trials;
using Ares.Common.Game.Skills;
using Ares.Common.GameData;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Game.Content;

/// <summary>
/// ARES content: the backend data the game's menu reads from its backend and the installed game does not hold (the
/// stash and loadout structures, recycling yields, the trader offers, the Nomadic Envoys' weekly offers, the unlock items, item quality levels and the skill tree), and how loot spawns,
/// what it holds, the per-container loot rules, what breaches give, the cosmetics a new account owns and its starting look, where ARCs spawn, how they move, how they take damage, how they perceive players and fire at them, how players take damage, how a downed raider's flare flies, and the size of the bushes
/// and tree canopies that hide players from them. It lives in one folder, the content folder (<c>content-dir</c>, which Host passes to every Raid it starts):
/// ARES ships it as <c>content/</c>, as close to the official game as known; <see cref="ContentLayers"/> puts an operator's changes on top. Every
/// file must be there. Every file is JSON (the backend's wire format where the backend serves it). Host and Raid load it once at startup; it is independent of the game data, against
/// which <see cref="ItemContent"/> and <see cref="ItemDefinitions"/> resolve it. Files that belong to one map are in a folder of that map and are
/// read with its game data (<see cref="ArcSpawners"/>).
/// </summary>
public sealed class AresContent
{
    /// <summary>The stash structure and its upgrade chain.</summary>
    public const string StashFile = "stash.json";

    /// <summary>The loadout structure and its carried places.</summary>
    public const string LoadoutFile = "loadout.json";

    /// <summary>The server-side free loadout configuration.</summary>
    public const string FreeLoadoutFile = "free-loadout.json";

    /// <summary>What recycling each item gives.</summary>
    public const string RecyclingFile = "item-recycling.json";

    /// <summary>The trader offers.</summary>
    public const string TraderOffersFile = "trader-offers.json";

    /// <summary>The Nomadic Envoys' weekly offers.</summary>
    public const string EnvoyOffersFile = "envoy-offers.json";

    /// <summary>The unlock items: account-wide unlocks such as trader tiers.</summary>
    public const string UnlockItemsFile = "unlock-items.json";

    /// <summary>The workshop structure, its stations and their upgrades.</summary>
    public const string WorkshopFile = "workshop.json";

    /// <summary>The workshop's offers: station installations, recipes and the blueprints that unlock recipes.</summary>
    public const string WorkshopOffersFile = "workshop-offers.json";

    /// <summary>The offers that learn a stencil and those that put a learned skin on a weapon.</summary>
    public const string SkinOffersFile = "skin-offers.json";

    /// <summary>The recipe unlocks: account-wide unlocks a player earns, such as a learned blueprint.</summary>
    public const string RecipeUnlocksFile = "recipe-unlocks.json";

    /// <summary>What Scrappy gathers in raids, what he eats and what his upgrades cost.</summary>
    public const string ScrappyFile = "scrappy.json";

    /// <summary>What a raider can craft during a raid, and how crafting and repairs work there.</summary>
    public const string FieldCraftingFile = "field-crafting.json";

    /// <summary>What salvaging each item during a raid gives.</summary>
    public const string FieldSalvageFile = "field-salvage.json";

    /// <summary>What upgrading an item into its next level costs.</summary>
    public const string ItemUpgradesFile = "item-upgrades.json";

    /// <summary>What repairing an item costs.</summary>
    public const string ItemRepairsFile = "item-repairs.json";

    /// <summary>The quality level of item menu descriptions, by technical name.</summary>
    public const string QualityLevelsFile = "item-quality-levels.json";

    /// <summary>How loot containers spawn.</summary>
    public const string LootSpawnFile = "loot-spawn.json";

    /// <summary>What loot containers hold.</summary>
    public const string LootContentsFile = "loot-contents.json";

    /// <summary>Loot rules: spawn chances and contents of chosen containers.</summary>
    public const string LootRulesFile = "loot-rules.json";

    /// <summary>What destroyed ARCs hold, and how players search them.</summary>
    public const string ArcLootFile = "arc-loot.json";

    /// <summary>The items breaches give raiders with the skill for it.</summary>
    public const string BreachItemsFile = "breach-items.json";

    /// <summary>How raids fill their map with ARCs, and how killed ARCs come back.</summary>
    public const string ArcPopulationFile = "arc-population.json";

    /// <summary>The force class of each firearm's bullets.</summary>
    public const string BulletImpactsFile = "bullet-impacts.json";

    /// <summary>How every ARC takes damage beyond what the game data holds.</summary>
    public const string ArcDamageFile = "arc-damage.json";

    /// <summary>The folder of the ARCs' own files (<see cref="ArcFile"/>).</summary>
    public const string ArcsFolder = "arcs";

    /// <summary>The folder that holds a folder for each raid map, named by its world name, with the map's own files (<see cref="ArcSpawnersFile"/>).</summary>
    public const string MapsFolder = "maps";

    /// <summary>How players take damage beyond what the game data holds.</summary>
    public const string PlayerDamageFile = "player-damage.json";

    /// <summary>How a downed raider's flare flies.</summary>
    public const string DownedFlareFile = "downed-flare.json";

    /// <summary>The rules of the objects raiders carry in their hands.</summary>
    public const string CarryingFile = "carrying.json";

    /// <summary>The rules of the mines raiders put down.</summary>
    public const string MinesFile = "mines.json";

    /// <summary>How hard the Bull Rush skill pushes raiders and ARCs.</summary>
    public const string BullRushFile = "bull-rush.json";

    /// <summary>Server-side tunables for augment skills whose values are not exported in game data.</summary>
    public const string AugmentSkillsFile = "augment-skills.json";

    /// <summary>What using the Grappling Hook costs.</summary>
    public const string GrapplingHookFile = "grappling-hook.json";

    /// <summary>What the game's files leave open about the missiles throwables send at ARCs.</summary>
    public const string ThrownMissilesFile = "thrown-missiles.json";

    /// <summary>The big landings of a raid's last minutes, the lights in its sky and the smoke on its horizon.</summary>
    public const string DistantLandingsFile = "distant-landings.json";

    /// <summary>When the capsules of MultiProbe extraction points leave, and what they do to players and ARCs.</summary>
    public const string ExtractionCapsulesFile = "extraction-capsules.json";

    /// <summary>How the ARCs that come for whoever uses an antenna of the Hidden Bunker arrive.</summary>
    public const string HiddenBunkerFile = "hidden-bunker.json";

    /// <summary>How the ARCs arrive that a landed extractor calls, and how long it takes to shut down.</summary>
    public const string LandedExtractorsFile = "landed-extractors.json";

    /// <summary>Whether ARC Probes land, and what a probe does when someone breaches it.</summary>
    public const string ArcProbesFile = "arc-probes.json";

    /// <summary>How the panels with an Emperor Beacon work.</summary>
    public const string EmperorBeaconsFile = "emperor-beacons.json";

    /// <summary>Whether raids on Pendola Pass get flash freezes, and how long before one its shelters open.</summary>
    public const string FlashFreezesFile = "flash-freezes.json";

    /// <summary>What the levers of the bridges that move do.</summary>
    public const string BridgesFile = "bridges.json";

    /// <summary>What a new player's first raid does that the game files do not say.</summary>
    public const string OnboardingFile = "onboarding.json";

    /// <summary>Which map conditions each map offers, and when.</summary>
    public const string MapConditionsFile = "map-conditions.json";

    /// <summary>The size of the map's visibility blockers.</summary>
    public const string VisibilityBlockersFile = "visibility-blockers.json";

    /// <summary>The cosmetic items a new account owns and the look it starts with.</summary>
    public const string CosmeticSeedFile = "cosmetics-seed.json";

    /// <summary>What earns experience in a raid, and the player level curve.</summary>
    public const string ExperienceFile = "experience.json";

    /// <summary>The skill tree, and the skill points a player level gives.</summary>
    public const string SkillTreeFile = "skill-tree.json";

    /// <summary>The quests: who gives them, their goals and rewards, and which quests come before them.</summary>
    public const string QuestsFile = "quests.json";

    /// <summary>The feats and the weekly milestones, and when they change.</summary>
    public const string FeatsFile = "feats.json";

    /// <summary>The Reward Passes and what their levels give.</summary>
    public const string RewardPassesFile = "reward-passes.json";

    /// <summary>The store: what it sells and where that stands.</summary>
    public const string StoreFile = "store.json";

    /// <summary>The titles of the store's sections, by language.</summary>
    public const string StoreTextsFile = "store-texts.json";

    /// <summary>The Trials of every week, the ranks and the seasons.</summary>
    public const string TrialsFile = "trials.json";

    /// <summary>The words of the Trials and ranks, by language.</summary>
    public const string TrialTextsFile = "trial-texts.json";

    /// <summary>The Outpost: its rooms, their slots, the furniture and how a player moves in.</summary>
    public const string OutpostFile = "outpost.json";

    /// <summary>What the Outpost sells: rooms, furniture and its designs.</summary>
    public const string OutpostOffersFile = "outpost-offers.json";

    /// <summary>The projects: their steps, quests and rewards.</summary>
    public const string ProjectsFile = "projects.json";

    /// <summary>The Expeditions: when they depart, and what a departure gives and takes.</summary>
    public const string ExpeditionsFile = "expeditions.json";

    /// <summary>The live events: when each is on, and which Reward Passes and projects belong to it.</summary>
    public const string EventsFile = "events.json";

    /// <summary>The words of the projects, by language.</summary>
    public const string ProjectTextsFile = "project-texts.json";

    /// <summary>The words of the quests and feats, by language.</summary>
    public const string QuestTextsFile = "quest-texts.json";

    /// <summary>The Codex: its entries, and what unlocks their texts.</summary>
    public const string CodexFile = "codex.json";

    /// <summary>The words of the Codex, by language.</summary>
    public const string CodexTextsFile = "codex-texts.json";

    private readonly LootSpawnDocument _lootSpawn;
    private readonly LootContentsDocument _lootContents;
    private readonly LootRulesDocument _lootRules;
    private readonly ArcLootDocument _arcLoot;
    private readonly VisibilityBlockersDocument _visibilityBlockers;
    private readonly CosmeticSeedDocument _cosmeticSeed;
    private readonly SkillTreeDocument _skillTree;

    private AresContent(string directory)
    {
        Directory = directory;
        StashDocument stash = Read<StashDocument>(StashFile);
        LoadoutDocument loadout = Read<LoadoutDocument>(LoadoutFile);
        IReadOnlyList<RecyclingRow> recycling = Read<IReadOnlyList<RecyclingRow>>(RecyclingFile);
        TraderOffers = Read<IReadOnlyList<OfferDescription>>(TraderOffersFile);
        EnvoyWeeks = Read<EnvoyOffersDocument>(EnvoyOffersFile).Weeks;
        UnlockItems = Read<IReadOnlyList<ItemDescription>>(UnlockItemsFile);
        WorkshopDocument workshop = Read<WorkshopDocument>(WorkshopFile);
        WorkshopOffers = [.. Read<IReadOnlyList<WorkshopOfferGroup>>(WorkshopOffersFile).SelectMany(group => group.Descriptions())];
        OutpostOffers = [.. Read<IReadOnlyList<WorkshopOfferGroup>>(OutpostOffersFile).SelectMany(group => group.Descriptions())];
        SkinOffers = [.. Read<IReadOnlyList<WorkshopOfferGroup>>(SkinOffersFile).SelectMany(group => group.Descriptions())];
        RecipeUnlocks = Read<IReadOnlyList<ItemDescription>>(RecipeUnlocksFile);
        Scrappy = new ScrappyContent(Read<ScrappyDocument>(ScrappyFile), problem => Invalid(ScrappyFile, problem));
        FieldCrafting = new FieldCraftingContent(Read<FieldCraftingDocument>(FieldCraftingFile), Read<FieldSalvageDocument>(FieldSalvageFile), Invalid);
        IReadOnlyList<ItemUpgradeRow> itemUpgrades = Read<IReadOnlyList<ItemUpgradeRow>>(ItemUpgradesFile);
        IReadOnlyList<ItemRepairRow> itemRepairs = Read<IReadOnlyList<ItemRepairRow>>(ItemRepairsFile);
        QualityLevels = Read<IReadOnlyDictionary<string, long>>(QualityLevelsFile);
        _lootSpawn = Read<LootSpawnDocument>(LootSpawnFile);
        _lootContents = Read<LootContentsDocument>(LootContentsFile);
        _lootRules = Read<LootRulesDocument>(LootRulesFile);
        _arcLoot = Read<ArcLootDocument>(ArcLootFile);
        _visibilityBlockers = Read<VisibilityBlockersDocument>(VisibilityBlockersFile);
        _cosmeticSeed = Read<CosmeticSeedDocument>(CosmeticSeedFile);
        _skillTree = Read<SkillTreeDocument>(SkillTreeFile);
        QuestTexts = new QuestTexts(Read<IReadOnlyDictionary<string, IReadOnlyDictionary<int, QuestText?>?>>(QuestTextsFile), problem => Invalid(QuestTextsFile, problem));
        Quests = QuestContent.Resolve(Read<IReadOnlyList<QuestDescription?>>(QuestsFile), QuestTexts, problem => Invalid(QuestsFile, problem));
        Feats = new FeatContent(Read<FeatsDocument>(FeatsFile), QuestTexts, Quests, problem => Invalid(FeatsFile, problem));
        RewardPasses = new RewardPassContent(Read<RewardPassesDocument>(RewardPassesFile), problem => Invalid(RewardPassesFile, problem));
        Store = new StoreContent(Read<StoreDocument>(StoreFile), problem => Invalid(StoreFile, problem));
        StoreTexts = new StoreTexts(Read<IReadOnlyDictionary<string, IReadOnlyDictionary<long, string>?>>(StoreTextsFile), Store, problem => Invalid(StoreTextsFile, problem));
        ProjectTexts = new ProjectTexts(Read<IReadOnlyDictionary<string, IReadOnlyDictionary<int, ProjectText?>?>>(ProjectTextsFile), problem => Invalid(ProjectTextsFile, problem));
        Projects = new ProjectContent(Read<ProjectsDocument>(ProjectsFile), QuestTexts, [.. Quests, .. Feats.All], problem => Invalid(ProjectsFile, problem));
        Expeditions = new ExpeditionContent(Read<ExpeditionsDocument>(ExpeditionsFile), problem => Invalid(ExpeditionsFile, problem));
        Events = new EventContent(Read<EventsDocument>(EventsFile), RewardPasses, Projects, problem => Invalid(EventsFile, problem));
        Trials = new TrialContent(Read<TrialsDocument>(TrialsFile), problem => Invalid(TrialsFile, problem));
        TrialTexts = new TrialTexts(Read<IReadOnlyDictionary<string, TrialLanguage?>>(TrialTextsFile), Trials, problem => Invalid(TrialTextsFile, problem));
        if (Quests.Concat(Feats.All).Concat(Projects.Quests).SelectMany(quest => quest.Goals.Keys.Append(quest.Id)).FirstOrDefault(id => Trials.Find(id) is not null) is var taken and not 0)
        {
            throw Invalid(TrialsFile, $"defines Trial {taken}, which is a quest or goal already");
        }

        ProjectTexts.Check(Projects.All, problem => Invalid(ProjectTextsFile, problem));
        QuestTexts.Check([.. Quests, .. Feats.All, .. Projects.Quests], problem => Invalid(QuestTextsFile, problem));
        Codex = CodexContent.Resolve(Read<CodexTable>(CodexFile), problem => Invalid(CodexFile, problem));
        CodexTexts = new CodexTexts(Read<IReadOnlyDictionary<string, IReadOnlyDictionary<int, CodexWords?>?>>(CodexTextsFile), problem => Invalid(CodexTextsFile, problem));
        CodexTexts.Check(Codex, problem => Invalid(CodexTextsFile, problem));
        BreachItems = BreachItemsContent.Settings(Read<BreachItemsDocument>(BreachItemsFile), problem => Invalid(BreachItemsFile, problem));
        ArcPopulation = ArcPopulationContent.Settings(Read<ArcPopulationDocument>(ArcPopulationFile), problem => Invalid(ArcPopulationFile, problem));
        BulletImpacts = ArcContent.Impacts(Read<BulletImpactsDocument>(BulletImpactsFile), problem => Invalid(BulletImpactsFile, problem));
        ArcProfiles = Arcs.All.ToDictionary(arc => arc, arc => ArcProfileContent.Profile(arc, Read<ArcDocument>(ArcFile(arc)), problem => Invalid(ArcFile(arc), problem))).AsReadOnly();
        ArcDamage = ArcDamageContent.Rules(Read<ArcDamageDocument>(ArcDamageFile), problem => Invalid(ArcDamageFile, problem));
        PlayerDamageDocument playerDamage = Read<PlayerDamageDocument>(PlayerDamageFile);
        PlayerDamage = PlayerDamageContent.Rules(playerDamage, problem => Invalid(PlayerDamageFile, problem));
        PlayerDowned = PlayerDamageContent.Downed(playerDamage, problem => Invalid(PlayerDamageFile, problem));
        DownedFlare = DownedFlareContent.Flight(Read<DownedFlareDocument>(DownedFlareFile), problem => Invalid(DownedFlareFile, problem));
        Carrying = CarryingContent.Rules(Read<CarryingDocument>(CarryingFile), problem => Invalid(CarryingFile, problem));
        Mines = MineContent.Rules(Read<MineDocument>(MinesFile), problem => Invalid(MinesFile, problem));
        BullRush = BullRushContent.Rules(Read<BullRushDocument>(BullRushFile), problem => Invalid(BullRushFile, problem));
        AugmentSkills = AugmentSkillContent.Rules(Read<AugmentSkillDocument>(AugmentSkillsFile), problem => Invalid(AugmentSkillsFile, problem));
        GrapplingHook = GrapplingHookContent.Rules(Read<GrapplingHookDocument>(GrapplingHookFile), problem => Invalid(GrapplingHookFile, problem));
        ThrownMissiles = ThrownMissileContent.Rules(Read<ThrownMissileDocument>(ThrownMissilesFile), problem => Invalid(ThrownMissilesFile, problem));
        DistantLandings = DistantLandingContent.Rules(Read<DistantLandingDocument>(DistantLandingsFile), problem => Invalid(DistantLandingsFile, problem));
        ExtractionCapsules = ExtractionCapsuleContent.Rules(Read<ExtractionCapsuleDocument>(ExtractionCapsulesFile), problem => Invalid(ExtractionCapsulesFile, problem));
        HiddenBunker = HiddenBunkerContent.Rules(Read<HiddenBunkerDocument>(HiddenBunkerFile), problem => Invalid(HiddenBunkerFile, problem));
        LandedExtractors = LandedExtractorContent.Rules(Read<LandedExtractorDocument>(LandedExtractorsFile), problem => Invalid(LandedExtractorsFile, problem));
        ArcProbes = ArcProbeContent.Rules(Read<ArcProbeDocument>(ArcProbesFile), problem => Invalid(ArcProbesFile, problem));
        EmperorBeacons = EmperorBeaconContent.Rules(Read<EmperorBeaconDocument>(EmperorBeaconsFile), problem => Invalid(EmperorBeaconsFile, problem));
        FlashFreezes = FlashFreezeContent.Rules(Read<FlashFreezeDocument>(FlashFreezesFile), problem => Invalid(FlashFreezesFile, problem));
        Bridges = BridgeContent.Rules(Read<BridgeDocument>(BridgesFile), problem => Invalid(BridgesFile, problem));
        Onboarding = OnboardingContent.Rules(Read<OnboardingDocument>(OnboardingFile), problem => Invalid(OnboardingFile, problem));
        MapConditionDocument mapConditions = Read<MapConditionDocument>(MapConditionsFile);
        MapConditions = MapConditionContent.Schedule(mapConditions, problem => Invalid(MapConditionsFile, problem));
        StormSenses = MapConditionContent.Senses(mapConditions, problem => Invalid(MapConditionsFile, problem));
        Experience = ExperienceContent.Rules(Read<ExperienceDocument>(ExperienceFile), problem => Invalid(ExperienceFile, problem));
        Stash = new StashContent(stash, problem => Invalid(StashFile, problem));
        Loadout = new LoadoutContent(loadout, problem => Invalid(LoadoutFile, problem));
        FreeLoadout = FreeLoadoutContent.Rules(Read<FreeLoadoutDocument>(FreeLoadoutFile), problem => Invalid(FreeLoadoutFile, problem));
        if (Stash.Definitions.Concat(Loadout.Definitions).GroupBy(definition => definition.GameAssetId).FirstOrDefault(group => group.Count() > 1) is { } shared)
        {
            throw Invalid(LoadoutFile, $"defines {shared.Key}, which {StashFile} defines too");
        }

        RecycleOutputs = Unique(recycling.Select(row => (row.GameAssetId, row.Outputs)), RecyclingFile, "recycles");
        Outpost = new OutpostContent(Read<OutpostDocument>(OutpostFile), RecycleOutputs, problem => Invalid(OutpostFile, problem));
        if (recycling.FirstOrDefault(row => row.Outputs.Count == 0 || row.Outputs.Any(output => output.Amount <= 0)) is { } empty)
        {
            throw Invalid(RecyclingFile, $"item {empty.GameAssetId} must give at least one item, each a positive amount");
        }

        CheckOffers(TraderOffers, TraderOffersFile);
        CheckOffers([.. EnvoyWeeks.SelectMany(week => week.Offers)], EnvoyOffersFile);
        if (EnvoyWeeks.SelectMany(week => week.Offers).FirstOrDefault(offer => offer.StartDate != OfferDescription.NoDate || offer.EndDate != OfferDescription.NoDate)
            is { } dated)
        {
            throw Invalid(EnvoyOffersFile, $"offer {dated.OfferId} must have no startDate and endDate ({OfferDescription.NoDate}): its week sets them");
        }

        if (EnvoyWeeks.SelectMany(week => week.Offers).FirstOrDefault(offer => TraderOffers.Any(trader => trader.OfferId == offer.OfferId)) is { } both)
        {
            throw Invalid(EnvoyOffersFile, $"lists offer {both.OfferId}, which {TraderOffersFile} lists too");
        }

        _ = Unique(UnlockItems.Select(item => (item.GameAssetId, item)), UnlockItemsFile, "defines item");
        if (UnlockItems.FirstOrDefault(item => item is not { Unique: true, Stackable: false, MaxAmount: 1, SlotConfig: null }) is { } owned)
        {
            throw Invalid(UnlockItemsFile, $"item {owned.GameAssetId} must be unique, not stackable, at most 1 and without slots");
        }

        Workshop = new WorkshopContent(workshop, problem => Invalid(WorkshopFile, problem));
        CheckOffers(WorkshopOffers, WorkshopOffersFile, free: true);
        if (WorkshopOffers.FirstOrDefault(offer => TraderOffers.Concat(EnvoyWeeks.SelectMany(week => week.Offers)).Any(other => other.OfferId == offer.OfferId)) is { } sold)
        {
            throw Invalid(WorkshopOffersFile, $"lists offer {sold.OfferId}, which {TraderOffersFile} or {EnvoyOffersFile} lists too");
        }

        if (Scrappy.Offers.FirstOrDefault(offer => TraderOffers.Concat(WorkshopOffers).Concat(EnvoyWeeks.SelectMany(week => week.Offers)).Any(other => other.OfferId == offer.OfferId)) is { } found)
        {
            throw Invalid(ScrappyFile, $"lists offer {found.OfferId}, which another offer file lists too");
        }

        CheckOffers(OutpostOffers, OutpostOffersFile);
        if (OutpostOffers.Append(Outpost.MoveIn).FirstOrDefault(offer => TraderOffers.Concat(WorkshopOffers).Concat(Scrappy.Offers).Concat(EnvoyWeeks.SelectMany(week => week.Offers))
                .Any(other => other.OfferId == offer.OfferId)) is { } known)
        {
            throw Invalid(OutpostOffersFile, $"lists offer {known.OfferId}, which another offer file lists too");
        }

        HashSet<long> unlocks = [.. RecipeUnlocks.Select(item => item.GameAssetId)];
        if (Outpost.Levels.SelectMany(level => level.Rewards).FirstOrDefault(reward => !unlocks.Contains(reward)) is var foreign and not 0)
        {
            throw Invalid(OutpostFile, $"gives {foreign} for a level, which {RecipeUnlocksFile} does not define");
        }

        if (Outpost.Project != 0 && Projects.All.All(project => project.Id != Outpost.Project))
        {
            throw Invalid(OutpostFile, $"waits for project {Outpost.Project}, which {ProjectsFile} does not have");
        }

        CheckOffers(FieldCrafting.Recipes, FieldCraftingFile);
        CheckOffers(FieldCrafting.Salvages, FieldSalvageFile);
        CheckOffers(SkinOffers, SkinOffersFile, free: true);
        HashSet<long> others = [.. TraderOffers.Concat(WorkshopOffers).Concat(Scrappy.Offers).Concat(EnvoyWeeks.SelectMany(week => week.Offers)).Select(offer => offer.OfferId)];
        foreach ((IReadOnlyList<OfferDescription> offers, string file) in new[] { (FieldCrafting.Recipes, FieldCraftingFile), (FieldCrafting.Salvages, FieldSalvageFile), (SkinOffers, SkinOffersFile) })
        {
            if (offers.FirstOrDefault(offer => !others.Add(offer.OfferId)) is { } listed)
            {
                throw Invalid(file, $"lists offer {listed.OfferId}, which another offer file lists too");
            }
        }

        _ = Unique(RecipeUnlocks.Select(item => (item.GameAssetId, item)), RecipeUnlocksFile, "defines item");
        if (RecipeUnlocks.FirstOrDefault(item => item is not { Stackable: false, MaxAmount: 1, SlotConfig: null }) is { } unlock)
        {
            throw Invalid(RecipeUnlocksFile, $"item {unlock.GameAssetId} must be not stackable, at most 1 and without slots");
        }

        if (RecipeUnlocks.FirstOrDefault(item => UnlockItems.Any(other => other.GameAssetId == item.GameAssetId)) is { } granted)
        {
            throw Invalid(RecipeUnlocksFile, $"defines item {granted.GameAssetId}, which {UnlockItemsFile} defines too");
        }

        ItemUpgrades = Unique(itemUpgrades.Select(row => (row.GameAssetId, row)), ItemUpgradesFile, "upgrades item");
        if (itemUpgrades.FirstOrDefault(row => row.Upgrades.Count == 0 || row.Upgrades.DistinctBy(upgrade => upgrade.NextItemGameAssetId).Count() != row.Upgrades.Count
                || row.Upgrades.Any(upgrade => upgrade.Cost.Any(price => price.Amount <= 0) || upgrade.Requirements?.Any(required => required.Amount <= 0) == true)) is { } upgraded)
        {
            throw Invalid(ItemUpgradesFile, $"item {upgraded.GameAssetId} must have at least one upgrade, each into another item, with positive item amounts");
        }

        ItemRepairs = Unique(itemRepairs.Select(row => (row.GameAssetId, row)), ItemRepairsFile, "repairs item");
        if (itemRepairs.FirstOrDefault(row => row.Durability is not (> 0 and <= 1) || row.Cost.Count == 0 || row.Cost.Any(price => price.Amount <= 0)) is { } repaired)
        {
            throw Invalid(ItemRepairsFile, $"the repair of item {repaired.GameAssetId} must cost positive item amounts and restore a durability above 0, up to 1");
        }

        if (QualityLevels.FirstOrDefault(pair => pair.Value < 0) is { Key: { } negative })
        {
            throw Invalid(QualityLevelsFile, $"quality level of {negative} must be zero or more");
        }

        return;

        T Read<T>(string file) => AresContentReader.Read<T>(directory, file);

        // Offer ids unique, stocks valid (zero for unlimited; a positive stock per refreshInterval seconds, or for good with
        // none), positive requirements and well-formed costs; only where free offers are allowed may a cost be empty.
        void CheckOffers(IReadOnlyList<OfferDescription> offers, string file, bool free = false)
        {
            _ = Unique(offers.Select(offer => (offer.OfferId, offer)), file, "lists offer");
            if (offers.FirstOrDefault(offer => offer.Limited is not { MaxAmount: >= 0, RefreshInterval: >= 0 }) is { } limited)
            {
                throw Invalid(file, $"offer {limited.OfferId} must have a stock (limited.maxAmount) of zero for unlimited, or a positive stock "
                    + "with a refreshInterval of zero (never restocks) or more seconds");
            }

            if (offers.FirstOrDefault(offer => offer.RequiredItems.Any(required => required.Amount <= 0)) is { } requiring)
            {
                throw Invalid(file, $"offer {requiring.OfferId} must require positive item amounts");
            }

            if (offers.FirstOrDefault(offer => offer.Cost switch
                {
                    ItemAmountsOfferCost amounts => amounts.ItemAmounts.Count == 0 && !free || amounts.ItemAmounts.Any(price => price.Amount <= 0),
                    ItemScrapValueOfferCost scrap => scrap.Value <= 0 || scrap.ItemIds.Count + scrap.ItemTags.Count == 0 || scrap.ItemTags.Any(string.IsNullOrWhiteSpace),
                    _ => true,
                }) is { } priced)
            {
                throw Invalid(file, $"offer {priced.OfferId} must cost positive item amounts, or a positive scrap value in items accepted by id or by tag");
            }

            if (offers.FirstOrDefault(offer => !ShownPrice.Matches(offer.CostPackage, offer.Cost)) is { } mispriced)
            {
                throw Invalid(file, $"offer {mispriced.OfferId} ({mispriced.Title}) {ShownPrice.Rule}");
            }
        }

        AresContentException Invalid(string file, string problem) => AresContentReader.Invalid(directory, file, problem);

        ReadOnlyDictionary<long, TValue> Unique<TValue>(IEnumerable<(long Key, TValue Value)> rows, string file, string what)
        {
            Dictionary<long, TValue> unique = [];
            foreach ((long key, TValue value) in rows)
            {
                if (!unique.TryAdd(key, value))
                {
                    throw Invalid(file, $"{what} {key} twice");
                }
            }

            return unique.AsReadOnly();
        }
    }

    /// <summary>Every content file, by its path in the content folder.</summary>
    public static IReadOnlyList<string> FileNames { get; } = [StashFile, LoadoutFile, FreeLoadoutFile, RecyclingFile, TraderOffersFile, EnvoyOffersFile, UnlockItemsFile, WorkshopFile, WorkshopOffersFile, OutpostFile, OutpostOffersFile, SkinOffersFile, RecipeUnlocksFile, ScrappyFile, FieldCraftingFile, FieldSalvageFile, ItemUpgradesFile, ItemRepairsFile,
        QualityLevelsFile, LootSpawnFile, LootContentsFile,
        LootRulesFile, ArcLootFile, BreachItemsFile, ArcPopulationFile, BulletImpactsFile, ArcDamageFile, PlayerDamageFile, DownedFlareFile, CarryingFile, MinesFile, BullRushFile, AugmentSkillsFile, GrapplingHookFile, ThrownMissilesFile,
        DistantLandingsFile, ExtractionCapsulesFile, HiddenBunkerFile, LandedExtractorsFile, ArcProbesFile, EmperorBeaconsFile, FlashFreezesFile, BridgesFile, OnboardingFile, MapConditionsFile, VisibilityBlockersFile, CosmeticSeedFile, ExperienceFile,
        SkillTreeFile, QuestsFile, FeatsFile, RewardPassesFile, StoreFile, StoreTextsFile, TrialsFile, TrialTextsFile, ProjectsFile, ExpeditionsFile, EventsFile, ProjectTextsFile, QuestTextsFile, CodexFile, CodexTextsFile, .. Arcs.All.Select(ArcFile),
        .. GameNames.Maps.All.Select(ArcSpawnersFile)];

    /// <summary>The file of an ARC: how it moves, perceives players, takes damage and fires.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>Its path in the content folder.</returns>
    public static string ArcFile(ArcClass arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return $"{ArcsFolder}/{arc.Name}.json";
    }

    /// <summary>The file with the ARC spawners of a map.</summary>
    /// <param name="world">The map's world name.</param>
    /// <returns>Its path in the content folder.</returns>
    public static string ArcSpawnersFile(string world) => $"{MapsFolder}/{world}/arc-spawners.json";

    /// <summary>Full path of the content folder it was loaded from.</summary>
    public string Directory { get; }

    /// <summary>The stash structure.</summary>
    public StashContent Stash { get; }

    /// <summary>The loadout structure.</summary>
    public LoadoutContent Loadout { get; }

    /// <summary>The trader offers, in serving order.</summary>
    public IReadOnlyList<OfferDescription> TraderOffers { get; }

    /// <summary>
    /// The Nomadic Envoys' weekly offers, one entry per week of the rotation in order. Offer ids are unique across every week
    /// and the trader offers.
    /// </summary>
    public IReadOnlyList<EnvoyWeek> EnvoyWeeks { get; }

    /// <summary>
    /// The unlock items, in serving order: unique items that only gate other content (an offer's
    /// <see cref="OfferDescription.RequiredItems"/>) and sit in no container.
    /// </summary>
    public IReadOnlyList<ItemDescription> UnlockItems { get; }

    /// <summary>The workshop structure.</summary>
    public WorkshopContent Workshop { get; }

    /// <summary>
    /// The workshop's offers, in serving order: station installations, the recipes of every station level (owned by the
    /// level that brings them) and the offers that turn a blueprint into a recipe unlock. Offer ids are unique across every
    /// offer file.
    /// </summary>
    public IReadOnlyList<OfferDescription> WorkshopOffers { get; }

    /// <summary>The Outpost.</summary>
    public OutpostContent Outpost { get; }

    /// <summary>What the Outpost sells, in serving order: rooms, furniture, and the designs and what they teach. Not <see cref="OutpostContent.MoveIn"/>.</summary>
    public IReadOnlyList<OfferDescription> OutpostOffers { get; }

    /// <summary>
    /// The offers of weapon skins, in serving order: those that turn a stencil into the unlock that teaches its skin, and those
    /// that put a learned skin on a weapon, which the menus buy for the skin slot of that weapon.
    /// </summary>
    public IReadOnlyList<OfferDescription> SkinOffers { get; }

    /// <summary>
    /// The recipe unlocks, in serving order: like <see cref="UnlockItems"/>, but a player owns one only after earning it, for
    /// example by learning a blueprint.
    /// </summary>
    public IReadOnlyList<ItemDescription> RecipeUnlocks { get; }

    /// <summary>Scrappy: his levels, what he gathers and what he eats.</summary>
    public ScrappyContent Scrappy { get; }

    /// <summary>Starter kit rules for free-loadout raids.</summary>
    public FreeLoadoutRules FreeLoadout { get; }

    /// <summary>What a raider can craft and salvage during a raid, and how repairs work there.</summary>
    public FieldCraftingContent FieldCrafting { get; }

    /// <summary>The upgrades of each item that has any, by item asset id.</summary>
    public IReadOnlyDictionary<long, ItemUpgradeRow> ItemUpgrades { get; }

    /// <summary>The repair of each item that has one, by item asset id.</summary>
    public IReadOnlyDictionary<long, ItemRepairRow> ItemRepairs { get; }

    /// <summary>Items one recycled item gives, in package order, by item asset id; items absent here cannot be recycled.</summary>
    public IReadOnlyDictionary<long, IReadOnlyList<ItemAssetAmount>> RecycleOutputs { get; }

    /// <summary>Quality level of an item's menu description, by technical name; items absent here have quality 0.</summary>
    public IReadOnlyDictionary<string, long> QualityLevels { get; }

    /// <summary>How each ARC the servers spawn moves, perceives, takes damage and fights, in the order of <see cref="Arcs.All"/>.</summary>
    public IReadOnlyDictionary<ArcClass, ArcProfile> ArcProfiles { get; }

    /// <summary>How a breach gives a raider with the skill for it items.</summary>
    public BreachItemSettings BreachItems { get; }

    /// <summary>How raids fill their map with ARCs on their own, and how killed ARCs come back.</summary>
    public ArcPopulationSettings ArcPopulation { get; }

    /// <summary>The force class of each firearm's bullets.</summary>
    public BulletImpacts BulletImpacts { get; }

    /// <summary>The damage rules every ARC shares, which the game data does not hold.</summary>
    public ArcDamageRules ArcDamage { get; }

    /// <summary>The player damage rules the game data does not hold.</summary>
    public PlayerDamageRules PlayerDamage { get; }

    /// <summary>The downed and death rules the game files do not hold (the <c>downed</c> section of <c>player-damage.json</c>).</summary>
    public PlayerDownedSettings PlayerDowned { get; }

    /// <summary>How a downed raider's flare flies: the server runs the flight, so the game files do not hold it.</summary>
    public DownedFlareFlight DownedFlare { get; }

    /// <summary>The rules of the objects raiders carry that the game files do not hold.</summary>
    public CarryingRules Carrying { get; }

    /// <summary>The rules of the mines raiders put down that the game files do not hold.</summary>
    public MineRules Mines { get; }

    /// <summary>How hard the Bull Rush skill pushes: the server decides it, and no game file holds it.</summary>
    public BullRushRules BullRush { get; }

    /// <summary>Server-side tunables for augment skills whose values are not exported in game data.</summary>
    public AugmentSkillRules AugmentSkills { get; }

    /// <summary>What using the Grappling Hook costs: the server decides it, and no game file holds it.</summary>
    public GrapplingHookRules GrapplingHook { get; }

    /// <summary>What the game's files leave open about the missiles throwables send at ARCs.</summary>
    public ThrownMissileRules ThrownMissiles { get; }

    /// <summary>What a raid shows of the distant ARC activity.</summary>
    public DistantLandingRules DistantLandings { get; }

    /// <summary>The rules of the capsules of MultiProbe extraction points that the game files do not hold.</summary>
    public ExtractionCapsuleRules ExtractionCapsules { get; }

    /// <summary>The rules of the Hidden Bunker that the game files do not hold.</summary>
    public HiddenBunkerRules HiddenBunker { get; }

    /// <summary>The rules of the extractors ARCs bring down that the game files do not hold.</summary>
    public LandedExtractorRules LandedExtractors { get; }

    /// <summary>The rules of the ARC Probes that the game files do not hold.</summary>
    public ArcProbeRules ArcProbes { get; }

    /// <summary>The rules of the Emperor Beacons and their panels that the game files do not hold.</summary>
    public EmperorBeaconRules EmperorBeacons { get; }

    /// <summary>The rules of the flash freezes of Pendola Pass that the game files do not hold.</summary>
    public FlashFreezeRules FlashFreezes { get; }

    /// <summary>The rules of the bridges that raiders move with levers that the game files do not hold.</summary>
    public BridgeRules Bridges { get; }

    /// <summary>The rules of a new player's first raid that the game files do not hold.</summary>
    public OnboardingRules Onboarding { get; }

    /// <summary>Which map conditions each map offers, and when.</summary>
    public MapConditionSchedule MapConditions { get; }

    /// <summary>What the strong wind of a storm leaves ARCs of their senses.</summary>
    public StormSenses StormSenses { get; }

    /// <summary>What earns experience in a raid, and the player level curve.</summary>
    public ExperienceRules Experience { get; }

    /// <summary>The quests, in serving order.</summary>
    public IReadOnlyList<QuestDefinition> Quests { get; }

    /// <summary>The feats and the weekly milestones.</summary>
    public FeatContent Feats { get; }

    /// <summary>The Reward Passes.</summary>
    public RewardPassContent RewardPasses { get; }

    /// <summary>The Trials.</summary>
    public TrialContent Trials { get; }

    /// <summary>The words of the Trials and ranks.</summary>
    public TrialTexts TrialTexts { get; }

    /// <summary>The store.</summary>
    public StoreContent Store { get; }

    /// <summary>The titles of the store's sections.</summary>
    public StoreTexts StoreTexts { get; }

    /// <summary>The live events.</summary>
    public EventContent Events { get; }

    /// <summary>The projects.</summary>
    public ProjectContent Projects { get; }

    /// <summary>The Expeditions.</summary>
    public ExpeditionContent Expeditions { get; }

    /// <summary>The words of the projects, by language.</summary>
    public ProjectTexts ProjectTexts { get; }

    /// <summary>The words of the quests and feats, by language. The definitions of <see cref="Quests"/> and <see cref="Feats"/> have the English ones already.</summary>
    public QuestTexts QuestTexts { get; }

    /// <summary>The Codex.</summary>
    public CodexDefinition Codex { get; }

    /// <summary>The words of the Codex, by language.</summary>
    public CodexTexts CodexTexts { get; }

    /// <summary>Loads the content of a content folder, which must hold every content file.</summary>
    /// <param name="directory">The content folder.</param>
    /// <exception cref="AresContentException">
    /// No folder is given, the folder or one of its files is missing, it holds a JSON file that is not a content file,
    /// or a file is malformed or inconsistent.
    /// </exception>
    public static AresContent Load(string? directory)
    {
        if (directory is null)
        {
            throw new AresContentException("No ARES content folder is set (content-dir).");
        }

        string full = Path.GetFullPath(directory);
        if (!System.IO.Directory.Exists(full))
        {
            throw new AresContentException($"The content folder {full} (content-dir) does not exist.");
        }

        string arcs = Path.Combine(full, ArcsFolder);
        IEnumerable<string> held = System.IO.Directory.EnumerateFiles(full, "*.json").Select(path => Path.GetFileName(path));
        if (System.IO.Directory.Exists(arcs))
        {
            held = held.Concat(System.IO.Directory.EnumerateFiles(arcs, "*.json").Select(path => $"{ArcsFolder}/{Path.GetFileName(path)}"));
        }

        string maps = Path.Combine(full, MapsFolder);
        if (System.IO.Directory.Exists(maps))
        {
            held = held.Concat(System.IO.Directory.EnumerateFiles(maps, "*.json", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(full, path).Replace(Path.DirectorySeparatorChar, '/')));
        }

        if (held.FirstOrDefault(name => !FileNames.Contains(name, StringComparer.Ordinal)) is { } unknown)
        {
            throw new AresContentException($"The content folder {full} holds {unknown}, which is not a content file. Content files: {string.Join(", ", FileNames)}.");
        }

        return new AresContent(full);
    }

    /// <summary>The backend item content of the shared item rules, with the quality levels resolved against the game data.</summary>
    /// <param name="data">The game data.</param>
    /// <exception cref="AresContentException">A quality level names an item the game data does not have.</exception>
    public BackendItemContent ItemContent(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        Dictionary<long, long> qualityLevels = [];
        foreach ((string name, long level) in QualityLevels)
        {
            qualityLevels[data.Items.ByTechnicalName.TryGetValue(name, out ItemDefinition? item) ? item.AssetId
                : throw AresContentReader.Invalid(Directory, QualityLevelsFile, $"the game data has no item {name}")] = level;
        }

        return new BackendItemContent(Stash.Definitions, Loadout.Definitions, Loadout.FrameSlotAssetId, Loadout.StandardFrameAssetId, RecycleOutputs,
            qualityLevels.AsReadOnly())
        {
            Currencies = [.. Workshop.Currencies, .. Feats.Currencies.Union(RewardPasses.Currencies).Union(Expeditions.Currencies)],
        };
    }

    /// <summary>How loot containers spawn, checked against the game data.</summary>
    /// <param name="data">The game data: container tags and classes.</param>
    /// <exception cref="AresContentException">The file is inconsistent or names something the game data does not have.</exception>
    public LootSpawnSettings LootSpawn(GameDataSet data) =>
        LootSettingsContent.Spawn(_lootSpawn, data, problem => AresContentReader.Invalid(Directory, LootSpawnFile, problem));

    /// <summary>What loot containers hold, checked against the game data.</summary>
    /// <param name="data">The game data: container tags and classes, loot tables and item drop tags.</param>
    /// <exception cref="AresContentException">The file is inconsistent or names something the game data does not have.</exception>
    public LootContentSettings LootContents(GameDataSet data) =>
        LootSettingsContent.Contents(_lootContents, data, problem => AresContentReader.Invalid(Directory, LootContentsFile, problem));

    /// <summary>The loot rules, checked against the game data.</summary>
    /// <param name="data">The game data: container tags and the maps' container ids.</param>
    /// <param name="items">The item definitions: the items a world container can hold.</param>
    /// <exception cref="AresContentException">A rule is malformed or names something the game data does not have.</exception>
    public LootRules LootRules(GameDataSet data, LoadoutDefinitions items) =>
        LootRulesContent.Resolve(_lootRules, data, items, problem => AresContentReader.Invalid(Directory, LootRulesFile, problem));

    /// <summary>What destroyed ARCs hold and how they are searched, checked against the game data.</summary>
    /// <param name="data">The game data: the enemy types and items.</param>
    /// <param name="items">The item definitions: the items a world container can hold.</param>
    /// <exception cref="AresContentException">A list is malformed or names something the game data does not have.</exception>
    public ArcLootSettings ArcLoot(GameDataSet data, LoadoutDefinitions items) =>
        ArcLootContent.Resolve(_arcLoot, data, items, problem => AresContentReader.Invalid(Directory, ArcLootFile, problem));

    /// <summary>
    /// Reads the ARC spawners of each loaded map, checked against the game data. The files of the other maps are left alone. The
    /// onboarding raid has no file: the map itself says which ARCs come when.
    /// </summary>
    /// <param name="data">The game data: the maps, their spline paths and the enemy tables.</param>
    /// <returns>The spawners of each loaded map, by world name.</returns>
    /// <exception cref="AresContentException">
    /// A map's file is missing or malformed, or a spawner names a route or an enemy table the game data does not have, or a class without an entry in
    /// <see cref="ArcPopulationSettings.Profiles"/>.
    /// </exception>
    public IReadOnlyDictionary<string, IReadOnlyList<ArcSpawner>> ArcSpawners(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.Maps.ToFrozenDictionary(map => map.WorldName, Spawners, StringComparer.Ordinal);

        IReadOnlyList<ArcSpawner> Spawners(MapData map)
        {
            if (map.Onboarding is not null)
            {
                return [];
            }

            string file = ArcSpawnersFile(map.WorldName);
            return ArcContent.Spawners(AresContentReader.Read<IReadOnlyList<ArcSpawnerDocument?>>(Directory, file), map, data.EnemyTables, ArcPopulation.Profiles,
                problem => AresContentReader.Invalid(Directory, file, problem));
        }
    }

    /// <summary>
    /// Checks the names and ids that would otherwise only do nothing when they are misspelt: the firearms of
    /// <see cref="BulletImpactsFile"/>, and the items recycling gives in <see cref="RecyclingFile"/>. Its recycled items may be
    /// unknown: the shipped file lists some the game data does not have.
    /// </summary>
    /// <param name="data">The game data: the items.</param>
    /// <param name="items">The definitions of the items players can own.</param>
    /// <exception cref="AresContentException">
    /// A file names a firearm the game data does not have, or recycling gives an item players cannot own.
    /// </exception>
    public void CheckItems(GameDataSet data, LoadoutDefinitions items)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(items);

        // The start of a name stands for every firearm made from that one (see BulletImpacts).
        string[] firearms = [.. data.Items.All.Where(item => data.Items.FirearmsByClass.ContainsKey(item.ItemClass)).Select(item => item.TechnicalName)];
        if (BulletImpacts.Firearms.Keys.FirstOrDefault(name =>
                !firearms.Any(firearm => firearm == name || firearm.StartsWith(name + "_", StringComparison.Ordinal))) is { } unknownFirearm)
        {
            throw AresContentReader.Invalid(Directory, BulletImpactsFile, $"the game data has no firearm {unknownFirearm}");
        }

        foreach ((long recycled, IReadOnlyList<ItemAssetAmount> outputs) in RecycleOutputs)
        {
            if (outputs.FirstOrDefault(output => !items.ByAsset.ContainsKey(output.GameAssetId)) is { } unknown)
            {
                throw AresContentReader.Invalid(Directory, RecyclingFile, $"item {recycled} gives item {unknown.GameAssetId}, which is no item players can own");
            }
        }

        FreeLoadoutContent.Check(FreeLoadout, data, items, problem => AresContentReader.Invalid(Directory, FreeLoadoutFile, problem));
    }

    /// <summary>Checks that the game has the carried objects <see cref="CarryingFile"/> leaves out.</summary>
    /// <param name="data">The game data: the classes of objects raiders carry.</param>
    /// <exception cref="AresContentException">The file names an object the game data does not have.</exception>
    public void CheckCarrying(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        CarryingContent.Check(Carrying, data, problem => AresContentReader.Invalid(Directory, CarryingFile, problem));
    }

    /// <summary>The size of the map's visibility blockers, checked against the game data.</summary>
    /// <param name="data">The game data: the maps' blocker tags.</param>
    /// <exception cref="AresContentException">A radius is not positive, or a key names a tag no blocker of the game data uses.</exception>
    public VisibilityBlockerRadii VisibilityBlockers(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return VisibilityBlockerContent.Radii(_visibilityBlockers, data, problem => AresContentReader.Invalid(Directory, VisibilityBlockersFile, problem));
    }

    /// <summary>The skill tree and the points a player level gives, checked against the game data.</summary>
    /// <param name="data">The game data: the skills.</param>
    /// <exception cref="AresContentException">The tree contradicts itself or names a skill the game data does not have.</exception>
    public SkillTree SkillTree(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return SkillTreeContent.Resolve(_skillTree, data.Skills, problem => AresContentReader.Invalid(Directory, SkillTreeFile, problem));
    }

    /// <summary>The cosmetic items a new account owns and the look it starts with, checked against the game data.</summary>
    /// <param name="data">The game data: the cosmetic items and the customization tree roots.</param>
    /// <exception cref="AresContentException">The seed names something the game data does not have, or a slot starts with an item that is not owned.</exception>
    public CosmeticSeed CosmeticSeed(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return CosmeticSeedContent.Resolve(_cosmeticSeed, data, problem => AresContentReader.Invalid(Directory, CosmeticSeedFile, problem));
    }

    /// <summary>The shared item definitions of the game data and this content.</summary>
    /// <param name="data">The game data.</param>
    /// <exception cref="AresContentException">The content does not fit the game data.</exception>
    public LoadoutDefinitions ItemDefinitions(GameDataSet data)
    {
        BackendItemContent content = ItemContent(data);
        try
        {
            return new LoadoutDefinitions(data, content);
        }
        catch (Exception error) when (error is KeyNotFoundException or ArgumentException or InvalidDataException or InvalidCastException)
        {
            throw new AresContentException($"The ARES content does not fit the game data: {error.Message}", error);
        }
    }
}
