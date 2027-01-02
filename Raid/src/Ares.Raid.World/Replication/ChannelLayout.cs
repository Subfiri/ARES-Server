namespace Ares.Raid.World.Replication;

/// <summary>
/// Which actor channel carries what in a raid: fixed channels for each player's own actors and the map's static
/// actors, then one run of channels per family of world actors, sized by the raid's map and player count. Every
/// connection of the raid uses the same layout.
/// </summary>
public sealed class ChannelLayout
{
    /// <summary>Channel of the player's controller.</summary>
    public const int Controller = 2;

    /// <summary>Channel of the player's player state.</summary>
    public const int PlayerState = 3;

    /// <summary>Channel of the level script actor.</summary>
    public const int LevelScript = 4;

    /// <summary>Channel of the game state.</summary>
    public const int GameState = 5;

    /// <summary>Channel of the player's character.</summary>
    public const int Pawn = 6;

    /// <summary>Channel of the world data layers actor.</summary>
    public const int DataLayers = 7;

    /// <summary>Channel of the player's squad.</summary>
    public const int Squad = 48;

    /// <summary>Channel of the raid's playable area.</summary>
    public const int PlayableArea = 49;

    /// <summary>Channel of the map's distant ARC activity.</summary>
    public const int DistantLandings = 50;

    /// <summary>Channel of the raid's loot values for the areas of the map.</summary>
    public const int AreaLootValues = 51;

    /// <summary>Channels the loot containers share; a container holds one only while it is delivered or changes.</summary>
    public const int LootChannels = 32;

    private const int FirstGlobal = 8;
    private const int FirstRoundActor = 52;
    private const int FirstDoor = 64;

    // Channels the pickups share; a pickup holds one only while it is delivered or changes.
    private const int PickupChannels = 32;

    // Channels the ARCs share; an ARC holds one while the client has it. Enough for the ARCs of a crowded stretch of map
    // within their relevance range; past that the nearest get them (see PlayerArcs).
    private const int ArcChannels = 96;

    // Channels the flare launchers and flares share; each holds one while the client has it. A flare lives about 40 seconds. A
    // downed raider fires at most one per cooldown, but one remote can fire all Remote Raider Flares a raider has put down.
    private const int FlareChannels = 32;

    // Channels the ARCs' missiles share; each holds one while it flies near the client and a moment after. An ARC fires one
    // every few seconds and it lives a second or two, so many ARCs firing at once fit. A shell may burst into eight grenades
    // that lie about for some seconds, which three such ARCs fill.
    private const int MissileChannels = 32;

    // Channels the burning ground of dead ARCs and raiders shares; each patch holds one for about five to ten seconds, so a group of
    // them dying together and a fight with fire grenades fit.
    private const int FirePatchChannels = 16;

    // Channels the smoke trails of arriving ARCs share; each holds one for about six seconds, so a few groups dropping in
    // together fit.
    private const int ArrivalChannels = 16;

    // Channels the objects raiders carry share; each holds one only while it is delivered, moves or changes.
    private const int CarryableChannels = 16;

    // Most channels the objects placed for quests share; each holds one only while a client hears that it is not for everyone.
    private const int QuestObjectChannels = 16;

    // Channels the mines raiders put down share; a mine holds one while the client has it, and the nearest get them.
    private const int MineChannels = 48;

    // Channels the barricades raiders put down share; a barricade holds one while the client has it, and the nearest get them.
    internal const int BarricadeChannels = 32;

    // Channels the traps, flags and boxes raiders put down share, as mines do theirs.
    private const int TrapChannels = 48;

    // Channels the Door Blockers on doors share; few hang near each other.
    private const int DoorBlockerChannels = 16;

    // Channels the missiles of throwables share; each holds one while it flies near the client and a moment after. A throwable sends up to
    // twelve at once, so four of them thrown together fit.
    private const int ThrownMissileChannels = 48;

    // Channels what ARCs throw that does harm later shares. One that lands lays thirty mines around itself and has up to ten pods and
    // seekers in the air; two of them near each other fit.
    private const int ArcHazardChannels = 80;

    // Channels the mines from buried loot share; few come up near each other.
    private const int BuriedMineChannels = 16;

