using System.Security.Cryptography;
using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Logging;
using Ares.Common.Maps;
using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Navigation;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Players;
using Ares.Raid.World.Plugins;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World;

/// <summary>
/// The raid of this server, on the map it runs: prepared by the first party's reservation, joined by later parties,
/// released when its reservations end. Players of the raid are welcomed to the map and get their actors after they
/// join it.
/// </summary>
public sealed class RaidWorlds : IWorldLifecycle, IRaidWorld
{
    private readonly Lock _lock = new();
    private readonly IReadOnlyList<WeightedLighting> _lightings;
    private readonly string? _lighting;
    private readonly Func<int> _random;
    private RaidWorld? _current;

    /// <summary>Creates the world host.</summary>
    /// <param name="gameData">The game data the server loaded at startup; every raid runs on it.</param>
    /// <param name="clock">Monotonic clock in seconds.</param>
    /// <param name="lighting">
    /// Lighting tag for every raid; null picks one by the authored weights, and so does a raid under a condition with its own
    /// lightings when this is none of them.
    /// </param>
    /// <param name="random">Random numbers from 0 to 2^31 - 2 (seeds, lighting); a secure generator by default.</param>
    /// <param name="lootRules">How each raid picks the sockets that get a container; the map's rules with the content's spawn settings (<see cref="LootSpawnRules.Of"/>) by default.</param>
    /// <param name="collision">The map's static collision, or null when the operator has none; each raid indexes it.</param>
    /// <param name="profile">Where the game loop's section times go; a private one by default.</param>
    /// <param name="condition">The map condition every raid is under, one of the game data's (<see cref="GameDataSet.MapConditions"/>); null for regular raids.</param>
    /// <param name="wallClock">The time of day in seconds, which goes on while the machine sleeps; the system's by default.</param>
    /// <param name="arrivals">The shapes of what comes down during raids, or null when the operator has none.</param>
    /// <param name="trees">Search trees built before, to share between world hosts, in place of <paramref name="collision"/> and <paramref name="arrivals"/>; null builds them.</param>
    /// <param name="plugins">The code of the plugins, which belongs to the raid of this server; none by default.</param>
    public RaidWorlds(RaidGameData gameData, Func<double> clock, string? lighting = null, Func<int>? random = null, LootSpawnRules? lootRules = null,
        MapCollision? collision = null, LoopProfile? profile = null, RoundConfiguration? condition = null, Func<double>? wallClock = null, MapCollision? arrivals = null,
        CollisionTrees? trees = null, RaidPlugins? plugins = null)
    {
        Plugins = plugins ?? new RaidPlugins([], new JsonEventLog(TextWriter.Null));
        WallClock = wallClock ?? (() => (DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds);
        Profile = profile ?? new LoopProfile();
        GameData = gameData ?? throw new ArgumentNullException(nameof(gameData));
        Clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _random = random ?? (() => RandomNumberGenerator.GetInt32(int.MaxValue));
        if (lighting is not null && !gameData.Map.SelectableLightings.Any(row => row.Tag == lighting))
        {
            throw new ArgumentException("Not a lighting of this map.", nameof(lighting));
        }

        Condition = condition;
        RoundConfiguration round = condition ?? gameData.Map.Rounds[0];
        _lightings = gameData.Map.LightingsOf(round);
        _lighting = lighting is not null && (!gameData.Map.HasRoundLightings(round) || _lightings.Any(choice => choice.Tag == lighting))
            ? lighting
            : null;
        Collision = trees ?? (collision is null ? null : new CollisionTrees(collision, arrivals is null ? null : ArrivalCollision.Without(arrivals, OtherShips(gameData.Data, condition))));
        LootRules = lootRules ?? LootSpawnRules.Of(gameData.Map, gameData.LootSpawn.Under(condition));
        ReplicationCatalog catalog = WorldImports.WithMapClasses(
            WorldImports.WithMeshClass(WorldImports.WithExtractionClasses(WorldImports.WithEmoteClasses(WorldImports.WithItemClasses(GameReplication.Catalog, gameData)))), gameData.Map);
        Imports = new WorldImports(catalog, gameData, condition, RaidWorld.BringsFlashFreezes(gameData, condition ?? gameData.Map.Rounds[0]));
        Replication = new ReplicationContext(
            catalog,
            [KnownEnums.NetRole, KnownEnums.GamePhase, KnownEnums.ViewTargetBlendFunction, DoorClasses.InteractionState,
                DoorClasses.ExploitPreventionAreaState, ExtractionClasses.StateEnum, KnownEnums.ItemContainerSoundState, KnownEnums.ItemEndUseReason,
                KnownEnums.ItemUseEffectPositionSource, KnownEnums.EmoteLocoMode, KnownEnums.EmoteQuickReplyState, KnownEnums.PingBroadcastType,
                KnownEnums.ExperienceRewardSource, KnownEnums.AnnouncementPriority, KnownEnums.TrialAnnouncementType, DownedProtocol.PlayerStateStatusEnum, HatchClasses.InteractionTypeEnum,
                HatchClasses.CollisionEnum, MultiProbeClasses.CapsuleStateEnum, MultiProbeClasses.DoorAnimationEnum, MultiProbeClasses.DirectionEnum,
                KnownEnums.FieldCraftingState, KnownEnums.SimpleAction, KnownEnums.PlayerAnimationEvent, KnownEnums.WorldItemTrigger,
                HiddenBunkerClasses.AntennaState, BunkerDownloadClasses.ConsoleState, Carryables.InteractionAccess, ExtractorClasses.StateEnum,
                PowerGeneratorClasses.SwitchStateEnum, PowerGeneratorClasses.EnabledStateEnum, HarvesterClasses.LootStateEnum,
                HarvesterCoreClasses.CoreStateEnum, HarvesterCoreClasses.BoxStateEnum, BeaconPanelClasses.StateEnum, EmperorBeaconClasses.BeaconStateEnum, EmperorBeaconClasses.DropStateEnum,
                PointOfInterestClasses.LootValueEnum, MovableBridgeClasses.StateEnum, SupplyDepotClasses.HatchEnum, LandedProbeClasses.StateEnum, StepOnMineClasses.StateEnum,
                IceBlockerClasses.StateEnum, IceBlockerClasses.CollisionEnum, IceBlockerClasses.HealthChangeEnum, SignalCircuitClasses.SignalStateEnum,
                JourneyProtocol.RelationEnum, JourneyProtocol.ExtractionPointEventEnum, JourneyProtocol.BodyLocationEnum, Noisemakers.StateEnum,
                ArcWorldHazards.MineStateEnum],
            Imports.Classes.ToDictionary(entry => entry.Value, entry => entry.Key));
        MapPaths paths = new(gameData.Map);
        UnlockKeys keys = new(gameData.Data.Items);
        Doors = new DoorCatalog(Replication, paths, gameData.Map, keys);
        Ladders = new LadderCatalog(Replication, paths, gameData.Map);
        Extraction = new ExtractionCatalog(Replication, paths, gameData.Map, gameData.Settings);
        Hatches = new HatchCatalog(Replication, paths, gameData.Map, keys);
        MultiProbes = new MultiProbeCatalog(Replication, paths, gameData.Map);
        HiddenBunker = HiddenBunkerCatalog.Of(Replication, paths, gameData.Map);
        BunkerDownloads = BunkerDownloadCatalog.Of(Replication, paths, gameData.Map);
        PowerCircuits = PowerCircuitCatalog.Of(Replication, paths, gameData.Map, keys);
        PowerGenerators = PowerGeneratorCatalog.Of(Replication, paths, gameData.Map);
        PowerStations = PowerStationCatalog.Of(Replication, paths, gameData.Map);
        SignalCircuits = SignalCircuitCatalog.Of(Replication, paths, gameData.Map);
        HarvesterLockers = HarvesterLockerCatalog.Of(Replication, paths, gameData.Map);
        HarvesterCore = HarvesterCoreCatalogs.Of(Replication, paths, gameData.Map);
        LandedExtractors = LandedExtractorCatalog.Of(Replication, gameData.Map);
        BeaconPanels = BeaconPanelCatalog.Of(Replication, gameData.Map);
        TowerBoxes = LaunchTowerBoxCatalog.Of(Replication, gameData.Map);
        FlashFreezes = FlashFreezeCatalog.Of(Replication, paths, gameData.Map);
        StormHuts = StormHutCatalog.Of(Replication, paths, gameData.Map);
        Ziplines = new ZiplineCatalog(Replication, paths, gameData.Map);
        ZiplineLaunchers = ZiplineLauncherCatalog.Of(Replication, paths, gameData.Map);
        Bridges = BridgeCatalog.Of(Replication, paths, gameData.Map);
        Lifts = LiftCatalog.Of(Replication, paths, gameData.Map);
        BridgeDecks = Bridges is null || Collision is null ? null : GroundDecks.Of(Collision.Map, new BridgeDevices(gameData.Map.Bridges), gameData.GroundMeshes);
        Landings = DistantLandingCatalog.Of(Replication, paths, gameData.Map);
        AreaLootValues = AreaLootValueCatalog.Of(Replication, paths, gameData.Map);
        Husks = HuskCatalog.Of(Replication, paths, gameData.Map);
        FrigateContainers = FrigateContainerCatalog.Of(Replication, paths, gameData.Map, round);
        SupplyDepots = SupplyDepotCatalog.Of(Replication, paths, gameData.Map);
        QuestObjects = new QuestObjectCatalog(Replication, paths, gameData.Map, gameData.QuestTargets);
        BirdFlocks = BirdFlockCatalog.Of(Replication, paths, gameData.Map);
        IceBlockers = IceBlockerCatalog.Of(Replication, paths, gameData.Map);
        FrigateDevices = FrigateDeviceCatalog.Of(Replication, paths, gameData.Map, round);
        FrigateWeakPoints = FrigateWeakPointCatalog.Of(Replication, paths, gameData.Map, round);
        MapPickups = new MapPickupCatalog(paths, gameData.Map);
        RoofRaider = RoofRaiderCatalog.Of(Replication, paths, gameData.Map);
    }

    /// <summary>Where the game loop's section times go.</summary>
    public LoopProfile Profile { get; }

    internal RaidPlugins Plugins { get; }

    /// <summary>The prepared raid, if any.</summary>
    public RaidWorld? Current
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    /// <summary>The map condition every raid is under, or null for regular raids.</summary>
    internal RoundConfiguration? Condition { get; }

    internal Func<double> Clock { get; }

    internal Func<double> WallClock { get; }

    internal WorldImports Imports { get; }

    internal ReplicationContext Replication { get; }

    internal DoorCatalog Doors { get; }

    internal LadderCatalog Ladders { get; }

    internal HatchCatalog Hatches { get; }

    internal MultiProbeCatalog MultiProbes { get; }

    internal HiddenBunkerCatalog? HiddenBunker { get; }

    /// <summary>How clients get the consoles in the Hidden Bunker, or null on a map without them.</summary>
    internal BunkerDownloadCatalog? BunkerDownloads { get; }

    /// <summary>How clients get the devices of the map's power circuits, or null on a map without any.</summary>
    internal PowerCircuitCatalog? PowerCircuits { get; }

    /// <summary>How clients get the map's generators, or null on a map without any.</summary>
    internal PowerGeneratorCatalog? PowerGenerators { get; }

    /// <summary>How clients get the map's power stations, or null on a map without any.</summary>
    internal PowerStationCatalog? PowerStations { get; }

    /// <summary>How clients get the map's signal drop zone circuits, or null on a map without any.</summary>
    internal SignalCircuitCatalog? SignalCircuits { get; }

    /// <summary>How clients get the lockers in the map's Harvesters, or null on a map without any.</summary>
    internal HarvesterLockerCatalog? HarvesterLockers { get; }

    /// <summary>How clients get the core of the map's Harvester, its boxes and its weak points, or null on a map without one.</summary>
    internal HarvesterCoreCatalogs? HarvesterCore { get; }

    /// <summary>How clients get the extractors ARCs bring down, or null on a map none lands on.</summary>
    internal LandedExtractorCatalog? LandedExtractors { get; }

    /// <summary>How clients get the panels with an Emperor Beacon, or null on a map without any.</summary>
    internal BeaconPanelCatalog? BeaconPanels { get; }

    /// <summary>How clients get the boxes on the launch towers, or null on a map without any.</summary>
    internal LaunchTowerBoxCatalog? TowerBoxes { get; }

    /// <summary>How clients get the wrecks of ARCs the map places, or null on a map without any.</summary>
    internal HuskCatalog? Husks { get; }

    /// <summary>How clients get the loot containers aboard the Frigate, or null without a Frigate.</summary>
    internal FrigateContainerCatalog? FrigateContainers { get; }

    /// <summary>How clients get the map's supply depots, or null on a map without any.</summary>
    internal SupplyDepotCatalog? SupplyDepots { get; }

    /// <summary>How clients get the map's flocks of birds, or null on a map without any.</summary>
    internal BirdFlockCatalog? BirdFlocks { get; }

    /// <summary>How clients get the map's flash freezes, or null on a map without any.</summary>
    internal FlashFreezeCatalog? FlashFreezes { get; }

    /// <summary>How clients get the lamps on the map's Storm Huts, or null on a map without any.</summary>
    internal StormHutCatalog? StormHuts { get; }

    internal ZiplineCatalog Ziplines { get; }

    /// <summary>The pickups that are part of the map's levels.</summary>
    internal MapPickupCatalog MapPickups { get; }

    /// <summary>How clients get the raider on the roof, or null on a map without one.</summary>
    internal RoofRaiderCatalog? RoofRaider { get; }

    /// <summary>How clients get the objects the map places for quests.</summary>
    internal QuestObjectCatalog QuestObjects { get; }

    /// <summary>How clients get the map's zipline launchers, or null on a map without any.</summary>
    internal ZiplineLauncherCatalog? ZiplineLaunchers { get; }

    /// <summary>How clients get the map's bridges that move and their levers, or null on a map without any.</summary>
    internal BridgeCatalog? Bridges { get; }

    /// <summary>How clients get the map's lifts with their buttons, or null on a map without any.</summary>
    internal LiftCatalog? Lifts { get; }

    /// <summary>How clients get the map's walls of ice, or null on a map without any.</summary>
    internal IceBlockerCatalog? IceBlockers { get; }

    /// <summary>How clients get the power cores aboard the Frigate, or null without the ship.</summary>
    internal FrigateDeviceCatalog? FrigateDevices { get; }

    /// <summary>How clients get the weak points aboard the Frigate, or null without the ship.</summary>
    internal FrigateWeakPointCatalog? FrigateWeakPoints { get; }

    /// <summary>Where those bridges lie on the ground of each body size, or null without them or without the map's collision.</summary>
    internal IReadOnlyDictionary<string, GroundDecks>? BridgeDecks { get; }

    internal DistantLandingCatalog? Landings { get; }

    /// <summary>How clients get the loot values a raid draws for areas, or null on a map whose loot values are the same in every raid.</summary>
    internal AreaLootValueCatalog? AreaLootValues { get; }

    internal ExtractionCatalog Extraction { get; }

    /// <summary>The map's collision with its search trees, which take the longest of what a raid needs: built here, before the first reservation.</summary>
    internal CollisionTrees? Collision { get; }

    /// <summary>The game data the server loaded at startup.</summary>
    public RaidGameData GameData { get; }

    internal LootSpawnRules LootRules { get; }

    /// <inheritdoc />
    public void Prepare(string matchId, IReadOnlyList<long> players, IReadOnlyList<PlayerLoadout>? loadouts = null, IReadOnlyList<CompactPlayerProfile>? profiles = null,
        IReadOnlyList<PlayerAppearance>? appearances = null)
    {
        ArgumentNullException.ThrowIfNull(matchId);
        (IReadOnlyList<PlayerLoadout> snapshots, IReadOnlyList<CompactPlayerProfile> profileSnapshots, IReadOnlyList<PlayerAppearance>? looks) =
            Party(players, loadouts, profiles, appearances);
        lock (_lock)
        {
            if (_current is { } current)
            {
                if (current.MatchId != matchId || !current.HasParty(players, snapshots, profileSnapshots))
                {
                    throw new WorldPreparationException("Another reservation owns this server");
                }

                // A repeated reservation carries the party's current looks.
                foreach (PlayerAppearance look in looks ?? [])
                {
                    current.UpdateAppearance(look);
                }

                return;
            }

            int seed = _random();
            RaidWorld raid = new(this, matchId, seed, _lighting ?? (_lightings.Count == 0 ? null : PickLighting(_random())));
            raid.AddParty(players, snapshots, profileSnapshots, looks);
            _current = raid;
        }
    }

    /// <inheritdoc />
    public void Join(string matchId, IReadOnlyList<long> players, IReadOnlyList<PlayerLoadout>? loadouts = null, IReadOnlyList<CompactPlayerProfile>? profiles = null,
        IReadOnlyList<PlayerAppearance>? appearances = null)
    {
        ArgumentNullException.ThrowIfNull(matchId);
        (IReadOnlyList<PlayerLoadout> snapshots, IReadOnlyList<CompactPlayerProfile> profileSnapshots, IReadOnlyList<PlayerAppearance>? looks) =
            Party(players, loadouts, profiles, appearances);
        lock (_lock)
        {
            if (_current is not { Ended: false } current || current.MatchId != matchId)
            {
                throw new WorldPreparationException("The raid is not running");
            }

            current.AddParty(players, snapshots, profileSnapshots, looks);
        }
    }

    /// <inheritdoc />
    public bool UpdateAppearance(string matchId, PlayerAppearance appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        lock (_lock)
        {
            return _current?.MatchId == matchId && _current.UpdateAppearance(appearance);
        }
    }

    /// <inheritdoc />
    public void Leave(string matchId, IReadOnlyList<long> players)
    {
        ArgumentNullException.ThrowIfNull(players);
        lock (_lock)
        {
            if (_current?.MatchId != matchId)
            {
                return;
            }

            foreach (long id in players)
            {
                _current.Player(id)?.Leave();
            }
        }
    }

    /// <inheritdoc />
    public void Release(string matchId)
    {
        lock (_lock)
        {
            if (_current?.MatchId == matchId)
            {
                _current = null;
            }
        }
    }

    /// <inheritdoc />
    public bool AcceptingPlayers(string matchId)
    {
        lock (_lock)
        {
            return _current is { Ended: false } current && current.MatchId == matchId;
        }
    }

    /// <inheritdoc />
    public bool HasLeft(string matchId, long player)
    {
        lock (_lock)
        {
            return _current?.MatchId == matchId && _current.Player(player) is { Left: true };
        }
    }

    /// <inheritdoc />
    public bool HasFinalResult(string matchId, long player)
    {
        lock (_lock)
        {
            return _current?.MatchId == matchId && _current.Player(player) is { Left: true } member && _current.HasFinalResult(member);
        }
    }

    /// <inheritdoc />
    public PlayerRaidEnd? Result(string matchId, long player)
    {
        lock (_lock)
        {
            return _current?.MatchId == matchId && _current.Player(player) is { Left: true } member ? member.End : null;
        }
    }

    /// <inheritdoc />
    public ControlWelcome? WelcomeFor(SessionPrincipal principal) => Raid(principal)?.Raid.Welcome;

    /// <inheritdoc />
    public void Tick(double now) => Current?.Tick(now);

    /// <inheritdoc />
    public IPlayerChannels StartPlayer(SessionPrincipal principal, PlayerLogin login, ChannelIo io)
    {
        ArgumentNullException.ThrowIfNull(login);
        (RaidWorld raid, RaidPlayer member) = Raid(principal) ?? throw new InvalidPacketException("The player has left the raid");
        SpawnPlacement spawn = member.Spawn;
        Vector3D location = spawn.Location;
        Rotator rotation = new(0, spawn.Yaw, 0);
        bool reconnecting = member is { Connected: true, Motion: not null };
        if (member is { Connected: true, Motion: { } lastMotion })
        {
            // Motion reports feet; the pawn actor spawns at the capsule centre.
            location = lastMotion.Motion.Position with { Z = lastMotion.Motion.Position.Z + PlayerStartCapsule.Group.HalfHeight };
            rotation = new Rotator(0, lastMotion.Motion.Yaw is { } facing ? double.RadiansToDegrees(facing) : spawn.Yaw, 0);
        }

        WorldPlayer worldPlayer = raid.State.PlayerFor(principal, login.UniqueId, location, rotation, member.Inventory, member.Party);
        if (reconnecting)
        {
            raid.State.UpdatePawnSpawn(worldPlayer, location, rotation);
        }

        PlayerChannels channels = new(raid, member, worldPlayer, login);
        member.NewClient();
        channels.Start(io);
        member.Connect();
        return channels;
    }

    // A party's players, leader first, with their frozen loadouts, profiles and looks.
    private static (IReadOnlyList<PlayerLoadout> Loadouts, IReadOnlyList<CompactPlayerProfile> Profiles, IReadOnlyList<PlayerAppearance>? Appearances) Party(
        IReadOnlyList<long> players, IReadOnlyList<PlayerLoadout>? loadouts, IReadOnlyList<CompactPlayerProfile>? profiles,
        IReadOnlyList<PlayerAppearance>? appearances)
    {
        ArgumentNullException.ThrowIfNull(players);
        if (players.Count == 0 || players.Any(player => player <= 0) || players.Distinct().Count() != players.Count)
        {
            throw new WorldPreparationException("A party needs distinct players");
        }

        try
        {
            return (InventorySnapshots.ForPlayers(players, loadouts), SquadProfiles.ForPlayers(players, profiles), PlayerAppearances.ForPlayers(players, appearances));
        }
        catch (InvalidDataException error)
        {
            throw new WorldPreparationException(error.Message);
        }
    }

    // The raid and the principal's player in it, or null when the raid is gone or the player has left.
    private (RaidWorld Raid, RaidPlayer Player)? Raid(SessionPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        RaidWorld? raid = Current;
        if (raid is null)
        {
            return null;
        }

        RaidPlayer member = raid.MatchId == principal.MatchId && raid.Player(principal.UserId) is { } player
            ? player
            : throw new InvalidPacketException("Player does not own this raid");
        return member.Left || member.Departed || member.Vitals.IsDead ? null : (raid, member);
    }

    // The levels of the Frigates that never come to the raids of this server: their shapes are large.
    private static HashSet<string> OtherShips(GameDataSet data, RoundConfiguration? condition) =>
        [.. data.MapConditions.Values.Select(round => round.Frigate?.Level).OfType<string>().Where(level => level != condition?.Frigate?.Level)];

    // A weighted pick among the lightings a raid can have.
    private string PickLighting(int random)
    {
        double point = random / (double)int.MaxValue * _lightings.Sum(choice => choice.Weight);
        foreach (WeightedLighting choice in _lightings)
        {
            if (point < choice.Weight)
            {
                return choice.Tag;
            }

            point -= choice.Weight;
        }

        return _lightings[^1].Tag;
    }
}
