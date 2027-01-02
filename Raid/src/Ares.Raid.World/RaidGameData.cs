using Ares.Common.Game;
using Ares.Common.Game.Content;
using Ares.Common.Game.Enemies;
using Ares.Common.Game.Loot;
using Ares.Common.Game.Players;
using Ares.Common.Game.Quests;
using Ares.Common.Game.Trials;
using Ares.Common.Game.Raids;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Navigation;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Players;
using Ares.Raid.World.Quests;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <summary>
/// The game data a raid server runs on: the loaded game data with the map it runs, the item and loot rules built
/// from them and the ARES content, and the plain raid values of the Host's configuration. Built once at startup and
/// passed to the world host; every raid reads it, none changes it.
/// </summary>
public sealed class RaidGameData
{
    /// <summary>Builds the rules from loaded game data and ARES content.</summary>
    /// <param name="data">The game data.</param>
    /// <param name="map">The map the raids run, one of <paramref name="data"/>.</param>
    /// <param name="content">The ARES content.</param>
    /// <param name="settings">The plain raid values; <see cref="RaidSettings.Default"/> by default.</param>
    /// <param name="appliedSkills">A tag of each character skill the raids act on; <see cref="AppliedSkills.Tags"/> by default.</param>
    /// <param name="questTargets">What the numbers in the goals of quests stand for; the game data's by default.</param>
    /// <param name="weights">Reads the weights of a way of walking ARCs learned; without, none walks that way.</param>
    /// <exception cref="AresContentException">The content does not fit the game data.</exception>
    /// <exception cref="GameDataException">The game data has no damage model for an ARC the servers spawn, lacks an experience category, or lacks a skill the raids act on.</exception>
    public RaidGameData(GameDataSet data, MapData map, AresContent content, RaidSettings? settings = null, IReadOnlyList<string>? appliedSkills = null,
        QuestTargets? questTargets = null, Func<ArcTrainedWalk, float[]>? weights = null)
    {
        Data = data ?? throw new ArgumentNullException(nameof(data));
        map = OnboardingMap.Usable(map);
        Map = map;
        ArgumentNullException.ThrowIfNull(content);
        Items = new RaidItems(data, content);
        FieldWork = new FieldWorkRules(Items, data, content);
        LootSpawn = content.LootSpawn(data);
        LootContentSettings contents = content.LootContents(data);
        LootRolls = new LootContentRolls(Items.Definitions, data.Loot, contents,
            weapon => Items.Traits.Of(weapon.UsableIndex).Ammunition is { } rounds ? Items.Carried.GetValueOrDefault(checked((ushort)rounds)) : null);
        LooseRolls = new LooseItemRolls(Items.Definitions.PlainItems.Where(item => Items.Carried.ContainsKey(checked((ushort)item.UsableIndex))), data.Loot, contents);
        LootRules = content.LootRules(data, Items.Definitions);
        ArcLoot = content.ArcLoot(data, Items.Definitions);
        BreachItems = content.BreachItems;
        Quests = content.Quests.Concat(content.Feats.All).Concat(content.Projects.Quests).Concat(content.Trials.Goals).ToDictionary(quest => quest.Id);
        Trials = content.Trials;
        Codex = content.Codex;
        QuestMap = data.RaidMaps.FirstOrDefault(known => known.World == map.WorldName)?.LocationAssetId;
        QuestTargets = questTargets ?? data.QuestTargets;
        QuestPlaces = QuestPlaces.Of(QuestTargets, map);
        PhotoTargets = PhotoTargets.Of(QuestTargets, map);
        ArcSpawners = content.ArcSpawners(data)[Map.WorldName];
        // Game data from before ARES read the Frigate's cannon, the Vaporizer, the Turbine or the Reclaimer does not know that ARC. Raids do without it.
        ArcClass[] later = [FrigateCannonArc.Class, Arcs.Vaporizer, TurbineArc.Class, ReclaimerArc.Class];
        IEnumerable<KeyValuePair<ArcClass, ArcProfile>> known = content.ArcProfiles.Where(pair => !later.Contains(pair.Key) || data.ArcDamage.ByClass.ContainsKey(pair.Key.Class.Class));
        Dictionary<ArcClass, ArcProfile> arcs = known.ToDictionary(pair => pair.Key,
            pair => pair.Value.Movement is ArcWalkingProfile walking && !CanWalk(data, map, pair.Key, walking) ? pair.Value with { Movement = null } : pair.Value);
        OnboardingArcs.Adapt(map.Onboarding, data.EnemyTables, arcs);
        ArcBuilds = arcs.ToDictionary(pair => pair.Key, pair => ArcBuild.From(data, pair.Key, pair.Value) with { Gaits = GaitsOf(data, pair.Key, pair.Value, weights) });
        MissingWalkers = [.. arcs.Where(pair => pair.Value.Movement is null && content.ArcProfiles[pair.Key].Movement is not null
            && ArcSpawners.Any(spawner => spawner.EnemyTypes.Contains(pair.Key.EnemyType))).Select(pair => pair.Key)];
        ArcPopulation = new ArcPopulationData(content.ArcPopulation.For(Map.WorldName), ArcSpawners, Map.ArcSpawnNodes, data.EnemyTables, data.ArcSpawnCosts, Map.SplinePaths, arcs);
        BulletImpacts = content.BulletImpacts;
        ArcDamage = content.ArcDamage;
        AirNavigation = new AirNavigation(Map.AirNavigation);
        GroundMeshes = Map.GroundNavigation.Meshes.ToDictionary(mesh => mesh.Agent.Name, mesh => new GroundMesh(mesh), StringComparer.Ordinal);
        VisibilityBlockerRadii = content.VisibilityBlockers(data);
        Settings = settings ?? RaidSettings.Default;
        PlayerVitals = new PlayerBaseVitals(data.PlayerHealth.MaxHealth, data.PlayerHealth.MaxDbnoHealth);
        PlayerDamage = content.PlayerDamage;
        PlayerDowned = content.PlayerDowned;
        DownedFlare = content.DownedFlare;
        content.CheckCarrying(data);
        Carrying = content.Carrying;
        Mines = content.Mines;
        StormSenses = content.StormSenses;
        BullRush = content.BullRush;
        AugmentSkills = content.AugmentSkills;
        GrapplingHook = content.GrapplingHook;
        ThrownMissiles = content.ThrownMissiles;
        DistantLandings = content.DistantLandings;
        ExtractionCapsules = content.ExtractionCapsules;
        HiddenBunker = content.HiddenBunker;
        LandedExtractors = content.LandedExtractors;
        ArcProbes = content.ArcProbes;
        EmperorBeacons = content.EmperorBeacons;
        FlashFreezes = content.FlashFreezes;
        Bridges = content.Bridges;
        Onboarding = content.Onboarding;
        PlayerHitZones = new PlayerHitZones(PlayerDamage, data.PlayerHealth);
        Emotes = new RaidEmotes(data.Emotes);
        Experience = new ExperienceData(data.Experience, content.Experience);
        // Without the ram's data the raid cannot ram, so no client may predict it.
        Skills = new AppliedSkills(data.Skills, appliedSkills ?? AppliedSkills.Tags.Where(tag => tag != GameNames.SkillTags.BullRush || data.Movement.Ram is not null));
    }