    // Channels the clouds of gas and smoke share; each holds one for about ten to twenty seconds, so a field of mines bursting together fits.
    private const int GasCloudChannels = 16;

    // Channels for the Emperor Beacons, for their drops and for what lands those: one each for every beacon a raid takes. A drop
    // keeps its channel for the rest of the raid, so no more can be set down after that many. A long raid's panels alone can give
    // out about 30, and raiders bring their own.
    private const int BeaconChannels = 32;

    // Channels for the debris of the drops, which is also the most there can be of it at once: that of four drops coming down
    // together, 27 pieces each, and some that lies around from earlier ones.
    private const int DebrisChannels = 128;

    /// <summary>Lays out the channels of a raid.</summary>
    /// <param name="globals">Number of global actors the map replicates.</param>
    /// <param name="doors">Number of map doors.</param>
    /// <param name="ladders">Number of map ladders.</param>
    /// <param name="extractionPoints">Number of extraction points.</param>
    /// <param name="maxPlayers">Most players the raid can hold.</param>
    /// <param name="exploitAreas">Number of locked rooms' exploit prevention areas.</param>
    /// <param name="ziplines">Number of rideable map ziplines.</param>
    /// <param name="hatches">Number of raider hatches.</param>
    /// <param name="probeConsoles">Number of MultiProbe consoles.</param>
    /// <param name="probeCapsules">Most MultiProbe capsules there can be at once.</param>
    /// <param name="bunkerDevices">Number of devices of the Hidden Bunker: its antennas and its relay.</param>
    /// <param name="bunkerConsoles">Number of consoles in the Hidden Bunker.</param>
    /// <param name="powerDevices">Number of switches and relays of the map's power circuits.</param>
    /// <param name="extractors">Number of channels of the extractors ARCs bring down.</param>
    /// <param name="generators">Number of generators.</param>
    /// <param name="lockers">Number of lockers in the map's Harvesters.</param>
    /// <param name="harvesterBoxes">Number of boxes for power cells in the raid's Harvester; it has a core when it has any.</param>
    /// <param name="harvesterWeakPoints">Number of weak points of its core.</param>
    /// <param name="beaconPanels">Number of panels with an Emperor Beacon.</param>
    /// <param name="towerBoxes">Number of boxes on launch towers.</param>
    /// <param name="husks">Number of wrecks the map places.</param>
    /// <param name="flashFreezes">Number of actors that bring flash freezes.</param>
    /// <param name="flashFreezeLamps">Number of lamps that show them.</param>
    /// <param name="questObjects">Number of objects the map places for quests.</param>
    /// <param name="ziplineLaunchers">Number of zipline launchers.</param>
    /// <param name="bridges">Number of bridges that move.</param>
    /// <param name="bridgeLevers">Number of levers that move them.</param>
    /// <param name="supplyDepots">Number of supply depots.</param>
    /// <param name="birdFlocks">Number of flocks of birds.</param>
    /// <param name="crashedArcs">Number of wrecks that spawners put on the map.</param>
    /// <param name="landedProbes">Number of ARC Probes that land during the raid.</param>
    /// <param name="iceBlockers">Number of walls of ice.</param>
    /// <param name="powerStations">Number of power stations.</param>
    /// <param name="signalDevices">Number of signal drop zones, relays and buttons.</param>
    /// <param name="lifts">Number of lifts.</param>
    /// <param name="cloudHoles">Number of holes the Frigate leaves in the clouds.</param>
    /// <param name="frigateDevices">Number of power cores and relays aboard the Frigate.</param>
    /// <param name="frigateContainers">Number of loot containers aboard the Frigate.</param>
    /// <param name="frigateWeakPoints">Number of weak points aboard the Frigate.</param>
    /// <param name="roofRaiders">Number of raiders on roofs.</param>
    /// <param name="stormHutLamps">Number of lamps on Storm Huts.</param>
    public ChannelLayout(int globals, int doors, int ladders, int extractionPoints, int maxPlayers, int exploitAreas, int ziplines, int hatches,
        int probeConsoles = 0, int probeCapsules = 0, int bunkerDevices = 0, int bunkerConsoles = 0, int powerDevices = 0, int extractors = 0, int generators = 0,
        int lockers = 0, int harvesterBoxes = 0, int harvesterWeakPoints = 0, int beaconPanels = 0, int towerBoxes = 0, int husks = 0,
        int flashFreezes = 0, int flashFreezeLamps = 0, int questObjects = 0, int ziplineLaunchers = 0, int bridges = 0, int bridgeLevers = 0, int supplyDepots = 0,
        int birdFlocks = 0, int crashedArcs = 0, int landedProbes = 0, int iceBlockers = 0, int powerStations = 0, int signalDevices = 0, int lifts = 0, int cloudHoles = 0,
        int frigateDevices = 0, int frigateContainers = 0, int frigateWeakPoints = 0, int roofRaiders = 0, int stormHutLamps = 0)
    {
        Globals = new ChannelRange(FirstGlobal, globals);
        Doors = new ChannelRange(FirstDoor, doors);
        Ladders = new ChannelRange(Doors.End, ladders);
        Loot = new ChannelRange(Ladders.End, LootChannels);
        ExtractionPoints = new ChannelRange(Loot.End, extractionPoints);
        ObservedPlayers = new ChannelRange(ExtractionPoints.End, 2 * maxPlayers);
        Pickups = new ChannelRange(ObservedPlayers.End, PickupChannels);
        Arcs = new ChannelRange(Pickups.End, ArcChannels);
        ExploitAreas = new ChannelRange(Arcs.End, exploitAreas);
        Ziplines = new ChannelRange(ExploitAreas.End, ziplines);
        Flares = new ChannelRange(Ziplines.End, FlareChannels);
        Hatches = new ChannelRange(Flares.End, hatches);
        Missiles = new ChannelRange(Hatches.End, MissileChannels);
        Arrivals = new ChannelRange(Missiles.End, ArrivalChannels);
        ProbeConsoles = new ChannelRange(Arrivals.End, probeConsoles);
        ProbeCapsules = new ChannelRange(ProbeConsoles.End, probeCapsules);
        BunkerDevices = new ChannelRange(ProbeCapsules.End, bunkerDevices);
        BunkerConsoles = new ChannelRange(BunkerDevices.End, bunkerConsoles);
        FirePatches = new ChannelRange(BunkerConsoles.End, FirePatchChannels);
        PowerDevices = new ChannelRange(FirePatches.End, powerDevices);
        Carryables = new ChannelRange(PowerDevices.End, CarryableChannels);
        Extractors = new ChannelRange(Carryables.End, extractors);
        Generators = new ChannelRange(Extractors.End, generators);
        Mines = new ChannelRange(Generators.End, MineChannels);
        Barricades = new ChannelRange(Mines.End, BarricadeChannels);
        Lockers = new ChannelRange(Barricades.End, lockers);
        HarvesterCore = new ChannelRange(Lockers.End, harvesterBoxes > 0 ? 1 : 0);
        HarvesterBoxes = new ChannelRange(HarvesterCore.End, harvesterBoxes);
        HarvesterWeakPoints = new ChannelRange(HarvesterBoxes.End, harvesterWeakPoints);
        GasClouds = new ChannelRange(HarvesterWeakPoints.End, GasCloudChannels);
        BeaconPanels = new ChannelRange(GasClouds.End, beaconPanels);
        Beacons = new ChannelRange(BeaconPanels.End, BeaconChannels);
        BeaconDrops = new ChannelRange(Beacons.End, BeaconChannels);
        BeaconDescents = new ChannelRange(BeaconDrops.End, BeaconChannels);
        BeaconDebris = new ChannelRange(BeaconDescents.End, DebrisChannels);
        TowerBoxes = new ChannelRange(BeaconDebris.End, towerBoxes);
        Husks = new ChannelRange(TowerBoxes.End, husks);
        FlashFreezes = new ChannelRange(Husks.End, flashFreezes);
        FlashFreezeLamps = new ChannelRange(FlashFreezes.End, flashFreezeLamps);
        QuestObjects = new ChannelRange(FlashFreezeLamps.End, Math.Min(questObjects, QuestObjectChannels));
        ZiplineLaunchers = new ChannelRange(QuestObjects.End, ziplineLaunchers);
        LaunchedZiplines = new ChannelRange(ZiplineLaunchers.End, ziplineLaunchers);
        Bridges = new ChannelRange(LaunchedZiplines.End, bridges);
        BridgeLevers = new ChannelRange(Bridges.End, bridgeLevers);
        SupplyDepots = new ChannelRange(BridgeLevers.End, supplyDepots);
        BirdFlocks = new ChannelRange(SupplyDepots.End, birdFlocks);
        CrashedArcs = new ChannelRange(BirdFlocks.End, crashedArcs);
        LandedProbes = new ChannelRange(CrashedArcs.End, landedProbes);
        LandedProbeMotions = new ChannelRange(LandedProbes.End, landedProbes);
        BuriedMines = new ChannelRange(LandedProbeMotions.End, BuriedMineChannels);
        Grenades = new ChannelRange(BuriedMines.End, GrenadeChannels);
        IceBlockers = new ChannelRange(Grenades.End, iceBlockers);
        PowerStations = new ChannelRange(IceBlockers.End, powerStations);
        SignalDevices = new ChannelRange(PowerStations.End, signalDevices);
        Lifts = new ChannelRange(SignalDevices.End, lifts);
        PlacedZiplines = new ChannelRange(Lifts.End, 3 * MostPlacedZiplines);
        CloudHole = new ChannelRange(PlacedZiplines.End, cloudHoles);
        FrigateDevices = new ChannelRange(CloudHole.End, frigateDevices);
        FrigateContainers = new ChannelRange(FrigateDevices.End, frigateContainers);
        FrigateWeakPoints = new ChannelRange(FrigateContainers.End, frigateWeakPoints);
        RoofRaider = new ChannelRange(FrigateWeakPoints.End, roofRaiders);
        Traps = new ChannelRange(RoofRaider.End, TrapChannels);
        DoorBlockers = new ChannelRange(Traps.End, DoorBlockerChannels);
        StormHutLamps = new ChannelRange(DoorBlockers.End, stormHutLamps);
        ThrownMissiles = new ChannelRange(StormHutLamps.End, ThrownMissileChannels);
        ArcHazards = new ChannelRange(ThrownMissiles.End, ArcHazardChannels);
    }

