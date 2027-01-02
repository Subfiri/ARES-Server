using System.Collections.Immutable;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Experience;
using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>
/// The game data a server runs on, loaded once at startup into an immutable object graph: the item catalogue and menu
/// items, the world item list, loot and movement definitions, the network tag list, the ARC damage models and weapons, what ARC spawners
/// spawn, the cosmetic items, the raider's health settings, the emotes, the character skills, each map's data, and
/// <see cref="GameNames"/> resolved against them. Pass the instance to what needs it; there is no global one.
/// </summary>
public sealed class GameDataSet
{
    private readonly Dictionary<string, MapData> _maps;

    private GameDataSet(GameDataContent content, string? source)
    {
        ArgumentNullException.ThrowIfNull(content);
        Source = source;
        Items = new ItemCatalog(content);
        Menu = new MenuItemTables(content, Items);
        WorldItems = new WorldItemClasses(content.WorldItemList);
        Loot = new LootData(content);
        Movement = new MovementTuning(content);
        GameplayTags = new GameplayTagTable(content.GameplayTags);
        ArcDamage = new ArcDamageModels(content);
        Cosmetics = new CosmeticCatalog(content);
        ArcWeapons = new ArcWeapons(content, ArcDamage);
        ArcExplosions = new ArcExplosionSets(content.ArcExplosions, ArcDamage);
        ArcFlames = new ArcFlameSets(content.ArcFlames, ArcDamage);
        ArcLasers = new ArcLaserSets(content.ArcLasers, ArcDamage);
        ArcRams = new ArcRamSets(content.ArcRams, ArcDamage);
        ArcJumps = new ArcJumpSets(content.ArcJumps, ArcDamage);
        ArcShrapnel = new ArcShrapnelSets(content.ArcShrapnel, ArcDamage);
        ArcHazards = new ArcHazardSets(content.ArcHazards, ArcDamage);
        ArcWalkers = new ArcWalkers(content.ArcWalkers, ArcDamage.ByClass);
        ArcTrainedWalks = new ArcTrainedWalks(content.ArcTrainedWalks, ArcWalkers);
        EnemyTables = ArcSpawnTables.EnemyTables(content);
        ArcSpawnCosts = ArcSpawnTables.Costs(content);
        PlayerHealth = Checked(content.PlayerHealth);
        PlayerDowned = PlayerDownedData.Checked(content.PlayerDowned, Items);
        Emotes = new EmoteCatalog(content);
        ItemSkins = new ItemSkinCatalog(content.ItemSkins, Items);
        Experience = content.Experience;
        Skills = new CharacterSkillCatalog(content);
        Carryables = [.. GameDataIndex.Unique(content.Carryables.Select(carryable => (carryable.Class, carryable)), "class of carried objects", StringComparer.Ordinal).Values];
        CrashedArcs = GameDataIndex.Unique(content.CrashedArcs.Select(arc => (arc.Husk.Class, arc)), "class of crashed ARCs", StringComparer.Ordinal);
        LandedProbes = GameDataIndex.Unique(content.LandedProbes.Select(probe => (probe.Probe.Husk.Class, probe)), "class of landed ARC Probes", StringComparer.Ordinal);
        BuriedLoot = content.BuriedLoot;
        PingInfos = GameDataIndex.Unique(content.PingInfos.Select(info => (info.Class, info)), "class with ping information", StringComparer.Ordinal);
        ItemPingInfos = GameDataIndex.Unique(content.ItemPingInfos.Select(info => (info.AssetId, info)), "item with ping information");
        QuestTargets = new QuestTargets(content);
        Maps = [.. content.Maps.Select(map => new MapData(map)).OrderBy(map => map.WorldName, StringComparer.Ordinal)];
        LeftOutMaps = content.LeftOutMaps;
        OtherMaps = content.OtherMaps;
        RaidMaps = content.RaidMaps;
        _ = GameDataIndex.Unique(RaidMaps.Select(map => (map.World, map)), "raid map", StringComparer.Ordinal);
        _ = GameDataIndex.Unique(RaidMaps.Select(map => (map.Scenario, map)), "scenario", StringComparer.Ordinal);
        MapConditions = GameDataIndex.Unique(content.MapConditions.Select(condition => (condition.Key, condition)), "map condition", StringComparer.Ordinal);
        _maps = GameDataIndex.Unique(Maps.Select(map => (map.WorldName, map)), "map", StringComparer.Ordinal);
        Names = new ResolvedGameNames(this);
    }

    /// <summary>Full path of the game data directory the data was loaded from; null for data made in memory.</summary>
    public string? Source { get; }

    /// <summary>The usable-item catalogue and its class tables.</summary>
    public ItemCatalog Items { get; }