    /// <summary>The ARCs that are to walk as they learned to, but walk by their profile because the game data does not hold how.</summary>
    public IReadOnlyList<ArcClass> UntrainedWalkers => [.. ArcBuilds.Where(static pair => pair.Value is { Profile.Movement: ArcWalkingProfile { Trained: true }, Gaits: null }).Select(static pair => pair.Key)];

    /// <summary>The loaded game data.</summary>
    public GameDataSet Data { get; }

    /// <summary>The map the raids run, with what they use of it (<see cref="OnboardingMap.Usable"/>).</summary>
    public MapData Map { get; }

    /// <summary>The item rules and facts.</summary>
    public RaidItems Items { get; }

    /// <summary>What raiders craft, salvage and repair during a raid.</summary>
    public FieldWorkRules FieldWork { get; }

    /// <summary>How loot containers spawn.</summary>
    public LootSpawnSettings LootSpawn { get; }

    /// <summary>How a loot container's contents are drawn.</summary>
    public LootContentRolls LootRolls { get; }

    /// <summary>What a loose item socket can hold, and how its stack is drawn.</summary>
    public LooseItemRolls LooseRolls { get; }

    /// <summary>The operator's loot rules: spawn chances and contents of chosen containers.</summary>
    public LootRules LootRules { get; }

    /// <summary>What destroyed ARCs hold and how they are searched.</summary>
    public ArcLootSettings ArcLoot { get; }

    /// <summary>How a breach gives a raider with the skill for it items.</summary>
    public BreachItemSettings BreachItems { get; }

    /// <summary>The quests raiders may be on, by id.</summary>
    public IReadOnlyDictionary<int, QuestDefinition> Quests { get; }

    /// <summary>The Trials.</summary>
    public TrialContent Trials { get; }

    /// <summary>The Codex, whose texts raids unlock.</summary>
    public Common.Game.Codex.CodexDefinition Codex { get; }

