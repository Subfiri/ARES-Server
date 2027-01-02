using System.Globalization;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// What tests and operators read of a player's channels: the client's input and the character simulation, and per
/// family of world actors what the client has, what the player did with it and what the server refused.
/// </summary>
public sealed partial class PlayerChannels
{
    /// <summary>Input payloads that could not be decoded (they never reject the packet carrying them).</summary>
    public int InputDecodeFailures { get; private set; }

    /// <summary>Reason the latest undecoded input payload was rejected, if any.</summary>
    public string? LastInputDecodeError { get; private set; }

    /// <summary>How far the client's input frames ran ahead of the raid's clock, once some had to wait for it (<see cref="InputPace"/>).</summary>
    public string? InputAhead => _pace.Ahead;

    /// <summary>The newest weapon controls the client sent: what it holds or wants to equip.</summary>
    public WeaponInput? LatestWeaponInput { get; private set; }

    /// <summary>The object the client focuses in its latest input frame (its prompt shows), or 0.</summary>
    public ulong InputFocus => _input.Focus;

    /// <summary>The character position the client predicted in its latest input frame, if any.</summary>
    public Vector3D? InputPosition => InputFrame is { } frame ? _input.Position(frame) : null;

    /// <summary>The heading of the client's control rotation in its latest input frame, in radians, if any.</summary>
    public double? InputYaw => InputFrame is { } frame ? _input.Yaw(frame) : null;

    /// <summary>Pawn blackboard frames sent (the first frame and focus updates).</summary>
    public int BlackboardFrames => _frames.BlackboardFrames;

    /// <summary>
    /// The character's time offset in its newest frame (see <see cref="PawnBlackboard.TimeOffsetField"/>), or null
    /// before its first frame.
    /// </summary>
    public long? TimeOffset => _frames.TimeOffset;

    /// <summary>The character's simulated state after the latest simulated input frame, or null before the reset frame.</summary>
    public CharacterState? SimulatedCharacter => _frames.Movement?.Latest;

    /// <summary>Input frames the character simulation ran without the client's input.</summary>
    public int MissingInputFrames => _frames.Movement?.MissingFrames ?? 0;

    /// <summary>Delivered input frames that asked for a shoulder swap.</summary>
    public int ShoulderSwapRequests => _frames.Movement?.ShoulderSwapRequests ?? 0;

    /// <summary>Simulated frames after which the character continued from the position its client reported.</summary>
    public int PositionReseeds => _frames.Movement?.Reseeds ?? 0;

    /// <summary>The same frames by what they were like.</summary>
    public PositionReseedCounts PositionReseedCounts => _frames.Movement?.ReseedCounts ?? default;

    /// <summary>The latest such frame.</summary>
    public PositionReseed? LastPositionReseed => _frames.Movement?.LastReseed;

    /// <summary>Largest distance the simulation was off on such a frame.</summary>
    public double WorstPositionReseed => _frames.Movement?.WorstReseed ?? 0;

    /// <summary>Door presses applied.</summary>
    public int DoorPresses => _families.Of<PlayerDoors>().Presses;

    /// <summary>Doors this player held open.</summary>
    public int DoorsHeldOpen => _families.Of<PlayerDoors>().HeldOpen;

    /// <summary>Door requests ignored (not a press, door not open on this connection, or still moving).</summary>
    public int IgnoredDoorRequests => _families.Of<PlayerDoors>().IgnoredRequests;

    /// <summary>Door breaches started.</summary>
    public int DoorBreaches => _families.Of<PlayerDoors>().Breaches;

    /// <summary>Door breaches this player stopped by moving.</summary>
    public int CancelledBreaches => _families.Of<PlayerDoors>().CancelledBreaches;

    /// <summary>Request values received on breach buttons, with their counts (a hold sends more than a press).</summary>
    public IReadOnlyDictionary<int, int> BreachRequests => _families.Of<PlayerDoors>().BreachRequests;

    /// <summary>Doors unlocked.</summary>
    public int DoorUnlocks => _families.Of<PlayerDoors>().Unlocks;

    /// <summary>Unlock presses refused because the player lacked the unlock items.</summary>
    public int MissingDoorKeys => _families.Of<PlayerDoors>().MissingKeys;

    /// <summary>Request values received on unlock buttons, with their counts.</summary>
    public IReadOnlyDictionary<int, int> UnlockRequests => _families.Of<PlayerDoors>().UnlockRequests;

    /// <summary>Whole-stack inventory swaps accepted.</summary>
    public int InventoryMoves { get; private set; }

