using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Quests;
using Ares.Raid.World.Replication;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World;

/// <summary>A prepared raid on the server's map: its seed, round, lighting, players, actors, doors, ladders, loot, loose items and ways out.</summary>
public sealed partial class RaidWorld
{
    // The player services' group in the loop profile.
    private const string PlayerProfileGroup = "player";

    // Height of a character's eyes above its location, in centimetres.
    private const double EyeHeight = 60;

    // How near a hatch, an elevator or an extractor a character may stand on it, in centimetres, and the vertical speed from
    // which it is in the air instead, in cm/s.
    private const double RaidActorReach = 800;
    private const double AirborneSpeed = 50;

    // How far around a hatch's place, in centimetres, no item starts to fall: it would end up inside the hatch.
    private const double HatchRadius = 220;

    private readonly Lock _lock = new();
    private readonly IReadOnlyList<PlayerStart> _starts;
    private readonly List<RaidPlayer> _players = [];

    // Every packet looks its player up several times.
    private readonly Dictionary<long, RaidPlayer> _playersById = [];
    private readonly List<ArcSpawnObserver> _observers = [];

    // The doors that are a metro station's shutdown barrier, each with its station.
    private readonly (int Door, int Station)[] _barriers;
    private bool _ticked;

    internal RaidWorld(RaidWorlds worlds, string matchId, int seed, string lighting)
    {
        MatchId = matchId;
        Seed = seed;
        GameData = worlds.GameData;
        Plugins = worlds.Plugins;
        MapData map = GameData.Map;
        RoundConfiguration round = worlds.Condition ?? map.Rounds[seed % map.Rounds.Length];
        (Ceasefire, PvE) = (round.ContentQuery.Matches([RoundConfigurationAssets.CeasefireContentTag]), round.PvE);
        Lighting = lighting;
        Welcome = new ControlWelcome(map.MapPackage, map.GameMode.GameModeClass, "");
        Frigate = RoundFrigate.Of(round, map.FrigatePoses, map.CellLevels, seed, map.LightingScenarios.Single(row => row.Tag == lighting).CloudBottom);
        LevelPackages = new HashSet<string>([map.MapPackage, .. map.StreamingCells, .. Frigate is null ? Array.Empty<string>() : [Frigate.LevelPackage]], StringComparer.Ordinal);
        (ActiveDataLayers, IReadOnlyList<string> loadedLayers) = DataLayerNames(map, lighting, round);
        DoorStates = new DoorStates(map.Doors, ActiveDataLayers) { InTheWay = InTheWay };
        Bunker = HiddenBunkerStates.Of(map.HiddenBunker, map.Doors, DoorStates, ActiveDataLayers, seed);
        BunkerCatalog = worlds.HiddenBunker;
        Downloads = BunkerDownloadStates.Of(map.HiddenBunker, ActiveDataLayers, Attended);
        DownloadCatalog = worlds.BunkerDownloads;
        CircuitCatalog = worlds.PowerCircuits;
        Circuits = PowerCircuitStates.Of(map.PowerCircuits, map.Doors, DoorStates, ActiveDataLayers, PayForSwitch);
        GeneratorCatalog = worlds.PowerGenerators;
        Generators = PowerGeneratorStates.Of(map.PowerGenerators, map.Doors, DoorStates, ActiveDataLayers, TakeForGenerator);
        PowerStationCatalog = worlds.PowerStations;
        PowerStations = PowerStationStates.Of(map.PowerStations, map.Doors, DoorStates, ActiveDataLayers, TakeForPowerStation);
        SignalCircuitCatalog = worlds.SignalCircuits;
        SignalCircuits = SignalCircuitStates.Of(map.SignalCircuits, map.Doors, DoorStates, ActiveDataLayers, TakeForSignalDropzone, seed);
        FlashFreezeCatalog = worlds.FlashFreezes;
        FlashFreezes = BringsFlashFreezes(GameData, round) ? new FlashFreezeStates(map.FlashFreezes!, GameData.FlashFreezes.WarningSeconds, map.Doors, DoorStates, seed) : null;
        _starts = Spawns.Eligible(map, round, ActiveDataLayers);
        if (_starts.Count == 0)
        {
            throw new WorldPreparationException("The round has no eligible player start");
        }

        Imports = worlds.Imports;
        Doors = worlds.Doors;
        ExploitAreas = new ExploitAreaStates(Doors.Areas, DoorStates, GameData.Settings.ExploitTrapResetSeconds, ActiveDataLayers);
        ExploitAreaFire = new ExploitAreaFire(Doors.Areas, ExploitAreas, GameData.Data.Names.ThermalDamageTag);
        Ladders = worlds.Ladders;
        Ziplines = worlds.Ziplines;
        LauncherCatalog = worlds.ZiplineLaunchers;
        Launchers = ZiplineLauncherStates.Of(map.ZiplineLaunchers, ActiveDataLayers);
        BridgeCatalog = worlds.Bridges;
        Bridges = BridgeStates.Of(map.Bridges, ActiveDataLayers, GameData.Bridges);
        LiftCatalog = worlds.Lifts;
        Lifts = LiftStates.Of(map.Lifts, ActiveDataLayers);
        FrigateCatalog = Frigate is null ? null : worlds.FrigateDevices;
        FrigateDoors = HangDoors(round.Frigate?.Doors);
        IceBlockerCatalog = worlds.IceBlockers;
        IceBlockers = IceBlockerCatalog is null ? null : new IceBlockerStates(map.IceBlockers, place => FlashFreezes?.Over(place) == true);
        Extraction = worlds.Extraction;
        ExtractionStates = new ExtractionStates(Extraction.Points, GameData.Settings);
        _barriers = [.. from door in Doors.Doors
                        let tag = map.Doors[door.Index].MetroTag
                        where tag is not null
                        from point in Extraction.Points
                        where point.Placement.MetroTag == tag
                        select (door.Index, point.Index)];
        Hatches = worlds.Hatches;
        HatchStates = new HatchStates(map.ExtractionHatch, GameData.Settings.HatchOpenSeconds, Hatches.Hatches.Count,
            round.ContentQuery.Matches([HatchClasses.ContentTag]));
        MultiProbes = worlds.MultiProbes;
        MultiProbeStates = new MultiProbeStates(GameData.ExtractionCapsules.Timed(map.MultiProbeModel), map.MultiProbes, seed, PlayersOutside)
        {
            Downed = player => Player(player)?.Vitals.IsDbno == true,
        };
        Clock = worlds.Clock;
        ClockPauses = new ClockPauses(worlds.WallClock);
        FramesSection = worlds.Profile.Section(PlayerProfileGroup, "frames");
        FamilySections = worlds.Profile.Sections(PlayerProfileGroup);
        Timer = new RaidTimer(round);
        StartedAt = Clock() - ElapsedAtStart;
        Shutdowns = new ExtractionPointShutdowns(Extraction.Points, ExtractionStates, Timer, round.FirstExtractionShutdown, seed, MultiProbeStates,
            round.ActiveExtractionPoints);
        LandingCatalog = worlds.Landings;
        Landings = new DistantLandings(LandingCatalog?.Placement, GameData.DistantLandings, seed, ElapsedAtStart);
        ShutdownSound = round.ExtractionShutdownSound is { } sound ? Imports.Sounds[sound] : 0;
        State = new WorldState(worlds.Replication, Imports, GameData, matchId, seed, Timer, worlds.Condition);
        ReplicationContext replication = worlds.Replication;
        SightBlockers = new VisibilityBlockerIndex(GameData.VisibilityBlockers, GameData.VisibilityBlockerRadii, ActiveDataLayers);
        LootSpawnRules lootRules = worlds.LootRules.ForRaid(round.ContentQuery, seed);
        LootValueAreas lootValues = new(lootRules.Areas);
        AreaLootValueCatalog = worlds.AreaLootValues;
        AreaLootValues = new AreaLootValues([.. lootRules.Areas.Where(area => area.DynamicLootValue)]);
        ExtractorCatalog = worlds.LandedExtractors;
        Extractors = LandedExtractorStates.Of(map.LandedExtractors, ActiveDataLayers, GameData.LandedExtractors.ShutdownSeconds, seed,
            (hatch, place, random) => FillHatch(hatch.LootType, ExtractorClasses.Extractor.Class, hatch.SlotCount, lootValues.At(place), random));
        BeaconPanelCatalog = worlds.BeaconPanels;
        BeaconPanels = BeaconPanelStates.Of(map.BeaconPanels, ActiveDataLayers, GameData.EmperorBeacons.ShutsWhenEmptied, seed,
            (container, place, random) => FillHatch(container.LootType, BeaconPanelClasses.Panel.Class, container.SlotCount, lootValues.At(place), random));
        TowerBoxCatalog = worlds.TowerBoxes;
        TowerBoxes = LaunchTowerBoxStates.Of(map.LaunchTowerBoxes, Generators is not null, seed,
            (container, place, random) => FillHatch(container.LootType, LaunchTowerBoxClasses.Box.Class, container.SlotCount, lootValues.At(place), random));
        FrigateContainerCatalog = worlds.FrigateContainers;
        FrigateContainers = FillFrigate(round.Frigate?.Containers, lootValues, seed);
        HuskCatalog = worlds.Husks;
        QuestObjects = worlds.QuestObjects;
        Husks = HuskStates.Of(map.Husks, ActiveDataLayers, seed,
            (husk, container, place, random) => FillHatch(container.LootType, husk.Class, container.SlotCount, lootValues.At(place), random));
        CrashedArcs = CrashedArcs.Of(GameData.Data.CrashedArcs, map, round.ContentQuery, ActiveDataLayers, seed,
            (wreck, container, place, random) => FillHatch(container.LootType, wreck.Class, container.SlotCount, lootValues.At(place), random));
        CrashedArcCatalog = CrashedArcs is null ? null : new CrashedArcCatalog(replication, CrashedArcs, GameData.QuestTargets);
        LandedProbes = GameData.ArcProbes.Landings
            ? LandedProbes.Of(GameData.Data.LandedProbes, map, round.ContentQuery, Timer, ActiveDataLayers, seed,
                (probe, container, place, random) => FillHatch(container.LootType, probe.Class, container.SlotCount, lootValues.At(place), random))
            : null;
        LandedProbeCatalog = LandedProbes is null ? null : new LandedProbeCatalog(replication, LandedProbes);
        BirdFlockCatalog = worlds.BirdFlocks;
        BirdFlocks = BirdFlockStates.Of(map.BirdFlocks, ActiveDataLayers);
        SupplyDepotCatalog = worlds.SupplyDepots;
        SupplyDepots = SupplyDepotStates.Of(map.SupplyDepots, ActiveDataLayers, GameData.Carrying.DepotsRefill, seed, TakeSupplies,
            (container, place, random) => FillHatch(container.LootType, SupplyDepotClasses.Blueprint, container.SlotCount, lootValues.At(place), random));
        BeaconDrops = new BeaconDrops(Beacons, seed, (beacon, random) =>
            FillHatch(beacon.Beacon.Drop.Container.LootType, beacon.Beacon.Drop.ActorClass, beacon.Beacon.Drop.Container.SlotCount, lootValues.At(beacon.Place.Location), random));
        LockerCatalog = worlds.HarvesterLockers;
        Lockers = HarvesterLockerStates.Of(map.Harvesters, ActiveDataLayers, seed,
            (locker, place, random) => FillHatch(locker.LootType, HarvesterClasses.LockerClass, locker.SlotCount, lootValues.At(place), random));
        CoreCatalogs = worlds.HarvesterCore;
        HarvesterCore = StartCore(map);
        CoreFire = HarvesterCore is { } core ? new HarvesterCoreFire(RaidHarvester(map)!.Core.Heat, core, GameData.Data.Names.ThermalDamageTag) : null;
        CoreLoot = FillCore(map, seed, lootValues);
        Collision = worlds.Collision is { } trees
            ? new CollisionWorld(trees, ActiveDataLayers,
                [.. MultiProbeStates.Arrivals, .. Extractors?.Arrivals ?? [], .. Frigate is null ? Array.Empty<Arrival>() : [ArrivalOf(Frigate)], .. CrashedArcs?.Arrivals ?? [],
                    .. LandedProbes?.Arrivals ?? []])
            {
                Air = GameData.AirNavigation,
                Blockers = SightBlockers,
                Doors = new DoorCollision(trees.Map, map.Doors, DoorStates, Bridges, IceBlockers, Lifts),
            }
            : null;
        Loot = new LootCatalog(GameData, replication, round.ContentQuery, ActiveDataLayers, seed, lootRules,
            Collision is null ? null : new LootVolumePlacer(Collision, GameData.GroundMeshes.GetValueOrDefault(GroundAgents.ExtraSmall)));
        LootStates = new LootStates(Loot, GameData.Items);
        Buried = new BuriedLootStates(Loot, LootStates);
        BuriedMines = new BuriedMines(GameData.Data.BuriedLoot?.Mine);
        BuriedMineBunches = new BuriedMineBunches(replication, BuriedMines);
        _traps = new Random(seed ^ TrapSeedSalt);
        BreachItems = new BreachItems(GameData.Data, GameData.BreachItems, seed);
        ulong lootEnd = Loot.Containers.Count == 0 ? 0 : Loot.Containers.Max(container => container.Components.Append(container.Guid).Max());
        Pickups = new WorldPickups(replication, State, GameData.Items, lootEnd + 2, Collision);

        // ARCs fly against the world without foliage: built now, while the raid is prepared, instead of at the first ARC's
        // spawn on the game loop.
        _ = Collision?.WithoutFoliage;
        Quests = new RaidQuests(GameData.QuestPlaces);
        Experience = new RaidExperience(GameData.Experience.Rules, Player, Clock);
        PlayerDamage = new PlayerDamageLog(Experience, CanHurt) { Taken = NoteDamage };
        Hazards = RoundHazards.Of(round, GameData, ActiveDataLayers, PlayerDamage, seed, FlashFreezes);
        Arcs = new WorldArcs(replication, Imports, GameData.ArcBuilds, GameData.ArcDamage, Collision, StartedAt, worlds.Profile)
        {
            Players = SensedPlayers,
            PlayerLocations = () => [.. PlayerLocations()],
            Dormancy = true,
            SightBlockers = SightBlockers,
            SmokeVolumes = () => Smoke.Active,
            SightScale = now => Hazards.Wind?.StrongAt(WorldSeconds(now)) == true ? GameData.StormSenses.Sight : 1,
            HearingScale = now => Hazards.Wind?.StrongAt(WorldSeconds(now)) == true ? GameData.StormSenses.Hearing : 1,
            GroundPaths = GameData.GroundPaths(worlds.BridgeDecks, Bridges is { } bridges ? bridges.IsFlat : null),
            BulletLanded = hit => ApplyArcBullet(hit),
            WorldStruck = HurtObjects,
            Blasted = BlastObjects,
            FlameLanded = ApplyArcFlame,
            GroundFireLanded = ApplyGroundFire,
            Blast = new ArcBlast(Collision, PlayerStartCapsule.Group),
            BlastLanded = hit => ApplyArcBlast(hit),
            RamLanded = hit => ApplyArcRam(hit),
            LaserLanded = ApplyArcLaser,
            BumpLanded = hit => ApplyArcBump(hit),
            BurnLanded = ApplyArcBurn,
            ThrowLanded = hit => PlayerOf(hit.Target)?.Shove(hit.Push),
            Grabs = new ArcGrabs(this),
            WreckLoot = new ArcWreckLoot(GameData.ArcLoot, seed),
            Damaged = ArcDamaged,
        };
        SightLines sight = new(Collision, SightBlockers, () => Smoke.Active);
        Population = new ArcPopulation(GameData.ArcPopulation.WithBudget(round.ArcBudgetFactor), round.ContentQuery, seed, Arcs, Collision,
            (place, player) => sight.Clearness(player with { Z = player.Z + EyeHeight }, place, 0) > 0);
        Flares = new WorldFlares(replication, State, GameData.DownedFlare, Collision, seed) { CharacterRoot = CharacterRoot };
        ArcProjectiles = new ProjectileClasses(GameData.Data.ArcWeapons, Imports, GameData.Data.ArcShrapnel);
        FirearmProjectiles = new ProjectileClasses(GameData.Data.Items.Firearms.Select(firearm => firearm.Projectile).OfType<FirearmProjectile>(), Imports);
        Rounds = new LaunchedRounds(Arcs, Collision, PlayerStartCapsule.Group, GameData.PlayerHitZones, SensedPlayers, ApplyRound);
        MeleeHits = new MeleeHits(this);
        Sprays = new HealingSprays(this);
        BulletHits.Sink = new ArcHitReactions(Arcs, GameData.BulletImpacts, Shooter, hit => ApplyPlayerBullet(hit)) { OtherHit = HitDevice, ArcHit = TagArcForShooter };
        LooseLoot = LooseLoot.Roll(GameData.LooseRolls, map.LooseItemSockets, lootRules, GameData.LootRules, ActiveDataLayers, seed, Collision,
            GameData.Items.PickupBodies);
        LooseLoot.Place(Pickups);
        Carryables = new WorldCarryables(GameData.Data.Carryables, GameData.Carrying, Collision) { Carrier = CarrierOf };
        PlaceCarryables(map, round, seed);
        CarryableBunches = new CarryableBunches(replication, State, Carryables);
        Mines = new WorldMines(Collision, GameData.Mines, MineVisitors, AreFriends, (from, to) => sight.Clearness(from, to, 0) > 0, Burst);
        SoundTraps = new WorldSoundTraps(MineVisitors, AreFriends, _soundTrapAlarms.Add, (from, to) => sight.Clearness(from, to, 0) > 0);
        RemoteFlareTraps = new WorldRemoteFlareTraps(AreFriends, DetonateRemoteFlareTrap);
        MineBunches = new MineBunches(replication, State, GameData.Data.Items.JumpMines,
            GameData.Items.Traits.All.Where(item => item.Trap is not null).Select(item => item.Trap!));
        TimedMines = new WorldTimedMines(BurstTimedMine);
        LaserTraps = new WorldLaserTraps(AreFriends, SpawnLaserTrapPayload, (from, to) => sight.Clearness(from, to, 0) > 0);
        PlacedZiplines = new WorldPlacedZiplines(ChannelLayout.MostPlacedZiplines);
        PlacedZiplineBunches = new PlacedZiplineBunches(replication, PlacedZiplines, GameData.Data.Items.DeployableZiplines);
        Barricades = new WorldBarricades(Collision, ChannelLayout.BarricadeChannels, AreFriends);
        BarricadeBunches = new BarricadeBunches(replication, State, GameData.Data.Items.Barricades);
        Grenades = new WorldGrenades(Collision, Detonate, (from, to, radius, owner) => HitBody(from, to, radius, owner),
            (from, to, radius, owner) => HitBody(from, to, radius, owner, foesOnly: true) is not null);
        GrenadeBunches = new GrenadeBunches(replication, State, GameData.Data.Items.Throwables.Where(WorldGrenades.IsSupported));
        TriggerNades = new WorldTriggerNades(DetonateTriggerNade);
        TetherBunches = new TetherLinkBunches(replication);
        Gas = new WorldGasClouds(Dose);
        DoorBlockers = new WorldDoorBlockers();
        EmperorBeaconExports beaconExports = new(GameData.Data.Items.EmperorBeacons);
        BeaconBunches = new BeaconBunches(replication, beaconExports, Beacons);
        BeaconDropBunches = new BeaconDropBunches(replication, beaconExports, Beacons);
        Channels = new ChannelLayout(Imports.GlobalActors.Count, Doors.Doors.Count, Ladders.Ladders.Count, Extraction.Points.Count, MaxPlayers, Doors.Areas.Count, Ziplines.Lines.Count,
            Hatches.Hatches.Count, MultiProbes.Consoles.Count, MultiProbes.Consoles.Count * MultiProbeStates.CapsulesPerPoint,
            Bunker is null ? 0 : Bunker.Antennas.Count + 1, Downloads?.Consoles.Count ?? 0, Circuits?.Count ?? 0,
            PlayerLandedExtractors.ChannelCount(Extractors?.Capacity ?? 0), Generators?.Count ?? 0, Lockers?.Count ?? 0,
            HarvesterCore?.Boxes ?? 0, HarvesterCore?.WeakPoints ?? 0, BeaconPanels?.Count ?? 0, TowerBoxes?.Count ?? 0, Husks?.Count ?? 0,
            FlashFreezes is null ? 0 : 1, FlashFreezes?.Lamps ?? 0, QuestObjects.Count, Launchers?.Count ?? 0,
            Bridges?.Devices.Bridges.Length ?? 0, Bridges?.Devices.Levers.Length ?? 0, SupplyDepots?.Count ?? 0, BirdFlocks?.Count ?? 0,
            CrashedArcs?.States.Count ?? 0, LandedProbes?.States.Count ?? 0, IceBlockers?.Count ?? 0, PowerStations?.Count ?? 0, SignalCircuits?.Count ?? 0, Lifts?.Lifts.Length ?? 0,
            Frigate?.CloudHole is null ? 0 : 1, FrigateCatalog?.Count ?? 0, FrigateContainers?.Count ?? 0);
        CloudHoleBunches = Frigate?.CloudHole is { } hole ? new CloudHoleBunches(replication, hole) : null;
        Debris = new FallingDebris(Beacons, Collision, Channels.BeaconDebris.Count, GameData.EmperorBeacons.DebrisHeight, seed, (debris, place, random) =>
            debris.Container is { } container ? FillHatch(container.LootType, debris.ActorClass, container.SlotCount, lootValues.At(place), random) : []);
        DebrisBunches = new DebrisBunches(replication, beaconExports, Debris);

        // The map places its playable area inactive. Each client puts up the area's invisible walls once it is active.
        PlayableArea = new StaticWorldActor(ChannelLayout.PlayableArea, Imports.PlayableAreaGuid, ClassPaths.PlayableAreaLimiter,
            [replication.Encode(ClassPaths.PlayableAreaLimiter, new Dictionary<string, object?>
            {
                [PropertyNames.Role] = (ulong)NetRole.Authority,
                [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
                [PropertyNames.PlayableAreaActive] = true,
            })]);
        StaticActors =
        [
            new StaticWorldActor(ChannelLayout.LevelScript, Imports.LevelScriptGuid, map.World.LevelScriptClass, [replication.Encode(ClassPaths.PioneerLevelScript, new Dictionary<string, object?>
            {
                [PropertyNames.Role] = (ulong)NetRole.Authority,
                [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
                [PropertyNames.SelectedLighting] = new GameplayTag(lighting),
            })]),
            DataLayers(replication, Imports.DataLayersGuid, ActiveDataLayers, loadedLayers),

            // One in a cell opens for each player once their client has loaded the cell.
            .. (StaticWorldActor[])(Imports.PlayableArea.Level == map.MapPackage ? [PlayableArea] : []),

            // The game spawns these on both sides with stable names; replicating them gives the client its
            // usual simulated-proxy roles over them.
            .. Imports.GlobalActors.Select((actor, index) => new StaticWorldActor(
                Channels.Globals.Channel(index),
                actor.Guid,
                actor.Actor.Class,
                [replication.Encode(actor.Actor.Class, new Dictionary<string, object?> { [PropertyNames.Role] = (ulong)NetRole.Authority, [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy })])),
        ];
        SpawnedActors = [State.GameStateActor(ChannelLayout.GameState, Loot.WorldItemClassBits), .. State.RoundActors(worlds.Condition, ChannelLayout.RoundActor)];
        Lightning = round.Lightning is { } lightning ? new RoundLightning(this, lightning) : null;
    }

    /// <summary>Match id of the reservation.</summary>
    public string MatchId { get; }

    /// <summary>The game data the raid runs on.</summary>
    public RaidGameData GameData { get; }

    /// <summary>Every player of the raid has left it.</summary>
    public bool Ended
    {
        get
        {
            lock (_lock)
            {
                return _players.Count > 0 && _players.TrueForAll(player => player.Left);
            }
        }
    }

    /// <summary>Frees every container, wreck, body and pod a player still holds and stops their knockouts, whatever their own state says.</summary>
    /// <param name="player">The player's user id.</param>
    internal void ReleaseHolds(long player)
    {
        LootStates.ReleaseAll(player);
        Buried.ReleaseAll(player, WorldSeconds(Clock()));
        Arcs.WreckLoot?.ReleaseAll(player);
        Bunker?.Release(player);
        Downloads?.Release(player);
        Circuits?.Release(player);
        Generators?.Release(player);
        PowerStations?.Release(player);
        SignalCircuits?.Release(player);
        Launchers?.Release(player);
        Bridges?.Release(player);
        Lifts?.Release(player);
        Lockers?.ReleaseAll(player, WorldSeconds(Clock()));
        HarvesterCore?.Release(player);
        CoreLoot?.ReleaseAll(player);
        BeaconPanels?.ReleaseAll(player);
        TowerBoxes?.ReleaseAll(player, WorldSeconds(Clock()));
        Husks?.ReleaseAll(player, WorldSeconds(Clock()));
        FrigateContainers?.ReleaseAll(player, WorldSeconds(Clock()));
        CrashedArcs?.States.ReleaseAll(player, WorldSeconds(Clock()));
        LandedProbes?.States.ReleaseAll(player, WorldSeconds(Clock()));
        SupplyDepots?.ReleaseAll(player);
        BeaconDrops.ReleaseAll(player, WorldSeconds(Clock()));
        Debris.ReleaseAll(player);
        Extractors?.ReleaseAll(player, WorldSeconds(Clock()));
        Frigate?.Devices?.Release(player);
        Barricades.Release(player);
        Carryables.LetGo(player, WorldSeconds(Clock()));

        // A capsule that is leaving takes its players along, whose pods stay theirs.
        if (!Leaving(player))
        {
            MultiProbeStates.Vacate(player, WorldSeconds(Clock()));
        }

        foreach (RaidPlayer other in Players)
        {
            other.Body?.Release(player);
            other.Vitals.InterruptKnockout(player);
        }
    }

    /// <summary>The raid's players, in the order their parties joined.</summary>
    public IReadOnlyList<RaidPlayer> Players
    {
        get
        {
            lock (_lock)
            {
                return [.. _players];
            }
        }
    }

    // The user id of the player whose character has a network id; null when none has.
    private long? OwnerOf(uint pawn) => pawn == 0 ? null : Players.FirstOrDefault(player => State.FindPlayer(player.Id)?.Pawn == pawn)?.Id;

    // The player whose character is a target component; null when none is, or it left the raid or vanished.
    internal RaidPlayer? PlayerOf(ulong target) =>
        Players.FirstOrDefault(player => State.FindPlayer(player.Id) is { } world && world.AiTarget == target) is { Left: false, Departed: false, Vanished: false } found ? found : null;

    // What ARCs perceive of the characters in the raid: those whose movement is known, that have not left and have not
    // vanished, with their life state (ARCs drop dead ones, and go on at downed ones in PvE raids only) and whether a capsule's seat hides them.
    internal List<ArcSensedPlayer> SensedPlayers()
    {
        List<ArcSensedPlayer> sensed = [];
        foreach (RaidPlayer player in Players)
        {
            if (player is not { Left: false, Departed: false, Vanished: false, Motion: { } motion } || State.FindPlayer(player.Id) is not { AiTarget: not 0 } world)
            {
                continue;
            }

            (Vector3D position, Vector3D velocity, _, CharacterState? character, _) = motion.Motion;
            bool crouched = character is { } state && (state.Stance == CharacterStance.Crouch || state.MovementStance == CharacterStance.Crouch);
            ArcSensedPlayer sensedPlayer = new(world.AiTarget, position, velocity, character?.Stance ?? CharacterStance.Stand, crouched,
                character?.MovementLocomotion ?? LocoMode.Still, player.SpawnedAt);
            sensed.Add(sensedPlayer with { Status = player.Vitals.Status, HuntedDowned = PvE, Covered = player.Seated, OnMovingObject = motion.OnMovingObject, Pawn = checked((uint)world.Pawn), Cloaked = player.Weapons.Cloaked });
        }

        return sensed;
    }

    /// <summary>A player of the raid.</summary>
    /// <param name="id">User id.</param>
    /// <returns>The player, or null when not in this raid.</returns>
    public RaidPlayer? Player(long id)
    {
        lock (_lock)
        {
            return _playersById.GetValueOrDefault(id);
        }
    }

    /// <summary>Session seed.</summary>
    public int Seed { get; }

    /// <summary>Whether players cannot hurt or knock out each other in this raid, unless a plugin lets them.</summary>
    public bool Ceasefire { get; }

    // Whether the raid is one of the players against the ARCs only, where ARCs go on at downed players.
    private bool PvE { get; }

    /// <summary>Lighting tag.</summary>
    public string Lighting { get; }

    /// <summary>Names of the active data layers: lighting, game mode, round content and those active from the start.</summary>
    public IReadOnlyList<string> ActiveDataLayers { get; }

    /// <summary>The world's static exports.</summary>
    public WorldImports Imports { get; }

    /// <summary>The map doors.</summary>
    public DoorCatalog Doors { get; }

    /// <summary>The map ladders.</summary>
    public LadderCatalog Ladders { get; }

    /// <summary>The objects the map places for quests.</summary>
    public QuestObjectCatalog QuestObjects { get; }

    /// <summary>The loot containers of this raid.</summary>
    public LootCatalog Loot { get; }

    /// <summary>The raid's static collision (base map and active data layers), or null when the map has none.</summary>
    public CollisionWorld? Collision { get; }

    /// <summary>The bushes and tree canopies that block AI sight in the raid (base map and active data layers).</summary>
    private VisibilityBlockerIndex SightBlockers { get; }

    /// <summary>The active smoke grenade clouds that block line of sight in the raid. Mutated on the game loop only.</summary>
    public SmokeGrenadeVolumes Smoke { get; } = new();

    /// <summary>The extraction points: elevators, metro stations and airshafts.</summary>
    public ExtractionCatalog Extraction { get; }

    /// <summary>State of this raid's extraction points.</summary>
    public ExtractionStates ExtractionStates { get; }

    /// <summary>When the raid's extraction points shut down.</summary>
    public ExtractionPointShutdowns Shutdowns { get; }

    /// <summary>The sound of the warnings of an extraction point's shutdown (<see cref="WorldImports.Sounds"/>), or 0 for none.</summary>
    public ulong ShutdownSound { get; }

    /// <summary>The raider hatches.</summary>
    public HatchCatalog Hatches { get; }

    /// <summary>Raider hatch state of this raid.</summary>
    public HatchStates HatchStates { get; }

    /// <summary>The MultiProbe extraction points.</summary>
    public MultiProbeCatalog MultiProbes { get; }

    /// <summary>State of this raid's MultiProbe extraction points and their capsules.</summary>
    public MultiProbeStates MultiProbeStates { get; }

    /// <summary>
    /// The players still in the raid (not left, not departed with an extraction point, not dead; a downed one counts) whose
    /// last reported location is inside an extraction zone.
    /// </summary>
    /// <param name="index">The extraction point's index.</param>
    /// <returns>Their user ids.</returns>
    public IReadOnlyList<long> PlayersInside(int index)
    {
        ExtractionPoint point = Extraction.Points[index];
        return [.. Players.Where(player => player is { Left: false, Departed: false, Vitals.IsDead: false, Motion: { } motion }
            && point.Contains(motion.Motion.Position, player.Vitals.IsDbno ? ExtractionPoint.DownedBottomToleranceCm : 0))
            .Select(player => player.Id)];
    }

    /// <summary>The current world locations of the players still in the raid.</summary>
    /// <returns>Their last reported locations.</returns>
    private IEnumerable<Vector3D> PlayerLocations() =>
        Players.Where(player => player is { Left: false, Departed: false, Motion: not null }).Select(player => player.Motion!.Motion.Position);

    // Whether a living player, or an ARC where those count, keeps a door from closing.
    private bool InTheWay(DoorStop stop) => RaiderIn(stop.Box) || (stop.Arcs && Arcs.Bodies.Any(body => stop.Box.Touches(body.Centre, body.Radius)));

    /// <summary>Door state of this raid.</summary>
    public DoorStates DoorStates { get; }

    /// <summary>The map's distant ARC activity actor, or null when the game data has none.</summary>
    public DistantLandingCatalog? LandingCatalog { get; }

    /// <summary>The big landings of this raid's last minutes.</summary>
    public DistantLandings Landings { get; }

    /// <summary>The loot values this raid drew for areas of the map; no areas on a map whose loot values are the same in every raid.</summary>
    public AreaLootValues AreaLootValues { get; }

    /// <summary>How clients get those values, or null on such a map.</summary>
    public AreaLootValueCatalog? AreaLootValueCatalog { get; }

    /// <summary>The locked rooms' exploit prevention areas of this raid.</summary>
    public ExploitAreaStates ExploitAreas { get; }

    /// <summary>What burns the players in a firing exploit prevention area. Called on the game loop only.</summary>
    private ExploitAreaFire ExploitAreaFire { get; }

    /// <summary>What the round's map condition does to the players. Advanced on the game loop only.</summary>
    internal RoundHazards Hazards { get; }

    /// <summary>The lightning of the round's map condition, null without any. Advanced on the game loop only.</summary>
    public RoundLightning? Lightning { get; }

    /// <summary>Loot container contents of this raid.</summary>
    public LootStates LootStates { get; }

    /// <summary>What breaches give raiders with the skill for it.</summary>
    public BreachItems BreachItems { get; }

    /// <summary>The loose items the raid placed on the map's sockets at its start (the first pickups).</summary>
    public LooseLoot LooseLoot { get; }

    /// <summary>The item stacks lying in this raid.</summary>
    public WorldPickups Pickups { get; }

    /// <summary>The ARCs in the raid.</summary>
    public WorldArcs Arcs { get; }

    /// <summary>What spawns the raid's ARCs on its own and brings killed ones back; only server ticks advance it.</summary>
    public ArcPopulation Population { get; }

    /// <summary>The flares the raid's downed raiders fired.</summary>
    public WorldFlares Flares { get; }

    /// <summary>The projectile classes the ARCs' bullets name.</summary>
    public ProjectileClasses ArcProjectiles { get; }

    /// <summary>The projectile classes the players' shots name.</summary>
    public ProjectileClasses FirearmProjectiles { get; }

    /// <summary>The rounds the players' launchers fired. Called on the game loop only.</summary>
    public LaunchedRounds Rounds { get; }

    /// <summary>The hits of the players' melee attacks. Called on the game loop only.</summary>
    public MeleeHits MeleeHits { get; }

    /// <summary>The healing of the players' sprays. Called on the game loop only.</summary>
    public HealingSprays Sprays { get; }

    /// <summary>The bullet hits the raid's players reported.</summary>
    public BulletHits BulletHits { get; } = new();

    /// <summary>
    /// Where damage to the raid's players goes through: it applies each hit to the player's vitals and logs it. Called on the
    /// game loop only.
    /// </summary>
    public PlayerDamageLog PlayerDamage { get; }

    /// <summary>Who earns experience for what happens in the raid. Called on the game loop only.</summary>
    public RaidExperience Experience { get; }

    /// <summary>Where the raid's players' healing is logged. Written on the game loop only.</summary>
    public PlayerHealingLog HealingLog { get; } = new();

    /// <summary>Where the raid's players' life steps (downed, death, the death exit) are logged. Written on the game loop only.</summary>
    public PlayerLifeLog LifeLog { get; } = new();

    /// <summary>Most players the raid can hold: one per spawn point of its eligible player starts.</summary>
    private int MaxPlayers => _starts.Sum(start => start.SpawnPoints.Count);

    /// <summary>Which actor channel carries what for the raid's connections.</summary>
    public ChannelLayout Channels { get; }

    /// <summary>Server actors of this raid.</summary>
    public WorldState State { get; }

    /// <summary>Map actors replicated before the player actors.</summary>
    public IReadOnlyList<StaticWorldActor> StaticActors { get; }

    /// <summary>The playable area; one of <see cref="StaticActors"/> when the map's persistent level places it.</summary>
    public StaticWorldActor PlayableArea { get; }

    /// <summary>Spawned world actors replicated before the player actors.</summary>
    public IReadOnlyList<SpawnedWorldActor> SpawnedActors { get; }

    /// <summary>
    /// Adds a party: it spawns at a group start of its own, one spawn point each in party order. The first party gets
    /// the start the seed selects, each later one the next start.
    /// </summary>
    internal void AddParty(IReadOnlyList<long> players, IReadOnlyList<PlayerLoadout> loadouts, IReadOnlyList<CompactPlayerProfile> profiles,
        IReadOnlyList<PlayerAppearance>? appearances)
    {
        lock (_lock)
        {
            if (_players.Exists(player => players.Contains(player.Id)))
            {
                throw new WorldPreparationException("A player of the party is already in this raid");
            }

            int party = _players.Select(player => player.Party[0]).Distinct().Count();
            if (party >= _starts.Count)
            {
                throw new WorldPreparationException("The raid has no free player start");
            }

            PlayerStart start = _starts[(Seed + party) % _starts.Count];
            if (players.Count > start.SpawnPoints.Count)
            {
                throw new WorldPreparationException("The party is larger than its player start");
            }

            long[] members = [.. players];
            RaidPlayer[] added = [.. players.Select((id, slot) => new RaidPlayer(GameData, id, LoadoutOf(loadouts, id)
                ?? throw new WorldPreparationException("A player of the party has no loadout"), profiles, Spawns.Place(start, slot), HealingLog,
                () => WorldSeconds(Clock()), Clock)
            {
                Appearance = appearances?.FirstOrDefault(appearance => appearance.UserId == id),
                Party = members,
            })];
            foreach (RaidPlayer player in added)
            {
                Hazards.Join(player);
                player.Weapons.Fired = shot => HearShot(player, shot);
                player.Weapons.Launched = (shot, aim) => Launch(player, shot, aim);
                player.Weapons.Struck = strike => Strike(player, strike);
                player.Vitals.StatusChanged += status => FireFlare(player, status);
                LifeLog.Watch(player, () => WorldSeconds(Clock()));
                FollowJourney(player);
                player.Vitals.Died += death => Plugins.PlayerDied(this, player, death);
                _playersById.TryAdd(player.Id, player);
            }

            _players.AddRange(added);
        }
    }

    // A raider going down fires a flare from their character (behind the flare cooldown); one whose character has not
    // spawned yet fires none.
    private void FireFlare(RaidPlayer player, PlayerStateStatus status)
    {
        if (status == PlayerStateStatus.Dbno && State.FindPlayer(player.Id) is { Pawn: not 0 } world && CharacterRoot(player.Id) is { } root)
        {
            _ = Flares.Fire(player.Id, world.Pawn, root, Clock());
        }
    }

    // Where a raider's character is: its capsule centre, half a capsule above the feet its movement reports, else its
    // spawn point (a capsule centre); null for a player not in the raid.
    private Vector3D? CharacterRoot(long id)
    {
        if (Player(id) is not { } player)
        {
            return null;
        }

        return player.Motion?.Motion.Position is { } feet ? feet with { Z = feet.Z + PlayerStartCapsule.Group.HalfHeight } : player.Spawn.Location;
    }

    /// <summary>Whether a party is already in this raid with the same loadouts and profiles; looks may change during a raid.</summary>
    internal bool HasParty(IReadOnlyList<long> players, IReadOnlyList<PlayerLoadout> loadouts, IReadOnlyList<CompactPlayerProfile> profiles) =>
        players.All(id => Player(id) is { } player && LoadoutOf(loadouts, id) is { } loadout && InventorySnapshots.Same(player.Loadout, loadout)
            && player.Profiles.SequenceEqual(profiles));

    // The loadout reserved for a player: loadouts are keyed by user id, not by party order.
    private static PlayerLoadout? LoadoutOf(IReadOnlyList<PlayerLoadout> loadouts, long userId) =>
        loadouts.FirstOrDefault(loadout => loadout.UserId == userId);

    /// <summary>Replaces a player's look (<see cref="RaidPlayer.Appearance"/>).</summary>
    /// <param name="appearance">The new look, keyed by its user id.</param>
    /// <returns>Whether the player is in this raid.</returns>
    internal bool UpdateAppearance(PlayerAppearance appearance)
    {
        if (Player(appearance.UserId) is not { } player)
        {
            return false;
        }

        player.Appearance = appearance;
        return true;
    }

    /// <summary>Level packages the client may report: the map and its streaming cells.</summary>
    public IReadOnlySet<string> LevelPackages { get; }

    /// <summary>Monotonic clock in seconds.</summary>
    public Func<double> Clock { get; }

    /// <summary>The time <see cref="Clock"/> stood still. Used on the game loop only.</summary>
    public ClockPauses ClockPauses { get; }

    /// <summary>The raid's session timer: the time left before it ends. Used on the game loop only.</summary>
    public RaidTimer Timer { get; }

    /// <summary>
    /// Advances what the whole raid shares once per server tick, before the tick's player services: the ARCs, then the
    /// extraction capsules, the downed players' bleed and the raid's end, then flares, pickups, doors, trap areas, hatches
    /// and extraction points. From the first tick on, player services no longer advance them. Then the ARCs that are due
    /// spawn.
    /// </summary>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Tick(double now)
    {
        if (!_ticked)
        {
            _ticked = true;
            Plugins.RaidStarted(this);
        }

        ClockPauses.Advance(now);
        AdvanceShared(now);
        Populate(now);
        Plugins.Tick(this, now);
        CompleteResults();
    }

    private void AdvanceShared(double now)
    {
        double world = WorldSeconds(now);
        Arcs.Advance(now);
        Rounds.Advance(now);
        Mines.Advance(world);
        SoundTraps.Advance(world);
        TimedMines.Step(world);
        RemoteFlareTraps.Advance(world);
        AdvanceBarricades(world);
        PlacedZiplines.Advance(world);
        LaserTraps.Advance(world);
        Grenades.Tick(world);
        TriggerNades.Tick(world);
        AdvanceGrenadeEffects(world);
        Gas.Advance(world);
        Smoke.Advance(world);
        AdvancePlayers(now);
        Flares.Advance(now);
        Pickups.Advance(world);
        LootStates.Advance(world);
        AdvanceCarrying(world);
        DoorStates.Advance(now);
        DropFromGone(now);
        ExploitAreas.Advance(now, PlayerLocations());
        HatchStates.Advance(world);
        ExtractionStates.Advance(world, PlayersInside);
        Pings.Advance(now);
        AdvanceQuests(now);
        AdvanceJourneys(now);
    }

    /// <summary>Where a player's character lets go of an item (see <see cref="WorldPickups.Drop"/>).</summary>
    /// <param name="player">The player.</param>
    /// <param name="feet">The character's feet.</param>
    /// <param name="yaw">Its facing, in degrees.</param>
    /// <returns>The place the item falls from.</returns>
    public PickupRelease Release(RaidPlayer player, Vector3D feet, double yaw)
    {
        // The hatches and the extraction points (an elevator's floor, a train) are not in the collision, and what lands during
        // the raid only as far as its shapes are known; a character in the air stands on none of them.
        bool standing = Math.Abs(player.Motion?.Motion.Velocity.Z ?? 0) < AirborneSpeed;
        PickupRelease release = new(feet, PlayerStartCapsule.Group.HalfHeight, yaw);
        return release with
        {
            OnRaidActor = standing
                && (Hatches.Hatches.Any(hatch => Within(hatch, feet, RaidActorReach))
                    || Extraction.Points.Any(point => Apart(point.Placement.Location, feet) <= RaidActorReach || point.Contains(feet))
                    || MultiProbeStates.Near(feet, RaidActorReach)
                    || Extractors?.Near(feet, RaidActorReach) == true),
            Blocked = Hatches.Hatches.Any(hatch => Within(hatch, release.Ahead, HatchRadius)),
        };

        static bool Within(Hatch hatch, Vector3D place, double distance) => Apart(hatch.Placement.Location, place) <= distance;

        static double Apart(Vector3D left, Vector3D right) => (Double3.From(left) - Double3.From(right)).Length();
    }

    // Spawns ARCs around the living players in the raid. Its waves follow the time left as players see it, so nothing spawns
    // in the grace period.
    private void Populate(double now)
    {
        _observers.Clear();
        foreach (RaidPlayer player in Players)
        {
            if (player is { Left: false, Departed: false, Vitals.IsDead: false, Motion: { } motion })
            {
                _observers.Add(new ArcSpawnObserver(motion.Motion.Position, motion.Motion.Velocity));
            }
        }

        Population.Advance(now, Timer.Started ? Timer.Elapsed(now) : null, Timer.Started ? Timer.DisplayedTimeLeft(now) : null, _observers);
    }

    /// <summary>
    /// Advances what the raid shares to a player service's time in a raid that no server tick drives (served without
    /// ticks).
    /// </summary>
    /// <param name="now">Raid clock, in seconds.</param>
    internal void AdvanceWithoutTicks(double now)
    {
        if (!_ticked)
        {
            AdvanceShared(now);
        }
    }

    // Runs the bleed of the players still in the raid up to the time. The character of a player who left the raid without
    // extracting is killed where it stands: it stays as their body. So is every character still in the raid once it is
    // over: when its extraction points are all shut down, or at the end of its grace period.
    private void AdvancePlayers(double now)
    {
        double world = WorldSeconds(now);
        AdvanceMultiProbes(world);
        Shutdowns.Advance(Timer.DisplayedTimeLeft(now), world);
        foreach ((int door, int station) in _barriers)
        {
            DoorStates.SetRaised(door, ExtractionStates.Get(station).State != ExtractionState.Disabled);
        }

        bool over = Shutdowns.OverFor(world) >= GameData.DistantLandings.DeathDelaySeconds || Timer.Expired(now);
        if (Timer.Started && !over)
        {
            Landings.Advance(Timer.DisplayedTimeLeft(now), world, LandingWitnesses());
            Lightning?.Advance(now, world);
            AdvanceFrigate(now, world);
            AdvanceBunker(now, world);
            AdvanceDownloads(now, world);
            Circuits?.Advance(world);
            Generators?.Advance(world);
            PowerStations?.Advance(world);
            SignalCircuits?.Advance(world);
            Launchers?.Advance(world);
            Bridges?.Advance(world);
            Lifts?.Advance(world);
            FlashFreezes?.Advance(world, Timer.Elapsed(now));
            IceBlockers?.Advance(world);
            Lockers?.Advance(world);
            Husks?.Advance(world);
            AdvanceFallenArcs(now, world);
            AdvanceBuriedLoot(world);
            SupplyDepots?.Advance(world);
            BirdFlocks?.Advance(world, PlayerLocations());
            HarvesterCore?.Advance(world);
            AdvanceExtractors(now, world);
            AdvanceBeaconPanels(now, world);
            AdvanceTowerBoxes(now, world);
            AdvanceDebris(world);
            AdvanceBeaconDrops(now, world);
        }

        foreach (RaidPlayer player in Players)
        {
            switch (player)
            {
                case { Left: false, Departed: false, SpawnedAt: not null, Vitals.IsDead: false } when over && !Leaving(player.Id):
                    player.Vitals.Kill(PlayerDeathCause.TimeExpired);
                    break;
                case { Left: false, Departed: false }:
                    player.Vitals.Advance(world);
                    ExploitAreaFire.Advance(player, world);
                    CoreFire?.Advance(player, world);
                    player.Burning.Advance(world, (hit, source) => Burn(player, hit, source));
                    FlameSprays.Advance(player, now);
                    player.Regeneration?.Advance(world);
                    player.AugmentRegeneration?.Advance(world);
                    player.DownedRegeneration?.Advance(world);
                    player.RevivalCloud?.Advance(world, Players);
                    player.Grabs.Advance(world);
                    if (player.ShieldBreakSmoke?.TakeTrigger() == true && player.Motion is { } motion)
                    {
                        Gas.Spread(GasClouds.EmergencySmoke, motion.Motion.Position, world);
                    }
                    Hazards.Advance(player, WorldSeconds(player.SpawnedAt ?? now), world);
                    break;
                case { Left: true, LeavesBody: true, Vitals.IsDead: false }:
                    player.Vitals.Kill(PlayerDeathCause.Abandoned);
                    break;
            }
        }
    }

    // One execution of a burn: it lands where the character is.
    private void Burn(RaidPlayer player, PlayerHit hit, BurnSource source) => PlayerDamage.Apply(player, hit, source.Name,
        source.Shown with { ImpactLocation = player.Motion?.Motion.Position ?? source.Shown.ImpactLocation }, attacker: source.Attacker);

    // Who can see a landing: the players whose movement is known and who are still in the raid, dead ones included.
    private IEnumerable<LandingWitness> LandingWitnesses()
    {
        foreach (RaidPlayer player in Players)
        {
            if (player is { Left: false, Departed: false, Motion.Motion: var motion })
            {
                yield return new LandingWitness(player.Id, motion.Position);
            }
        }
    }

    /// <summary>
    /// Whether a way out takes a player along whatever their client still does: they are alive inside an extraction point
    /// whose doors are closing or closed, in a pod of a MultiProbe capsule that has lifted off (guess 14,
    /// docs/content-files/extraction-capsules.md), or through a hatch.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="now">Clock reading.</param>
    /// <returns>True for a player on their way out of the raid.</returns>
    public bool TakenAlong(RaidPlayer player, double now)
    {
        ArgumentNullException.ThrowIfNull(player);
        double world = WorldSeconds(now);
        ExtractionStates.Advance(world, PlayersInside);
        HatchStates.Advance(world);
        AdvanceMultiProbes(world);
        return !player.Vitals.IsDead && Leaving(player.Id);
    }

    // Whether a player is on their way out of the raid: inside an extraction point that is closing or has left, in a
    // MultiProbe capsule that left, or through a hatch.
    private bool Leaving(long player) => HatchStates.Departure(player) is not null || MultiProbeStates.Leaving(player)
        || Extraction.Points.Any(point => ExtractionStates.Departure(point.Index)?.Players.Contains(player) == true
            || (ExtractionStates.Get(point.Index).State == ExtractionState.Closing && PlayersInside(point.Index).Contains(player)));

    // The players still in the raid whose capsule touches the sphere around a leaving MultiProbe capsule: whoever rides on
    // its outside. The sphere is where the capsule's flight has taken it by the time it extracts them.
    private IReadOnlyList<long> PlayersOutside(MultiProbeCapsule capsule)
    {
        MultiProbeModel model = GameData.Map.MultiProbeModel!;
        Double3 centre = Double3.From(capsule.Spot.Location) + Double3.From(capsule.Spot.Rotation.Rotate(model.OutsideCenter));
        return [.. Players.Where(player => Touches(player, centre, model.OutsideRadius)).Select(player => player.Id)];
    }

    /// <summary>The players' input frame service in the loop profile.</summary>
    internal LoopProfile.Timed FramesSection { get; }

    /// <summary>The players' family services in the loop profile, one section per family type.</summary>
    internal LoopProfile.TypeSections FamilySections { get; }

    /// <summary>The raid's world time (seconds since it was prepared) at a clock reading.</summary>
    /// <param name="now">Clock reading.</param>
    /// <returns>World time in seconds.</returns>
    public double WorldSeconds(double now) => Math.Max(0, now - StartedAt);

    // When the raid was prepared, on Clock: the start of its world time. Earlier by ElapsedAtStart.
    private double StartedAt { get; }

    // Seconds the raid has already run when it starts (RaidSettings.StartElapsedSeconds), its displayed time at most.
    private double ElapsedAtStart => Math.Min(GameData.Settings.StartElapsedSeconds, Timer.Length - Timer.GracePeriod);

    /// <summary>Starts the raid's timer, with the time the raid has already run gone from it; does nothing once it runs.</summary>
    /// <param name="now">Clock reading.</param>
    public void StartTimer(double now) => Timer.Start(now - ElapsedAtStart);

    /// <summary>The Welcome that sends a client to this world.</summary>
    public ControlWelcome Welcome { get; }

    // The selected lighting layer, the game mode's and the round's layers present on this map (gameplay, locked doors, toxic
    // swamp…) and the layers active from the start are active; the other layers that start loaded stay loaded. A layer the
    // round excludes is neither, whatever else names it.
    private static (string[] Active, string[] Loaded) DataLayerNames(MapData map, string lighting, RoundConfiguration round)
    {
        LightingScenario scenario = map.LightingScenarios.Single(row => row.Tag == lighting);
        string[] lightingLayers = [.. map.DataLayers.Where(layer => Package(layer) == scenario.DataLayerPackage).Select(layer => layer.Name)];
        if (lightingLayers.Length != 1)
        {
            throw new WorldPreparationException("The lighting has no unique data layer");
        }

        HashSet<string> packages = [.. map.GameMode.DataLayers, .. round.DataLayers.Select(layer => layer.Package)];
        HashSet<string> excluded = [.. (round.ExcludedDataLayers ?? []).Select(layer => layer.Package)];
        DataLayer[] layers = [.. map.DataLayers.Where(layer => !excluded.Contains(Package(layer)))];
        string[] selected = [.. lightingLayers, .. layers.Where(layer => packages.Contains(Package(layer))).Select(layer => layer.Name)];
        string[] active = [.. selected.Concat(layers.Where(layer => layer.InitialRuntimeState == DataLayerRuntimeState.Activated).Select(layer => layer.Name))
            .Distinct().Order(StringComparer.Ordinal)];
        string[] loaded = [.. layers.Where(layer => layer.InitialRuntimeState == DataLayerRuntimeState.Loaded && !selected.Contains(layer.Name))
            .Select(layer => layer.Name).Order(StringComparer.Ordinal)];
        return (active, loaded);

        static string Package(DataLayer layer) => layer.Asset[..layer.Asset.LastIndexOf('.')];
    }

    // Every data layer is a root layer, so the effective state is the target state.
    private static StaticWorldActor DataLayers(ReplicationContext replication, ulong guid, IReadOnlyList<string> activeNames, IReadOnlyList<string> loadedNames)
    {
        object?[] active = [.. activeNames.Select(object? (name) => new NetworkName(name, 0))];
        object?[] loaded = [.. loadedNames.Select(object? (name) => new NetworkName(name, 0))];
        return new StaticWorldActor(ChannelLayout.DataLayers, guid, MapWorldClasses.WorldDataLayers, [replication.Encode(MapWorldClasses.WorldDataLayers, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.RepActiveDataLayerNames] = active,
            [PropertyNames.RepLoadedDataLayerNames] = loaded,
            [PropertyNames.RepEffectiveActiveDataLayerNames] = active,
            [PropertyNames.RepEffectiveLoadedDataLayerNames] = loaded,
        })]);
    }
}