    /// <summary>The number goals of quests have for the map; null for a map the game starts no raids on.</summary>
    public long? QuestMap { get; }

    /// <summary>What the numbers in the goals of quests stand for.</summary>
    public QuestTargets QuestTargets { get; }

    /// <summary>The areas of the map that goals of quests name.</summary>
    public QuestPlaces QuestPlaces { get; }

    /// <summary>What photos for quests have to show on the map.</summary>
    public PhotoTargets PhotoTargets { get; }

    /// <summary>The ARC spawners of the map.</summary>
    public IReadOnlyList<ArcSpawner> ArcSpawners { get; }

    /// <summary>
    /// What each ARC the servers spawn is built from. One that walks on legs has no movement where the game data does not have
    /// its body or the map has no ways for it. The Frigate's cannon is missing when the game data is older than it.
    /// </summary>
    public IReadOnlyDictionary<ArcClass, ArcBuild> ArcBuilds { get; }

    /// <summary>What fills a raid with ARCs, and brings killed ones back.</summary>
    public ArcPopulationData ArcPopulation { get; }

    /// <summary>The force class of each firearm's bullets.</summary>
    public BulletImpacts BulletImpacts { get; }

    /// <summary>The damage rules every ARC shares.</summary>
    public ArcDamageRules ArcDamage { get; }

    /// <summary>The map's air navigation octrees, which flying ARCs path through.</summary>
    public AirNavigation AirNavigation { get; }

    /// <summary>The map's ground for each body size (<see cref="ArcClass.GroundAgent"/>) it has one for.</summary>
    public IReadOnlyDictionary<string, GroundMesh> GroundMeshes { get; }

    /// <summary>The ARCs with spawners on the map that walk on their legs and stay out of the raids, since the game data has no body for them or the map no ground for their size.</summary>
    public IReadOnlyList<ArcClass> MissingWalkers { get; }

    /// <summary>What finds ways over the map's ground for each body size, for one raid.</summary>
    /// <param name="decks">The bridges that move on the ground of each body size, or null when the raid has none.</param>
    /// <param name="isFlat">Whether the bridges of a group lie flat; asked for only with <paramref name="decks"/>.</param>
    /// <returns>The searches, by body size.</returns>
    public IReadOnlyDictionary<string, IGroundPaths> GroundPaths(IReadOnlyDictionary<string, GroundDecks>? decks = null, Func<int, bool>? isFlat = null) =>
        GroundMeshes.ToDictionary(mesh => mesh.Key,
            IGroundPaths (mesh) => new GroundNavigation(mesh.Value) { Bridges = isFlat is not null && decks?.GetValueOrDefault(mesh.Key) is { } on ? (on, isFlat) : null },
            StringComparer.Ordinal);

    /// <summary>
    /// Whether the map has Storm Huts whose shelters keep their own doors, which block the way in, because the game data is older
    /// than what belongs to a hut.
    /// </summary>
    /// <param name="condition">The map condition, or null for regular raids.</param>
    /// <returns>True when raids under the condition have such huts.</returns>
    public bool LacksStormHuts(RoundConfiguration? condition)
    {
        HashSet<string> layers = [.. Map.Doors.Where(door => door.Hut is null && door.UnlockItems.Any(item => item.ItemClass == StormHutClasses.CodeClass)).Select(door => door.DataLayer).OfType<string>()];
        return condition is not null && Map.DataLayers.Any(layer => layers.Contains(layer.Name)
            && condition.DataLayers.Any(brought => layer.Asset.StartsWith(brought.Package + '.', StringComparison.Ordinal)));
    }

    /// <summary>Whether raids under a map condition have launch towers to power but no boxes on their roofs, because the game data is older than those.</summary>
    /// <param name="condition">The map condition, or null for regular raids.</param>
    /// <returns>True when the boxes are missing.</returns>
    public bool LacksTowerBoxes(RoundConfiguration? condition) => condition is not null && Map.LaunchTowerBoxes is null
        && Map.DataLayers.Where(layer => condition.DataLayers.Any(brought => layer.Asset.StartsWith(brought.Package + '.', StringComparison.Ordinal)))
            .Any(layer => Map.PowerGenerators.Any(generator => generator.DataLayer == layer.Name));

    /// <summary>Whether raids under a map condition have a Frigate but no cannon on it, because the game data is older than that.</summary>
    /// <param name="condition">The map condition, or null for regular raids.</param>
    /// <returns>True when the cannon is missing.</returns>
    public bool LacksFrigateCannon(RoundConfiguration? condition) => condition?.Frigate is { } ship && !Map.FrigatePoses.IsEmpty
        && (ship.CannonMount is null || ArcBuilds.GetValueOrDefault(FrigateCannonArc.Class)?.Barrage is null);