    /// <summary>The classes of objects raiders carry in their hands.</summary>
    public ImmutableArray<CarryableDefinition> Carryables { get; }

    /// <summary>The kinds of ARCs that lie crashed on the maps, by class; none in game data older than them.</summary>
    public IReadOnlyDictionary<string, CrashedArc> CrashedArcs { get; }

    /// <summary>The kinds of ARC Probes that land during raids, by class; none in game data without map conditions that is older than them.</summary>
    public IReadOnlyDictionary<string, LandedProbe> LandedProbes { get; }

    /// <summary>The loot that lies buried on the maps, its mine and the metal detectors; null in game data older than them.</summary>
    public BuriedLoot? BuriedLoot { get; }

    /// <summary>What a ping on an object shows, by the object's class.</summary>
    public IReadOnlyDictionary<string, PingInfo> PingInfos { get; }

    /// <summary>What a ping on an item shows, by the item's asset id.</summary>
    public IReadOnlyDictionary<long, ItemPingInfo> ItemPingInfos { get; }

    /// <summary>What the numbers in the goals of quests stand for.</summary>
    public QuestTargets QuestTargets { get; }

    /// <summary>The menu item tables.</summary>
    public MenuItemTables Menu { get; }

    /// <summary>The world item class list.</summary>
    public WorldItemClasses WorldItems { get; }

    /// <summary>The loot definitions.</summary>
    public LootData Loot { get; }

    /// <summary>The movement tuning.</summary>
    public MovementTuning Movement { get; }

    /// <summary>The game's network tag list.</summary>
    public GameplayTagTable GameplayTags { get; }

    /// <summary>The damage models of the ARCs.</summary>
    public ArcDamageModels ArcDamage { get; }

    /// <summary>The cosmetic items: the customization trees and the net registry of skin selections.</summary>
    public CosmeticCatalog Cosmetics { get; }

    /// <summary>The skins of items, which stencils give.</summary>
    public ItemSkinCatalog ItemSkins { get; }

    /// <summary>The weapons of the ARCs.</summary>
    public ArcWeapons ArcWeapons { get; }

    /// <summary>The explosions of the ARCs.</summary>
    public ArcExplosionSets ArcExplosions { get; }

    /// <summary>The flamethrowers of the ARCs.</summary>
    public ArcFlameSets ArcFlames { get; }

    /// <summary>The lasers of the ARCs.</summary>
    public ArcLaserSets ArcLasers { get; }

    /// <summary>The rams of the ARCs.</summary>
    public ArcRamSets ArcRams { get; }

    /// <summary>The jumps of the ARCs.</summary>
    public ArcJumpSets ArcJumps { get; }

    /// <summary>The shrapnel blasts of the ARCs.</summary>
    public ArcShrapnelSets ArcShrapnel { get; }

    /// <summary>The mines, lightning trails and other hazards of the ARCs that land.</summary>
    public ArcHazardSets ArcHazards { get; }

    /// <summary>The bodies of the ARCs that walk on legs.</summary>
    public ArcWalkers ArcWalkers { get; }

    /// <summary>The ways of walking the ARCs learned.</summary>
    public ArcTrainedWalks ArcTrainedWalks { get; }

    /// <summary>What the ARC spawners can spawn, by the table's name.</summary>
    public IReadOnlyDictionary<string, EnemyTable> EnemyTables { get; }

    /// <summary>What an ARC takes of a raid's spawn budget, by ARC class path (<see cref="ArcDamageModel.ArcClass"/>).</summary>
    public IReadOnlyDictionary<string, int> ArcSpawnCosts { get; }

    /// <summary>The raider character's health settings: health, downed health, bone damage modifiers and armor zones.</summary>
    public PlayerHealthDefinition PlayerHealth { get; }

    /// <summary>
    /// The raider character's downed and death settings: revive time, the bleed, movement bleed, downed status and bleed
    /// block effects, death item transforms and the items destroyed with their owner.
    /// </summary>
    public PlayerDownedDefinition PlayerDowned { get; }

    /// <summary>The emotes and the character's default emote lists.</summary>
    public EmoteCatalog Emotes { get; }

    /// <summary>The experience item and categories.</summary>
    public ExperienceAssets Experience { get; }

    /// <summary>The character skills.</summary>
    public CharacterSkillCatalog Skills { get; }

    /// <summary>The data of every loaded map, ordered by world name.</summary>
    public ImmutableArray<MapData> Maps { get; }

    /// <summary>
    /// World names of the maps that were not loaded: those of the game data left out (<see cref="LeftOutMaps"/>), and the
    /// raid maps it does not have. A name in the content that no loaded map knows may belong to one of them.
    /// </summary>
    public ImmutableArray<string> OtherMaps { get; }