    public int ShotsFired => _member.Weapons.ShotsFired;
    public int ReloadsCompleted => _member.Weapons.ReloadsCompleted;

    /// <summary>Accepted requests to draw a quick-use item.</summary>
    public int QuickItemRequests => _member.Weapons.QuickItemRequests;

    /// <summary>Snap Hook throws (each costs gadget power).</summary>
    public int HookThrows => _member.Weapons.HookThrows;

    /// <summary>Times pawn frames started being withheld because a thrown Snap Hook was out.</summary>
    public int QuickItemHolds => _frames.QuickItemHolds;

    /// <summary>The latest such hold: the first and the last withheld frame tick (none while it lasts).</summary>
    public (uint From, uint? To)? LastQuickItemHold => _frames.LastQuickItemHold;

    /// <summary>Network id of the client's object of the equipped shield item, once its creation started; null without one.</summary>
    public ulong? ArmorItemObject => _frames.ArmorItemObject;

    /// <summary>Inventory requests rejected and corrected.</summary>
    public int RejectedInventoryRequests { get; private set; }

    /// <summary>
    /// The latest rejected inventory requests, oldest first, as type from->to (container r revision/slot) xamount
    /// reason@input frame.
    /// </summary>
    public IReadOnlyList<string> RejectedInventoryLog => _rejectedInventory;

    /// <summary>The latest reload starts, interruptions and completions of the gun in hand.</summary>
    public IReadOnlyList<string> ReloadLog => _member.Weapons.ReloadLog;

    /// <summary>Ladders whose climbable actor and interactions this client has.</summary>
    public int LaddersReady => _families.Of<PlayerLadders>().Ready;

    /// <summary>Ladders whose delivery started and has not finished.</summary>
    public int LaddersInProgress => _families.Of<PlayerLadders>().InProgress;

    /// <summary>Rideable ziplines whose attach interaction this client has.</summary>
    public int ZiplinesReady => _families.Of<PlayerZiplines>().Ready;

    /// <summary>Attach presses on ziplines this client has.</summary>
    public int ZiplineAttaches => _families.Of<PlayerZiplines>().Attaches;

    /// <summary>
    /// The map's zipline launchers: those this client has, the lines they have shot out in the raid and those of them this client
    /// has, the launchers this player activated, and their attach presses on the lines; empty in a raid without any.
    /// </summary>
    public string ZiplineLaunchers
    {
        get
        {
            PlayerZiplineLaunchers own = _families.Of<PlayerZiplineLaunchers>();
            return _raid.Launchers is { } launchers
                ? $"ready={own.Ready} lines={launchers.Lines} linesReady={own.Lines} activated={own.Activated} attaches={own.Attaches}"
                : "";
        }
    }

    /// <summary>
    /// The map's bridges that move: those and the levers this client has, the times they were moved in the raid, and the levers
    /// this player pulled; empty in a raid without any.
    /// </summary>
    public string Bridges
    {
        get
        {
            PlayerBridges own = _families.Of<PlayerBridges>();
            return _raid.Bridges is { } bridges ? $"ready={own.Ready} levers={own.Levers} moves={bridges.Moves} pulled={own.Pulled}" : "";
        }
    }

    /// <summary>
    /// The map's lifts: those this client has, the times they were sent off in the raid, and the buttons this player pressed;
    /// empty in a raid without any.
    /// </summary>
    public string Lifts
    {
        get
        {
            PlayerLifts own = _families.Of<PlayerLifts>();
            return _raid.Lifts is { } lifts ? $"ready={own.Ready} moves={lifts.Moves} pressed={own.Pressed}" : "";
        }
    }

    /// <summary>
    /// The power cores aboard the raid's Frigate: those this client has, the breaches this player finished and broke off, the
    /// winds that stopped, and the shields something happened to in the raid, by their actors; empty in a raid without the ship.
    /// </summary>
    public string FrigateCores
    {
        get
        {
            PlayerFrigateCores own = _families.Of<PlayerFrigateCores>();
            return _raid.Frigate?.Devices is { } devices
                ? string.Create(CultureInfo.InvariantCulture, $"ready={own.Ready} breached={own.Breached} cancelled={own.Cancelled} winds=0x{StoppedShipWinds:x} {devices.Describe()}")
                : "";
        }
    }