    private const int GrenadeChannels = 16;

    // Most ziplines raiders put up that stand at once. Every client gets each of them, with a channel for either anchor and for the line.
    internal const int MostPlacedZiplines = 32;

    /// <summary>Channel of an actor the raid's map condition adds (<see cref="Ares.Structs.Game.World.RoundConfiguration.Actors"/>).</summary>
    /// <param name="index">The actor's index, below the few channels there are before the doors'.</param>
    /// <returns>The channel.</returns>
    public static int RoundActor(int index) => index is >= 0 and < FirstDoor - FirstRoundActor
        ? FirstRoundActor + index
        : throw new ArgumentOutOfRangeException(nameof(index));

    /// <summary>The map's global actors, one channel each.</summary>
    public ChannelRange Globals { get; }

    /// <summary>The map doors, one channel each.</summary>
    public ChannelRange Doors { get; }

    /// <summary>The map ladders, one channel each.</summary>
    public ChannelRange Ladders { get; }

    /// <summary>The channels the loot containers share.</summary>
    public ChannelRange Loot { get; }

    /// <summary>The extraction points, one channel each.</summary>
    public ChannelRange ExtractionPoints { get; }

    /// <summary>
    /// The other players, two channels for each place in the raid's player list: its player state, then its character.
    /// </summary>
    private ChannelRange ObservedPlayers { get; }