    /// <summary>Whether raids under a map condition have a Frigate but no Reclaimers that dock at it, because the game data is older than those.</summary>
    /// <param name="condition">The map condition, or null for regular raids.</param>
    /// <returns>True when they are missing.</returns>
    public bool LacksReclaimers(RoundConfiguration? condition) => condition?.Frigate is { } ship && !Map.FrigatePoses.IsEmpty && (ship.Docks is null || !ArcBuilds.ContainsKey(ReclaimerArc.Class));

    /// <summary>Whether the map is the one with flash freezes and the operator wants them, but the game data is older than those.</summary>
    public bool LacksFlashFreezes => FlashFreezes.Enabled && Map is { WorldName: GameNames.Maps.PendolaPass, FlashFreezes: null };

    /// <summary>Whether no spawner puts wrecks of Rocketeers and Wasps on the map, because the game data is older than those.</summary>
    public bool LacksSpawnedHusks => !Data.CrashedArcs.Keys.Any(type => type.StartsWith($"{HuskClasses.Wasp}.", StringComparison.Ordinal));

    /// <summary>Whether Powered Descenders can only be carried, because the game data is older than their thrust.</summary>
    public bool LacksDescenderThrust => Data.Items.GadgetItems.All(gadget => gadget.Descender is null);

    /// <summary>Whether the map has fruit trees that bear nothing, because the game data is older than the places their fruit falls from.</summary>
    public bool LacksFruitPlaces
    {
        get
        {
            HashSet<string> lacking = [.. Data.Loot.ContainerClasses.Where(LootSocketClasses.LacksPlaces).Select(type => type.Container.Class)];
            return lacking.Count > 0 && Map.LootSockets.Any(socket => LootSocketClasses.Candidates(Data.Loot, socket, Map.LootSocketMeshes).Any(candidate => lacking.Contains(candidate.Class)));
        }
    }

    /// <summary>Whether no wind blows on the Frigate of a raid under a map condition, because the game data is older than its wind.</summary>
    /// <param name="condition">The map condition, or null for a regular raid.</param>
    /// <returns>True when a Frigate comes to the map without its wind.</returns>
    public bool LacksFrigateWind(RoundConfiguration? condition) => !Map.FrigatePoses.IsEmpty && condition is { Frigate.Winds: null };

    /// <summary>Whether the Frigate of a raid under a map condition leaves no hole in the clouds, because the game data is older than that.</summary>
    /// <param name="condition">The map condition, or null for a regular raid.</param>
    /// <returns>True when a Frigate comes to the map without it.</returns>
    public bool LacksFrigateCloudHole(RoundConfiguration? condition) => !Map.FrigatePoses.IsEmpty && condition is { Frigate.CloudHole: null };

    /// <summary>Whether the Frigate of a raid under a map condition comes without its power cores, because the game data is older than those.</summary>
    /// <param name="condition">The map condition, or null for a regular raid.</param>
    /// <returns>True when a Frigate comes to the map without them.</returns>
    public bool LacksFrigateDevices(RoundConfiguration? condition) => !Map.FrigatePoses.IsEmpty && condition is { Frigate.Devices: null };

    /// <summary>Whether the panels and sealed doors aboard the Frigate of a raid under a map condition stay shut, because the game data is older than their weak points.</summary>
    /// <param name="condition">The map condition, or null for a regular raid.</param>
    /// <returns>True when a Frigate comes to the map without the weak points alone.</returns>
    public bool LacksFrigateWeakPoints(RoundConfiguration? condition) => !Map.FrigatePoses.IsEmpty && condition is { Frigate.Devices.WeakPoints: null };

    /// <summary>Whether nobody can search the containers aboard the Frigate of a raid under a map condition, because the game data is older than them.</summary>
    /// <param name="condition">The map condition, or null for a regular raid.</param>
    /// <returns>True when a Frigate comes to the map without them.</returns>
    public bool LacksFrigateContainers(RoundConfiguration? condition) => !Map.FrigatePoses.IsEmpty && condition is { Frigate.Containers: null };

    // The ways of walking an ARC learned; null for one that is to walk by its profile, and where the game data does not hold them.
    private static ArcTrainedGaits? GaitsOf(GameDataSet data, ArcClass arc, ArcProfile profile, Func<ArcTrainedWalk, float[]>? weights) =>
        profile.Movement is ArcWalkingProfile { Trained: true } && weights is not null && data.ArcWalkers.ByClass.GetValueOrDefault(arc.Class.Class) is { } walker
            ? ArcTrainedGaits.Of(walker, data.ArcTrainedWalks.ByClass[arc.Class.Class].Select(walk => new ArcTrainedStep(walk, new ArcWalkNetwork(walk, weights(walk)))))
            : null;