    /// <summary>
    /// The weak points aboard the raid's Frigate: those this client has, how many panels opened in the raid, and the weak points
    /// that took damage, by their actors; empty in a raid without them.
    /// </summary>
    public string FrigateWeakPoints => _raid.Frigate?.WeakPoints is { } points
        ? string.Create(CultureInfo.InvariantCulture, $"ready={_families.Of<PlayerFrigateWeakPoints>().Ready} {points.Describe()}")
        : "";

    /// <summary>The raider on the roof: whether this client has them and what they did so far; empty in a raid without them.</summary>
    public string RoofRaider => _raid.RoofRaider is { } raider ? $"ready={_families.Of<PlayerRoofRaider>().Ready} {raider.Describe()}" : "";

    /// <summary>Loot containers whose actor and search interaction this client has.</summary>
    public int LootReady => _families.Of<PlayerLoot>().Ready;

    /// <summary>Whether this client has a loot container (it keeps it while the container is dormant).</summary>
    /// <param name="container">Container index.</param>
    /// <returns>True once the container's state reached the client.</returns>
    public bool HasLoot(int container) => _families.Of<PlayerLoot>().Has(container);

    /// <summary>Whether this client has a crashed ARC wreck.</summary>
    /// <param name="wreck">Wreck index.</param>
    /// <returns>True once the wreck's state reached the client.</returns>
    public bool HasCrashedArc(int wreck) => _families.Of<PlayerCrashedArcs>().HasWreck(wreck);

    /// <summary>Crashed ARC wrecks whose state reached the client.</summary>
    public int CrashedArcsReady => _families.Of<PlayerCrashedArcs>().Ready;

    /// <summary>Loot channels open now (or on the way): containers being delivered or updated.</summary>
    public int LootChannelsInUse => _families.Of<PlayerLoot>().ChannelsInUse;

    /// <summary>Loot channel opens so far: first deliveries and state changes.</summary>
    public int LootChannelOpens => _families.Of<PlayerLoot>().ChannelOpens;

    /// <summary>Loot containers whose channel the client closed: they are not delivered again to this player.</summary>
    public int LootFailed => _families.Of<PlayerLoot>().Failed;

    /// <summary>
    /// The first loot containers whose channel the client closed, oldest first, as source:class@stage (the step whose
    /// bunch the channel was on: Spawning = the open, Naming = the component names, Open = a state).
    /// </summary>
    public IReadOnlyList<string> LootFailures => _families.Of<PlayerLoot>().Failures;

    /// <summary>Loot containers relevant to the player that the client does not have yet.</summary>
    public int LootWaiting => _families.Of<PlayerLoot>().Waiting(this);

    /// <summary>First openings of the raid's containers with what they held, oldest first.</summary>
    public IReadOnlyList<string> LootEvents => _raid.LootStates.Events;

    /// <summary>Describes a container of the raid and what it holds now.</summary>
    /// <param name="index">Container index.</param>
    /// <returns>One line.</returns>
    public string DescribeLoot(int index) => _raid.LootStates.Describe(index);

    /// <summary>Searches started on loot containers.</summary>
    public int LootSearches => _families.Of<PlayerLoot>().Searches;

    /// <summary>Searches the player stopped by moving.</summary>
    public int CancelledSearches => _families.Of<PlayerLoot>().CancelledSearches;

    /// <summary>Loot containers opened by this player.</summary>
    public int LootOpens => _families.Of<PlayerLoot>().Opens;

    /// <summary>Other players' bodies opened by this player.</summary>
    public int BodyOpens => _families.Of<PlayerBodyLoot>().Opens;

    /// <summary>Downed characters this player knocked out.</summary>
    public int Knockouts => _families.Of<PlayerKnockouts>().Completed;

    /// <summary>Knockouts this player started that stopped before completing.</summary>
    public int InterruptedKnockouts => _families.Of<PlayerKnockouts>().Interrupted;

    /// <summary>Downed squadmates this player revived.</summary>
    public int Revives => _families.Of<PlayerKnockouts>().RevivesCompleted;

    /// <summary>Revives this player started that stopped before completing.</summary>
    public int InterruptedRevives => _families.Of<PlayerKnockouts>().InterruptedRevives;

    /// <summary>Presses on downed characters' knockout or revive interactions this player was refused.</summary>
    public int RefusedDownedInteractions => _families.Of<PlayerKnockouts>().Refused;

    /// <summary>How often this player pulled ARCs off themselves or another player.</summary>
    public int GrabRemovals => _families.Of<PlayerGrabRemovals>().Completed;

    /// <summary>How often this player started to pull ARCs off and stopped before they were.</summary>
    public int InterruptedGrabRemovals => _families.Of<PlayerGrabRemovals>().Interrupted;