    /// <summary>The channels the pickups share.</summary>
    public ChannelRange Pickups { get; }

    /// <summary>The channels the ARCs share.</summary>
    public ChannelRange Arcs { get; }

    /// <summary>The locked rooms' exploit prevention areas, one channel each.</summary>
    public ChannelRange ExploitAreas { get; }

    /// <summary>The rideable map ziplines, one channel each.</summary>
    public ChannelRange Ziplines { get; }

    /// <summary>The channels the downed raiders' flare launchers and flares share.</summary>
    public ChannelRange Flares { get; }

    /// <summary>The raider hatches, one channel each.</summary>
    public ChannelRange Hatches { get; }

    /// <summary>The channels the ARCs' missiles share.</summary>
    public ChannelRange Missiles { get; }

    /// <summary>The channels the smoke trails of arriving ARCs share.</summary>
    public ChannelRange Arrivals { get; }

    /// <summary>The MultiProbe consoles, one channel each.</summary>
    public ChannelRange ProbeConsoles { get; }

    /// <summary>The MultiProbe capsules, one channel for each place of each console.</summary>
    public ChannelRange ProbeCapsules { get; }

    /// <summary>The antennas of the Hidden Bunker, one channel each, then its relay.</summary>
    public ChannelRange BunkerDevices { get; }