    // An ARC that walks on its legs is too wide for the ways of a smaller one.
    private static bool CanWalk(GameDataSet data, MapData map, ArcClass arc, ArcWalkingProfile profile)
    {
        if (data.ArcWalkers.ByClass.GetValueOrDefault(arc.Class.Class) is not { } walker || !map.GroundNavigation.Meshes.Any(mesh => mesh.Agent.Name == arc.GroundAgent))
        {
            return false;
        }

        // A walk that does not fit its legs is refused here, not when the first one spawns.
        _ = ArcWalking.RigOf(profile, walker, null, null);
        if (profile.Head is { } head)
        {
            _ = new ArcHead(head, walker, 0);
        }

        return true;
    }

    /// <summary>Where the map's bushes and tree canopies block AI sight (positions from the game data).</summary>
    public MapVisibilityBlockers VisibilityBlockers => Map.VisibilityBlockers;

    /// <summary>The size of the visibility blockers (operator content).</summary>
    public VisibilityBlockerRadii VisibilityBlockerRadii { get; }

    /// <summary>A Raider's base vitals, from the game data's player health table.</summary>
    public PlayerBaseVitals PlayerVitals { get; }

    /// <summary>How players take damage where the game data does not say (operator content).</summary>
    public PlayerDamageRules PlayerDamage { get; }

    /// <summary>The downed and death rules the game files do not hold (operator content).</summary>
    public PlayerDownedSettings PlayerDowned { get; }

    /// <summary>How a downed raider's flare flies.</summary>
    public DownedFlareFlight DownedFlare { get; }

    /// <summary>The rules of the objects raiders carry (operator content).</summary>
    public CarryingRules Carrying { get; }

    /// <summary>The rules of the mines raiders put down (operator content).</summary>
    public MineRules Mines { get; }

    /// <summary>What the strong wind of a storm leaves ARCs of their senses (operator content).</summary>
    public StormSenses StormSenses { get; }

    /// <summary>How hard the Bull Rush skill pushes (operator content).</summary>
    public BullRushRules BullRush { get; }

    /// <summary>Server-side tunables for augment skills (operator content).</summary>
    public AugmentSkillRules AugmentSkills { get; }

    /// <summary>What using the Grappling Hook costs (operator content).</summary>
    public GrapplingHookRules GrapplingHook { get; }

    /// <summary>What the game's files leave open about the missiles throwables send at ARCs (operator content).</summary>
    public ThrownMissileRules ThrownMissiles { get; }

    /// <summary>What the raids show of the distant ARC activity (operator content).</summary>
    public DistantLandingRules DistantLandings { get; }

    /// <summary>The rules of the capsules of MultiProbe extraction points (operator content).</summary>
    public ExtractionCapsuleRules ExtractionCapsules { get; }

    /// <summary>The rules of the Hidden Bunker (operator content).</summary>
    public HiddenBunkerRules HiddenBunker { get; }

    /// <summary>The rules of the extractors ARCs bring down (operator content).</summary>
    public LandedExtractorRules LandedExtractors { get; }

    /// <summary>The rules of the ARC Probes that land or lie crashed (operator content).</summary>
    public ArcProbeRules ArcProbes { get; }

    /// <summary>The rules of the Emperor Beacons and their panels (operator content).</summary>
    public EmperorBeaconRules EmperorBeacons { get; }

    /// <summary>The rules of the flash freezes (operator content).</summary>
    public FlashFreezeRules FlashFreezes { get; }

    /// <summary>The rules of the bridges that raiders move with levers (operator content).</summary>
    public BridgeRules Bridges { get; }

    /// <summary>The rules of a new player's first raid (operator content).</summary>
    public OnboardingRules Onboarding { get; }

    /// <summary>How a hit on a player's capsule lands: its zone and the zone's damage multiplier.</summary>
    public PlayerHitZones PlayerHitZones { get; }

    /// <summary>The plain raid values of the Host's configuration.</summary>
    public RaidSettings Settings { get; }

    /// <summary>The emotes the characters play.</summary>
    public RaidEmotes Emotes { get; }

    /// <summary>What earns experience, and the assets clients know it by.</summary>
    public ExperienceData Experience { get; }

    /// <summary>The character skills the raids act on.</summary>
    public AppliedSkills Skills { get; }
}