    /// <summary>Requests received on loot search interactions, oldest first, as request@input frame.</summary>
    public IReadOnlyList<string> LootRequests => _families.Of<PlayerLoot>().Requests;

    /// <summary>Items this player dropped into the world.</summary>
    public int ItemsDropped => _families.Of<PlayerPickups>().ItemsDropped;

    /// <summary>Pickup requests of this player that took items.</summary>
    public int PickupsTaken => _families.Of<PlayerPickups>().Taken;

    /// <summary>Pickups whose actor and interaction this client has.</summary>
    public int PickupsReady => _families.Of<PlayerPickups>().Ready;

    /// <summary>Whether this client has a pickup (it keeps it while the pickup is dormant).</summary>
    /// <param name="pickup">Pickup index.</param>
    /// <returns>True once the pickup reached the client and until it is destroyed there.</returns>
    public bool HasPickup(int pickup) => _families.Of<PlayerPickups>().Has(pickup);

    /// <inheritdoc />
    public bool HasCapsule(MultiProbeCapsule capsule) => _families.Of<PlayerMultiProbes>().HasCapsule(capsule);

    /// <summary>Pickup channels open now (or on the way).</summary>
    public int PickupChannelsInUse => _families.Of<PlayerPickups>().ChannelsInUse;

    /// <summary>Whether this client has a downed raider's flare launcher open.</summary>
    /// <param name="flare">Flare index.</param>
    /// <returns>True from the launcher's spawn reaching the client until its channel closes.</returns>
    public bool HasFlareLauncher(int flare) => _families.Of<PlayerFlares>().HasLauncher(flare);

    /// <summary>Whether this client has a downed raider's flare open.</summary>
    /// <param name="flare">Flare index.</param>
    /// <returns>True from the flare's spawn reaching the client until its channel closes.</returns>
    public bool HasFlare(int flare) => _families.Of<PlayerFlares>().HasFlare(flare);

    /// <summary>Flare launcher and flare channels open now (or on the way).</summary>
    public int FlareChannelsInUse => _families.Of<PlayerFlares>().ChannelsInUse;

    /// <summary>Missile channels open now (or on the way).</summary>
    public int MissileChannelsInUse => _families.Of<PlayerMissiles>().ChannelsInUse;

    /// <summary>Channels of arriving ARCs' smoke trails open now (or on the way).</summary>
    public int ArrivalChannelsInUse => _families.Of<PlayerArrivals>().ChannelsInUse;

    /// <summary>Channels of burning ground open now (or on the way).</summary>
    public int FirePatchChannelsInUse => _families.Of<PlayerFirePatches>().ChannelsInUse;

    /// <summary>Channels of clouds of gas open now (or on the way).</summary>
    public int GasCloudChannelsInUse => _families.Of<PlayerGasClouds>().ChannelsInUse;

    /// <summary>Channels of ARCs' mines, pods and seekers open now (or on the way).</summary>
    public int ArcHazardChannelsInUse => _families.Of<PlayerArcHazards>().ChannelsInUse;

    /// <summary>Requests received on pickup interactions, oldest first, as pickup:request@input frame.</summary>
    public IReadOnlyList<string> PickupRequests => _families.Of<PlayerPickups>().Requests;

    /// <summary>What happened to the raid's pickups, oldest first.</summary>
    public IReadOnlyList<string> PickupEvents => _raid.Pickups.Events;

    /// <summary>ARCs whose actor and ability system this client has.</summary>
    public int ArcsReady => _families.Of<PlayerArcs>().Ready;

    /// <summary>ARC blackboard frames sent to this client after the first ones, and how many it confirmed.</summary>
    public (int Sent, int Confirmed) ArcFrames => _families.Of<PlayerArcs>().Frames;

    /// <summary>Whether this client has an ARC.</summary>
    /// <param name="arc">ARC index.</param>
    /// <returns>True from the ability system's content until the channel closes.</returns>
    public bool HasArc(int arc) => _families.Of<PlayerArcs>().Has(arc);

    /// <summary>ARC channels open now (or on the way).</summary>
    public int ArcChannelsInUse => _families.Of<PlayerArcs>().ChannelsInUse;

    /// <summary>ARCs whose channel the client refused, as index@stage.</summary>
    public IReadOnlyList<string> ArcFailures => _families.Of<PlayerArcs>().Failures;

    /// <summary>Counts of the damage the raid's ARCs took (raid-wide).</summary>
    public ArcDamageCounts ArcDamage => _raid.Arcs.DamageCounts;