    /// <summary>World names of the maps the game data has that were left out (<see cref="MapSelection"/>); nothing checked their files.</summary>
    public ImmutableArray<string> LeftOutMaps { get; }

    /// <summary>The raid maps of the game data, loaded or not, in <see cref="GameNames.Maps.All"/> order.</summary>
    public ImmutableArray<RaidMap> RaidMaps { get; }

    /// <summary>
    /// The map conditions of the game by <see cref="RoundConfiguration.Key"/>: the rules a raid under one takes instead of its
    /// map's regular ones (<see cref="MapData.Rounds"/>). Empty for game data without them.
    /// </summary>
    public IReadOnlyDictionary<string, RoundConfiguration> MapConditions { get; }

    /// <summary>The game names a server treats specially, resolved.</summary>
    public ResolvedGameNames Names { get; }

    /// <summary>Opens a game data directory, checks it and loads its tables.</summary>
    /// <param name="directory">The configured game data directory.</param>
    /// <param name="maps">The maps to load; every map by default.</param>
    /// <exception cref="GameDataException">
    /// The directory cannot be used (see <see cref="GameDataDirectory.Open"/>), a table is missing or malformed, the
    /// tables contradict each other, or a name of <see cref="GameNames"/> is missing; the message tells the operator why.
    /// </exception>
    public static GameDataSet Load(string directory, MapSelection? maps = null) => Load(GameDataDirectory.Open(directory), maps);

    /// <summary>Loads the tables of an opened game data directory.</summary>
    /// <param name="directory">The game data directory.</param>
    /// <param name="maps">The maps to load; every map by default.</param>
    /// <exception cref="GameDataException">See <see cref="Load(string, MapSelection)"/>.</exception>
    public static GameDataSet Load(GameDataDirectory directory, MapSelection? maps = null)
    {
        ArgumentNullException.ThrowIfNull(directory);
        return new GameDataSet(GameDataReader.Read(directory, maps ?? MapSelection.All), directory.FullPath);
    }

    /// <summary>Checks and indexes tables made in memory, for example the tiny made-up data of a logic test.</summary>
    /// <exception cref="GameDataException">The tables contradict each other, or a name of <see cref="GameNames"/> is missing.</exception>
    public static GameDataSet Create(GameDataContent content) => new(content, null);

    /// <summary>The data of a map.</summary>
    /// <param name="worldName">The map's world name, for example <see cref="GameNames.Maps.Dam"/>.</param>
    /// <exception cref="GameDataException">The game data has no such map.</exception>
    public MapData Map(string worldName) => _maps.TryGetValue(worldName, out MapData? map) ? map
        : throw new GameDataException($"The game data has no map '{worldName}'. Run the ARES-GameDataExtract of this ARES version again.");

    /// <summary>The data of a map, or null when the game data has no such map.</summary>
    /// <param name="worldName">The map's world name.</param>
    public MapData? FindMap(string worldName) => _maps.GetValueOrDefault(worldName);

    private static PlayerHealthDefinition Checked(PlayerHealthDefinition health)
    {
        bool valid = Positive(health.MaxHealth) && Positive(health.MaxDbnoHealth) && NonNegative(health.DefaultDamageMultiplier)
            && health.BoneModifiers.All(bone => NonNegative(bone.DamageMultiplier))
            && Distinct(health.BoneModifiers.Select(bone => bone.Bone)) && Distinct(health.BoneArmorZones.Select(bone => bone.Bone))
            && health.BoneArmorZones.All(bone => Enum.IsDefined(bone.Zone)) && Tree(health.Bones);
        return valid
            ? health
            : throw new GameDataException(
                $"Game data table {GameTables.PlayerHealth} needs a positive health and downed health, damage multipliers of zero or more, known armor zones, one entry per bone and a bone tree with its root first and every bone after its parent. Run the ARES-GameDataExtract of this ARES version again.");

        static bool Positive(double value) => double.IsFinite(value) && value > 0;

        static bool NonNegative(double value) => double.IsFinite(value) && value >= 0;

        static bool Distinct(IEnumerable<string> bones)
        {
            string[] all = [.. bones];
            return all.Distinct(StringComparer.OrdinalIgnoreCase).Count() == all.Length;
        }

        static bool Tree(IReadOnlyList<PlayerBone> bones)
        {
            HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < bones.Count; i++)
            {
                if ((bones[i].Parent is { } parent ? i == 0 || !seen.Contains(parent) : i != 0) || !seen.Add(bones[i].Name))
                {
                    return false;
                }
            }

            return bones.Count > 0;
        }
    }
}