    /// <summary>The consoles in the Hidden Bunker, one channel each.</summary>
    public ChannelRange BunkerConsoles { get; }

    /// <summary>The channels the objects raiders carry share.</summary>
    public ChannelRange Carryables { get; }

    /// <summary>The channels the mines raiders put down share.</summary>
    public ChannelRange Mines { get; }

    /// <summary>The channels the barricades raiders put down share.</summary>
    public ChannelRange Barricades { get; }

    /// <summary>The channels the clouds of gas share.</summary>
    public ChannelRange GasClouds { get; }

    /// <summary>The channels the burning ground of dead ARCs shares.</summary>
    public ChannelRange FirePatches { get; }

    /// <summary>The switches of the map's power circuits, one channel each, then their relays.</summary>
    public ChannelRange PowerDevices { get; }

    /// <summary>The extractors ARCs bring down, two channels each: its own, then that of the actor that brings it down.</summary>
    public ChannelRange Extractors { get; }

    /// <summary>The map's generators, one channel each.</summary>
    public ChannelRange Generators { get; }

    /// <summary>The lockers in the map's Harvesters, one channel each.</summary>
    public ChannelRange Lockers { get; }

    /// <summary>The channel of the core of the raid's Harvester; none in a raid without one.</summary>
    public ChannelRange HarvesterCore { get; }

    /// <summary>The boxes for power cells in the raid's Harvester, one channel each.</summary>
    public ChannelRange HarvesterBoxes { get; }

    /// <summary>The weak points of its core, one channel each.</summary>
    public ChannelRange HarvesterWeakPoints { get; }

    /// <summary>The panels with an Emperor Beacon, one channel each; none in a raid that opens none.</summary>
    public ChannelRange BeaconPanels { get; }

    /// <summary>The channels the Emperor Beacons raiders set down share.</summary>
    public ChannelRange Beacons { get; }

    /// <summary>The channels the drops of those beacons share.</summary>
    public ChannelRange BeaconDrops { get; }

    /// <summary>The channels the actors that land those drops share.</summary>
    public ChannelRange BeaconDescents { get; }

    /// <summary>The channels the debris of those drops shares, one for every piece there can be at once.</summary>
    public ChannelRange BeaconDebris { get; }

    /// <summary>The boxes on the launch towers, one channel each; none in a raid without any.</summary>
    public ChannelRange TowerBoxes { get; }

    /// <summary>The wrecks of ARCs the map places, one channel each; none in a raid without any.</summary>
    public ChannelRange Husks { get; }

    /// <summary>The channel of the actor that brings the raid's flash freezes; none in a raid without any.</summary>
    public ChannelRange FlashFreezes { get; }

    /// <summary>The lamps that show them, one channel each.</summary>
    public ChannelRange FlashFreezeLamps { get; }

    /// <summary>The channels the objects placed for quests share; none in a raid on a map without any.</summary>
    public ChannelRange QuestObjects { get; }

    /// <summary>The map's zipline launchers, one channel each; none in a raid without any.</summary>
    public ChannelRange ZiplineLaunchers { get; }

    /// <summary>The channels their lines share, one for every launcher.</summary>
    public ChannelRange LaunchedZiplines { get; }

    /// <summary>The map's bridges that move, one channel each; none in a raid without any.</summary>
    public ChannelRange Bridges { get; }

    /// <summary>The levers that move them, one channel each.</summary>
    public ChannelRange BridgeLevers { get; }

    /// <summary>The map's supply depots, one channel each; none in a raid without any.</summary>
    public ChannelRange SupplyDepots { get; }

    /// <summary>The map's flocks of birds, one channel each; none on a map without any.</summary>
    public ChannelRange BirdFlocks { get; }

    /// <summary>The wrecks that spawners put on the map, one channel each; none in a raid without any.</summary>
    public ChannelRange CrashedArcs { get; }