    /// <summary>Extraction points whose state and buttons this client has.</summary>
    public int ExtractionPointsReady => _families.Of<PlayerExtractionPoints>().Ready;

    /// <summary>
    /// Extraction point states this client has, by index: the state (Called while the call press runs) and the
    /// server world time it started, with the descend switch held (+switch@press, ~hold@hold start once the hold runs)
    /// or, once the extraction point left, the one that sent it (^switch).
    /// </summary>
    public string ExtractionPointStates => _families.Of<PlayerExtractionPoints>().States;

    /// <summary>Calls of an extraction point by this player.</summary>
    public int ExtractionCalls => _families.Of<PlayerExtractionPoints>().Calls;

    /// <summary>Extraction point state changes this client got, oldest first, as index:state@server time (see <see cref="ExtractionPointStates"/>).</summary>
    public IReadOnlyList<string> ExtractionPointChanges => _families.Of<PlayerExtractionPoints>().Changes;

    /// <summary>Descend holds started by this player.</summary>
    public int Descents => _families.Of<PlayerExtractionPoints>().Descents;

    /// <summary>Descend holds this player stopped by moving.</summary>
    public int CancelledDescents => _families.Of<PlayerExtractionPoints>().CancelledDescents;

    /// <summary>Descend holds of this player that sent an extraction point off.</summary>
    public int CompletedDescents => _families.Of<PlayerExtractionPoints>().CompletedDescents;

    /// <summary>
    /// Players inside each extraction point when it last left (its doors closed), as index@server time the doors started
    /// closing:user ids.
    /// </summary>
    public string ExtractionDepartures => string.Join(", ", _raid.Extraction.Points
        .Select(point => (point.Index, Departure: _raid.ExtractionStates.Departure(point.Index)))
        .Where(entry => entry.Departure is not null)
        .Select(entry => $"{entry.Index}@{entry.Departure!.At.ToString("0.000", CultureInfo.InvariantCulture)}:{string.Join(' ', entry.Departure.Players)}"));

    /// <summary>Raider hatches whose state and interactions this client has.</summary>
    public int HatchesReady => _families.Of<PlayerHatches>().Ready;

    /// <summary>Raider hatch states this client has, by hatch index, as hatch:state@server world time it started.</summary>
    public string HatchStates => _families.Of<PlayerHatches>().States;

    /// <summary>Raider hatches unlocked by this player.</summary>
    public int HatchUnlocks => _families.Of<PlayerHatches>().Unlocks;

    /// <summary>Hatch unlock presses refused because the player lacked the key.</summary>
    public int MissingHatchKeys => _families.Of<PlayerHatches>().MissingKeys;

    /// <summary>Times this player started leaving through a raider hatch.</summary>
    public int HatchExits => _families.Of<PlayerHatches>().Exits;

    /// <summary>MultiProbe consoles whose state this client has.</summary>
    public int ProbesReady => _families.Of<PlayerMultiProbes>().Ready;

    /// <summary>
    /// The MultiProbe points this client has, as console:state@server world time it started, then each capsule as
    /// #number:state@the time its animation ends+players in its pods.
    /// </summary>
    public string ProbeStates => _families.Of<PlayerMultiProbes>().States;

    /// <summary>
    /// What this player did with the MultiProbe points: capsules called, times they started to get into a pod, stopped by
    /// moving, were in one and got out again.
    /// </summary>
    public string ProbeUse
    {
        get
        {
            PlayerMultiProbes probes = _families.Of<PlayerMultiProbes>();
            return $"calls={probes.Calls} entries={probes.Entries} cancelled={probes.CancelledEntries} boardings={probes.Boardings} exits={probes.Exits}";
        }
    }

    /// <summary>
    /// The Hidden Bunker: the antennas this client has, those activated in the raid, this player's holds that succeeded or
    /// were cancelled, and the consoles this client has and those whose data was retrieved; empty in a raid without it.
    /// </summary>
    public string Bunker
    {
        get
        {
            PlayerHiddenBunker antennas = _families.Of<PlayerHiddenBunker>();
            return _raid.Bunker is { } bunker
                ? $"ready={antennas.Ready} activated={bunker.Activations} opened={bunker.Opened} completed={antennas.Completed} cancelled={antennas.Cancelled}"
                    + $" consoles={ConsolesReady} retrieved={_raid.Downloads?.Retrieved.Count}"
                : "";
        }
    }

    /// <summary>
    /// The map's power circuits, such as the Locked Gate's: the switches and relays this client has, the switches turned on in
    /// the raid and by this player, and uses refused for want of an item; empty in a raid without any.
    /// </summary>
    public string Circuits
    {
        get
        {
            PlayerPowerCircuits devices = _families.Of<PlayerPowerCircuits>();
            return _raid.Circuits is { } circuits ? $"ready={devices.Ready} on={circuits.Engaged} own={devices.Engaged} missingItems={devices.MissingItems}" : "";
        }
    }

    /// <summary>
    /// The map's generators, such as the launch towers': those this client has, those that are on, the drop boxes this player
    /// filled, the generators they turned on, and uses of a box refused for want of an object; empty in a raid without any.
    /// </summary>
    public string Generators
    {
        get
        {
            PlayerPowerGenerators own = _families.Of<PlayerPowerGenerators>();
            return _raid.Generators is { } generators
                ? $"ready={own.Ready} on={generators.Running} filled={own.Filled} started={own.Started} emptyHands={own.EmptyHands}"
                : "";
        }
    }

    /// <summary>
    /// The lockers in the Harvester: those this client has, those that are breached, the ones this player breached, and their
    /// breaches and searches that were broken off; empty in a raid without any.
    /// </summary>
    public string Lockers
    {
        get
        {
            PlayerHarvesterLockers own = _families.Of<PlayerHarvesterLockers>();
            return _raid.Lockers is { } lockers
                ? $"ready={own.Ready} open={Enumerable.Range(0, lockers.Count).Count(index => lockers.Get(index).Breached)} breached={own.Breached} cancelled={own.Cancelled}"
                : "";
        }
    }

    /// <summary>
    /// The core of the Harvester: what it does and how often it vented; the boxes and weak points this client has; the boxes with a
    /// cell and the weak points destroyed; the hatches this player opened, the cells they put in, uses of a box refused for want of a
    /// cell, and their searches of the core that were broken off. Empty in a raid without any.
    /// </summary>
    public string HarvesterCore
    {
        get
        {
            PlayerHarvesterBoxes boxes = _families.Of<PlayerHarvesterBoxes>();
            PlayerHarvesterCore own = _families.Of<PlayerHarvesterCore>();
            return _raid.HarvesterCore is { } core
                ? $"ready={own.Ready} state={core.State} ventings={core.Ventings} boxes={boxes.Ready} weakPoints={own.WeakPoints} loaded={core.Loaded} destroyed={core.Destroyed}"
                    + $" opened={boxes.Opened} cells={boxes.Loaded} emptyHands={boxes.EmptyHands} cancelled={own.Cancelled}"
                : "";
        }
    }

    /// <summary>
    /// The extractors ARCs brought down: those there are and those this client has, the hatches this player breached or broke
    /// off, the descents this client refused, and what each extractor is doing; empty in a raid without any.
    /// </summary>
    public string Extractors
    {
        get
        {
            PlayerLandedExtractors own = _families.Of<PlayerLandedExtractors>();
            return _raid.Extractors is { } extractors
                ? $"landed={extractors.Count} ready={own.Ready} breached={own.Breached} cancelled={own.Cancelled}"
                    + $" refusedDescents={own.RefusedDescents} states={string.Join(',', Enumerable.Range(0, extractors.Count).Select(index => extractors.Get(index).State))}"
                : "";
        }
    }

    /// <summary>
    /// The panels with an Emperor Beacon: those this client has, those this player looked into, the searches they broke off, and
    /// the panels that are not shut; empty on a map without any.
    /// </summary>
    public string BeaconPanels
    {
        get
        {
            PlayerBeaconPanels own = _families.Of<PlayerBeaconPanels>();
            return _raid.BeaconPanels is { } panels
                ? $"ready={own.Ready} opened={own.Opened} cancelled={own.Cancelled}"
                    + $" open={string.Join(',', Enumerable.Range(0, panels.Count).Where(panel => panels.Get(panel).State != BeaconPanelState.Closed))}"
                : "";
        }
    }

    /// <summary>
    /// The boxes on the launch towers: those this client has, those this player turned on and looked into, the holds and searches
    /// they broke off, and what each box is doing; empty in a raid without any.
    /// </summary>
    public string TowerBoxes
    {
        get
        {
            PlayerLaunchTowerBoxes own = _families.Of<PlayerLaunchTowerBoxes>();
            return _raid.TowerBoxes is { } boxes
                ? $"ready={own.Ready} started={own.Started} opened={own.Opened} cancelled={own.Cancelled}"
                    + $" states={string.Join(',', Enumerable.Range(0, boxes.Count).Select(box => boxes.Get(box).Loot))}"
                : "";
        }
    }