    /// <summary>The ARC Probes that land during the raid, one channel each; none in a raid without any.</summary>
    public ChannelRange LandedProbes { get; }

    /// <summary>The actors that move those down and up, one channel each.</summary>
    public ChannelRange LandedProbeMotions { get; }

    /// <summary>The mines that come up with buried loot, one channel each.</summary>
    public ChannelRange BuriedMines { get; }

    /// <summary>The channels the standard timed grenades share.</summary>
    public ChannelRange Grenades { get; }

    /// <summary>The map's walls of ice, one channel each; none on a map without any.</summary>
    public ChannelRange IceBlockers { get; }

    /// <summary>The map's power stations, one channel each.</summary>
    public ChannelRange PowerStations { get; }

    /// <summary>The drop zones, relays and buttons of the map's signal circuits, one channel each.</summary>
    public ChannelRange SignalDevices { get; }

    /// <summary>The map's lifts, one channel each with their buttons; none on a map without any.</summary>
    public ChannelRange Lifts { get; }

    /// <summary>The channels of the ziplines raiders put up: as many for the near anchors as for the far ones, then for the lines.</summary>
    public ChannelRange PlacedZiplines { get; }

    /// <summary>The hole the Frigate leaves in the clouds; none in a raid without it.</summary>
    public ChannelRange CloudHole { get; }

    /// <summary>The power cores aboard the Frigate, then their relay, one channel each; none in a raid without the ship.</summary>
    public ChannelRange FrigateDevices { get; }

    /// <summary>The loot containers aboard the Frigate, one channel each; none in a raid without it.</summary>
    public ChannelRange FrigateContainers { get; }

    /// <summary>The weak points aboard the Frigate that open something, one channel each; none in a raid without them.</summary>
    public ChannelRange FrigateWeakPoints { get; }

    /// <summary>The raider on the roof in a new player's first raid; none in every other raid.</summary>
    public ChannelRange RoofRaider { get; }

    /// <summary>The traps, flags and boxes raiders put down that are near the player; they share these channels.</summary>
    public ChannelRange Traps { get; }

    /// <summary>The Door Blockers on doors near the player; they share these channels.</summary>
    public ChannelRange DoorBlockers { get; }

    /// <summary>The lamps on the raid's Storm Huts, one channel each; none in a raid without any.</summary>
    public ChannelRange StormHutLamps { get; }

    /// <summary>The missiles of throwables that fly near the player; they share these channels.</summary>
    public ChannelRange ThrownMissiles { get; }

    /// <summary>The mines, pods and seekers of ARCs near the player; they share these channels.</summary>
    public ChannelRange ArcHazards { get; }

    /// <summary>The place in the raid's player list of the player an observed-player channel belongs to.</summary>
    /// <param name="channel">Channel index.</param>
    /// <returns>The index, or null when the channel is not an observed-player channel.</returns>
    public int? ObservedPlayer(int channel) => ObservedPlayers.IndexOf(channel) / 2;

    /// <summary>The player-state channel of a player seen by the others.</summary>
    /// <param name="player">Index in the raid's player list.</param>
    /// <returns>The channel; the character's channel follows it.</returns>
    public int ObservedState(int player) => ObservedPlayers.Channel(2 * player);
}

/// <summary>A run of consecutive actor channels.</summary>
/// <param name="First">The first channel.</param>
/// <param name="Count">Number of channels.</param>
public readonly record struct ChannelRange(int First, int Count)
{
    /// <summary>The channel after the run.</summary>
    public int End => First + Count;

    /// <summary>The channel at a place in the run.</summary>
    /// <param name="index">Place in the run, from 0.</param>
    /// <returns>The channel.</returns>
    public int Channel(int index) => First + index;

    /// <summary>The place of a channel in the run.</summary>
    /// <param name="channel">Channel index.</param>
    /// <returns>The place from 0, or null when the channel is outside the run.</returns>
    public int? IndexOf(int channel) => channel >= First && channel < End ? channel - First : null;

    /// <summary>Whether a channel is in the run.</summary>
    /// <param name="channel">Channel index.</param>
    /// <returns>True when the channel is in the run.</returns>
    public bool Contains(int channel) => channel >= First && channel < End;
}