    /// <summary>
    /// The wrecks of ARCs the map places: those this client has, the hatches this player breached, the containers they were the
    /// first to look into, and the breaches and searches they broke off; empty in a raid without any.
    /// </summary>
    public string Husks => _raid.Husks is null ? "" : Wrecks(_families.Of<PlayerHusks>());

    /// <summary>The same of the wrecks that spawners put on the map; empty in a raid without any.</summary>
    public string CrashedArcs => _raid.CrashedArcs is null ? "" : Wrecks(_families.Of<PlayerCrashedArcs>());

    /// <summary>The same of the loot containers aboard the Frigate; empty in a raid without any.</summary>
    public string FrigateContainers => _raid.FrigateContainers is null ? "" : Wrecks(_families.Of<PlayerFrigateContainers>());

    /// <summary>The same of the ARC Probes that land, with what each is doing now; empty in a raid without any.</summary>
    public string LandedProbes => _raid.LandedProbes is { } probes
        ? $"{Wrecks(_families.Of<PlayerLandedProbes>())} states={string.Join(',', Enumerable.Range(0, probes.States.Count).Select(probe => probes.Get(probe)?.State.ToString() ?? "-"))}"
        : "";

    /// <summary>
    /// The buried loot: the containers that lie or lay buried and how many raiders dug up, this player's finds and digs, and the
    /// mines that came up, those this client has and those this player disarmed; empty in a raid without any.
    /// </summary>
    public string BuriedLoot
    {
        get
        {
            PlayerBuriedMines mines = _families.Of<PlayerBuriedMines>();
            return _raid.Loot.Buried.Count == 0 && _raid.BuriedMines.All.Count == 0
                ? ""
                : $"buried={_raid.Loot.Buried.Count} dug={_raid.Buried.DugUp} found={_raid.Buried.FoundBy(_member.Id).Count()} own={_families.Of<PlayerDigs>().DugUp}"
                    + $" mines={_raid.BuriedMines.All.Count} ready={mines.Ready} disarmed={mines.Disarmed}";
        }
    }

    /// <summary>
    /// The map's supply depots: those this client has, the crates raiders brought in the raid and this player's among them, the
    /// times this player looked into one, came to a hatch without a crate, and broke off; empty in a raid without any.
    /// </summary>
    public string SupplyDepots
    {
        get
        {
            PlayerSupplyDepots own = _families.Of<PlayerSupplyDepots>();
            return _raid.SupplyDepots is { } depots
                ? $"ready={own.Ready} deliveries={depots.Deliveries} delivered={own.Delivered} opened={own.Opened} emptyHands={own.EmptyHands} cancelled={own.Cancelled}"
                : "";
        }
    }

    /// <summary>The map's flocks of birds: those this client has and those a raider scared in the raid; empty on a map without any.</summary>
    public string BirdFlocks => _raid.BirdFlocks is { } flocks ? $"ready={_families.Of<PlayerBirdFlocks>().Ready} disturbed={flocks.Disturbed}/{flocks.Count}" : "";

    /// <summary>
    /// The raid's flash freezes: whether this client has the actor that brings them, the lamps it has, the middle of the area
    /// there is one over, and when the last one started and ended; empty in a raid without any.
    /// </summary>
    public string FlashFreezes
    {
        get
        {
            PlayerFlashFreezes own = _families.Of<PlayerFlashFreezes>();
            return _raid.FlashFreezes is { View: var view } freezes
                ? $"ready={own.Ready} lamps={own.Lamps} over={(view.Area is { } area ? freezes.Design.Areas[area].Center : "none")} started={view.StartedAt:F0} ended={view.EndedAt:F0}"
                : "";
        }
    }

    /// <summary>The map's walls of ice: those this client has, and those that are not whole with their health; empty on a map without any.</summary>
    public string IceBlockers => _raid.IceBlockers is { } walls
        ? $"ready={_families.Of<PlayerIceBlockers>().Ready}/{walls.Count} hurt={string.Join(' ', Enumerable.Range(0, walls.Count).Select(wall => (Wall: wall, View: walls.View(wall))).Where(shown => shown.View.State != IceBlockerState.Complete).Select(shown => $"{shown.Wall}:{shown.View.State}:{shown.View.Health:F1}"))}"
        : "";

    /// <summary>
    /// The objects placed for quests in the levels this client shows: those whose prompts it has switched off, the channels in use
    /// for others, and those it did not find; empty on a map without any.
    /// </summary>
    public string QuestObjects
    {
        get
        {
            PlayerQuestObjects own = _families.Of<PlayerQuestObjects>();
            return _raid.QuestObjects.Count > 0 ? $"ready={own.Ready} channels={own.ChannelsInUse} failed={own.Failed}" : "";
        }
    }

    /// <summary>
    /// The goals of the player's quests: how many the raid counts now, the uses of quest objects they completed, and by its id each
    /// goal the raid changed; empty for a player on no quest.
    /// </summary>
    public string QuestGoals => _member.Quests is { Goals.IsEmpty: false } quests
        ? string.Join(' ', (string[])[$"open={quests.Open.Count()}", $"used={_families.Of<PlayerQuestObjects>().Used}", .. quests.Changed.Select(goal => $"{goal.Goal.Id}={goal.Total}/{goal.Goal.Amount}")])
        : "";

    /// <summary>
    /// The Emperor Beacons raiders set down and their drops: those this client has, the drops this player breached, and the
    /// breaches and searches they broke off; empty in a raid where nobody set one down.
    /// </summary>
    public string BeaconDrops
    {
        get
        {
            PlayerBeaconDrops own = _families.Of<PlayerBeaconDrops>();
            return _raid.Beacons.All.Count > 0
                ? $"beacons={_families.Of<PlayerBeacons>().Ready} drops={own.Ready} breached={own.Breached} cancelled={own.Cancelled}"
                : "";
        }
    }

    /// <summary>
    /// The debris of those drops: the pieces so far, those this client has, the ones this player looked into, and the searches
    /// they broke off; empty in a raid where none fell.
    /// </summary>
    public string BeaconDebris
    {
        get
        {
            PlayerDebris own = _families.Of<PlayerDebris>();
            return _raid.Debris.Count > 0 ? $"pieces={_raid.Debris.Count} ready={own.Ready} opened={own.Opened} cancelled={own.Cancelled}" : "";
        }
    }

    /// <summary>Antennas of the Hidden Bunker whose state this client has.</summary>
    public int AntennasReady => _families.Of<PlayerHiddenBunker>().Ready;

    /// <summary>Consoles of the Hidden Bunker whose state this client has.</summary>
    public int ConsolesReady => _families.Of<PlayerBunkerDownloads>().Ready;

    /// <summary>
    /// This player's departure, as extraction point@server time it left (or hatch and its index), then each end-of-round step with its
    /// server time: transition (the client starts its end of round), ready (the client is ready for it), end (the end
    /// of round sent) or fallback (no ready in time: sent back to the main menu). Empty before a departure.
    /// </summary>
    public string Departure => _departure.Summary;

    /// <summary>Requests received on extraction point buttons, oldest first, as extraction point/button request@input frame.</summary>
    public IReadOnlyList<string> ExtractionRequests => _families.Of<PlayerExtractionPoints>().Requests;

    /// <summary>
    /// Presses on no target or on an object the server does not know, oldest first, as target request@input frame.
    /// </summary>
    public IReadOnlyList<string> UnknownInteractionRequests => _unknownRequests;

    /// <summary>
    /// Presses refused because the character was downed (on an interaction a downed character may not use) or dead,
    /// oldest first, as life state target request@input frame.
    /// </summary>
    public IReadOnlyList<string> RefusedInteractionRequests => _refusedRequests;

    /// <summary>
    /// Bullet hits this player's client reported, by what they landed on (an ARC, anything else known, a spawned actor
    /// the client was never given, or another player's character), and bullet proxy calls that did not decode.
    /// </summary>
    public (int Arc, int Player, int World, int Unresolved, int Undecoded) BulletHitCounts =>
        (_bullets.ArcHits, _bullets.PlayerHits, _bullets.WorldHits, _bullets.UnresolvedHits, _bullets.Undecoded);

    /// <summary>
    /// Client calls received and not handled yet, by name; what comes on the channel of one of the server's own actors counts as
    /// <c>channel:</c> and its number. Once there are <see cref="MaxIgnoredCallNames"/> names, calls by any further name are
    /// counted together under <c>other</c>.
    /// </summary>
    public IReadOnlyDictionary<string, int> IgnoredCalls => _ignoredCalls;

    private static string Wrecks(PlayerWrecks own) => $"ready={own.Ready} breached={own.Breached} opened={own.Opened} cancelled={own.Cancelled}";
}
