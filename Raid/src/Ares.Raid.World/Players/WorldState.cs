using System.Globalization;
using Ares.Raid.Transport;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>A server actor.</summary>
/// <param name="Guid">Its dynamic id.</param>
/// <param name="ClassPath">Its class.</param>
/// <param name="Location">Spawn location.</param>
/// <param name="Properties">Initial property values by member path.</param>
/// <param name="Rotation">Spawn rotation in degrees.</param>
public sealed record WorldActor(ulong Guid, string ClassPath, Vector3D Location, IReadOnlyDictionary<string, object?> Properties, Rotator Rotation = default);

/// <summary>A player's server actors and components.</summary>
/// <param name="Principal">The player.</param>
/// <param name="Controller">Player controller.</param>
/// <param name="PlayerState">Player state.</param>
/// <param name="Pawn">Character.</param>
/// <param name="Appearance">The character's appearance component.</param>
/// <param name="AbilitySystem">The character's ability system component.</param>
/// <param name="AttributeSets">Attribute sets the ability system owns, in <see cref="CharacterDefaults.AttributeSets"/> order.</param>
/// <param name="Correction">The controller's input-correction component.</param>
public sealed record WorldPlayer(
    SessionPrincipal Principal,
    ulong Controller,
    ulong PlayerState,
    ulong Pawn,
    ulong Appearance,
    ulong AbilitySystem,
    IReadOnlyList<ulong> AttributeSets,
    ulong Correction)
{
    /// <summary>The player's squad actor.</summary>
    public ulong Squad { get; init; }

    /// <summary>The replicated member inside the squad.</summary>
    public ulong SquadMember { get; init; }

    /// <summary>The player's place in their squad (their place in the party, leader first), which picks their squad colour.</summary>
    public int SquadSlot { get; init; }

    /// <summary>The character's inventory component.</summary>
    public ulong Inventory { get; init; }

    /// <summary>The character's health and shield component.</summary>
    public ulong Health { get; init; }

    /// <summary>The character's interactor component.</summary>
    public ulong Interactor { get; init; }

    /// <summary>The controller's end-of-round component.</summary>
    public ulong EndOfRound { get; init; }

    /// <summary>The character's component ARCs target (<see cref="ArcAiState.TargetComponentName"/>).</summary>
    public ulong AiTarget { get; init; }

    /// <summary>The controller's bullet proxy component (<see cref="BulletProxyCall.ComponentName"/>).</summary>
    public ulong BulletProxy { get; init; }

    /// <summary>The character's emote component (<see cref="EmoteProtocol.ComponentName"/>).</summary>
    public ulong Emote { get; init; }

    /// <summary>The character's crafting component (<see cref="FieldWorkProtocol.CraftingComponent"/>).</summary>
    public ulong FieldCrafting { get; init; }

    /// <summary>The character's repair component (<see cref="FieldWorkProtocol.RepairComponent"/>).</summary>
    public ulong FieldRepair { get; init; }

    /// <summary>The character's tagging component (<c>TaggingComponent</c>) used for Tracker Rounds marks.</summary>
    public ulong Tagging { get; init; }

    /// <summary>The character's component that says what it carries (<see cref="Carryables.Courier"/>).</summary>
    public ulong Courier { get; init; }

    /// <summary>The character's component that keeps to playable areas (<see cref="PlayableAreaClasses.AgentComponentName"/>).</summary>
    public ulong PlayableAreaAgent { get; init; }

    /// <summary>The controller's announcement component (<see cref="StageTimeAnnouncements.ComponentName"/>).</summary>
    public ulong Announcements { get; init; }

    /// <summary>The controller's quest component (<see cref="PlayerClasses.QuestComponent"/>).</summary>
    public ulong Quests { get; init; }

    /// <summary>The controller's component for the Trials (<see cref="PlayerClasses.TrialComponent"/>).</summary>
    public ulong Trials { get; init; }

    /// <summary>The controller's Codex component (<see cref="PlayerClasses.CodexComponent"/>).</summary>
    public ulong Codex { get; init; }

    /// <summary>The components the raid's map condition grants the character, in the order of <see cref="WorldImports.RoundComponents"/>.</summary>
    public IReadOnlyList<ulong> RoundComponents { get; init; } = [];

    /// <summary>
    /// Network ids of the objects of the items the character can hold when it joins, keyed by their inventory identities.
    /// </summary>
    public IReadOnlyDictionary<Guid, ulong> HeldItems { get; init; } = new Dictionary<Guid, ulong>();

    /// <summary>Whether the client confirmed possessing its character.</summary>
    public bool PossessionAcknowledged { get; init; }
}

/// <summary>
/// The server actors of one raid: the game state and each player's controller, player state and character
/// with their components. Builds the content each actor and component replicates.
/// </summary>
public sealed partial class WorldState
{
    // Replication id of the spawn-in effect in a character's active effects.
    private const int SpawnInEffectId = 1;

    // Durability of an unworn item, an item object's default.
    private const double FullDurability = 1.0;

    private readonly Lock _lock = new();
    private readonly WorldImports _imports;
    private readonly MapGameMode _gameMode;
    private readonly string _gameModeTag;
    private readonly bool _onboarding;
    private readonly Dictionary<ulong, WorldActor> _actors = [];
    private readonly Dictionary<long, WorldPlayer> _players = [];

    // Each party's squad, keyed by its leader.
    private readonly Dictionary<long, WorldActor> _squads = [];
    private ulong _nextGuid = 2;

    /// <summary>Creates the world with its game state: begun play, match in progress, raid in its first phase.</summary>
    /// <param name="replication">Replication context of the world.</param>
    /// <param name="imports">The world's static exports.</param>
    /// <param name="gameData">The game data: the map's game mode and the shield's health.</param>
    /// <param name="matchId">Match id of the reservation.</param>
    /// <param name="sessionSeed">Session seed (0 to 2^31 - 1).</param>
    /// <param name="timer">The raid's session timer.</param>
    /// <param name="condition">The map condition the raid is under, or null for a regular raid. Clients find its title and rules by its asset id.</param>
    public WorldState(ReplicationContext replication, WorldImports imports, RaidGameData gameData, string matchId, int sessionSeed, RaidTimer timer,
        RoundConfiguration? condition = null)
    {
        ArgumentNullException.ThrowIfNull(timer);
        Replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _imports = imports ?? throw new ArgumentNullException(nameof(imports));
        ArgumentNullException.ThrowIfNull(gameData);
        _gameMode = gameData.Map.GameMode;
        _gameModeTag = OnboardingMap.GameModeTag(gameData.Map);
        _onboarding = gameData.Map.Onboarding is not null;
        PawnClass = OnboardingMap.Pawn(gameData.Map).Class;
        MatchId = matchId ?? throw new ArgumentNullException(nameof(matchId));
        ArgumentOutOfRangeException.ThrowIfNegative(sessionSeed);
        Dictionary<string, object?> properties = new(Stage(timer, hidden: _onboarding))
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.GameModeClass] = imports.Classes[_gameMode.GameModeClass],
            [PropertyNames.ReplicatedHasBegunPlay] = true,
            [PropertyNames.SessionSeed] = sessionSeed,
            [PropertyNames.LocationTag] = new GameplayTag(_gameMode.LocationTag),
            [PropertyNames.MatchState] = new NetworkName(MatchStates.InProgress, 0),
            [PropertyNames.GamePhase] = (ulong)GamePhase.PreGame,
        };
        if (condition is not null)
        {
            properties[PropertyNames.MapConditionId] = condition.AssetId;
        }

        WorldActor state = Add(_gameMode.GameState.Class, default, properties);
        Replication.Encode(state.ClassPath, state.Properties, Objects([]));
        GameState = state;
        ShutdownInfo = Next();
    }

    /// <summary>Replication context of the world.</summary>
    public ReplicationContext Replication { get; }

    /// <summary>Match id of the reservation.</summary>
    private string MatchId { get; }

    /// <summary>The game state actor.</summary>
    public WorldActor GameState { get; }

    /// <summary>The game state's channel opening.</summary>
    /// <param name="channel">Channel index.</param>
    /// <param name="worldItemClassBits">World item classes the client should load (<see cref="LootCatalog.WorldItemClassBits"/>).</param>
    /// <returns>The world actor.</returns>
    public SpawnedWorldActor GameStateActor(int channel, IReadOnlyList<ulong> worldItemClassBits)
    {
        ArgumentNullException.ThrowIfNull(worldItemClassBits);
        Dictionary<string, object?> properties = new(GameState.Properties)
        {
            [PropertyNames.PossibleWorldItemClassIndexBitFields] = worldItemClassBits.Select(word => (object?)word).ToArray(),
        };
        return new SpawnedWorldActor(
            channel,
            GameState.Guid,
            _imports.Archetypes[GameState.ClassPath],
            [.. _imports.Classes.Where(item => !_imports.HeldItemClasses.Values.Contains(item.Key) && !_imports.ShieldItemClasses.Values.Contains(item.Key))
                .Select(item => item.Value)],
            [Replication.Encode(GameState.ClassPath, properties, Objects([GameState.Guid]))]);
    }

    /// <summary>A player's actors, created at <paramref name="spawn"/> on first use.</summary>
    /// <param name="principal">The player.</param>
    /// <param name="uniqueId">The unique id the player logged in with; its player state carries it.</param>
    /// <param name="spawn">Spawn location for a new player.</param>
    /// <param name="rotation">Authored spawn rotation for a new player.</param>
    /// <param name="inventory">Carried items that need replicated gameplay objects.</param>
    /// <param name="party">
    /// The player's party, leader first; its members share one squad, each in the slot of their place in it. Null for a
    /// party of one.
    /// </param>
    /// <returns>The player.</returns>
    public WorldPlayer PlayerFor(SessionPrincipal principal, UniqueNetId uniqueId, Vector3D spawn, Rotator rotation = default, RaidInventory? inventory = null,
        IReadOnlyList<long>? party = null)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(uniqueId);
        party ??= [principal.UserId];
        int slot = party.ToList().IndexOf(principal.UserId);
        if (slot < 0)
        {
            throw new ArgumentException("The player is not part of the party.", nameof(party));
        }

        lock (_lock)
        {
            if (principal.MatchId != MatchId)
            {
                throw new InvalidPacketException("Player does not belong to this world");
            }

            if (_players.TryGetValue(principal.UserId, out WorldPlayer? existing))
            {
                return existing;
            }

            ulong controller = _nextGuid;
            ulong playerState = controller + 2;
            ulong pawn = controller + 4;
            Dictionary<string, object?> controllerValues = new()
            {
                [PropertyNames.Role] = (ulong)NetRole.Authority,
                [PropertyNames.RemoteRole] = (ulong)NetRole.AutonomousProxy,
                [PropertyNames.Pawn] = pawn,
                [PropertyNames.PlayerState] = playerState,
                [PropertyNames.SpawnLocation] = spawn,
                [$"{PropertyNames.GameModeInfo}.{PropertyNames.Identifier}"] = new GameplayTag(_gameModeTag),
                [$"{PropertyNames.GameModeInfo}.{PropertyNames.Location}"] = new GameplayTag(_gameMode.LocationTag),
                [PropertyNames.IsServerReady] = true,
            };
            Dictionary<string, object?> stateValues = new()
            {
                [PropertyNames.Role] = (ulong)NetRole.Authority,
                [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
                [PropertyNames.Owner] = controller,
                [PropertyNames.PlayerId] = _players.Count,
                [PropertyNames.UniqueId] = uniqueId,
                [PropertyNames.PioneerCharacter] = pawn,
                [PropertyNames.CurrentPawn] = pawn,
            };
            Dictionary<string, object?> pawnValues = new()
            {
                [PropertyNames.Role] = (ulong)NetRole.Authority,
                [PropertyNames.RemoteRole] = (ulong)NetRole.AutonomousProxy,
                [PropertyNames.Owner] = controller,
                [PropertyNames.Controller] = controller,
                [PropertyNames.PlayerState] = playerState,
                [PropertyNames.ReplicateMovement] = false,
                [PropertyNames.Hidden] = false,
            };

            Add(PlayerClasses.PlayerController.Class, default, controllerValues);
            Add(PlayerClasses.PlayerState.Class, default, stateValues);
            Add(PawnClass, spawn, pawnValues, rotation);
            ulong appearance = Next();
            ulong abilitySystem = Next();
            ulong[] sets = [.. CharacterDefaults.AttributeSets.Select(_ => Next())];
            ulong correction = Next();
            WorldActor squad = SquadOf(party[0]);
            ulong member = Next();
            stateValues[PropertyNames.Squad] = squad.Guid;
            stateValues[PropertyNames.SquadSlotIndex] = slot;
            foreach (ulong guid in (ulong[])[controller, playerState, pawn])
            {
                WorldActor actor = _actors[guid];
                Replication.Encode(actor.ClassPath, actor.Properties, Objects([controller, playerState, pawn, squad.Guid]));
            }

            WorldPlayer player = new(principal, controller, playerState, pawn, appearance, abilitySystem, sets, correction)
            {
                Squad = squad.Guid,
                SquadMember = member,
                SquadSlot = slot,
                Inventory = Next(),
                Health = Next(),
                HeldItems = inventory?.Containers.SelectMany(container => container.Items)
                    .OfType<ContainerItem>().Where(item => _imports.HeldItemClasses.ContainsKey(item.AssetIndex))
                    .ToDictionary(item => item.Id, _ => Next()) ?? [],
            };
            player = player with { Interactor = Next(), EndOfRound = Next(), AiTarget = Next(), BulletProxy = Next(), Emote = Next(), PlayableAreaAgent = Next(), Announcements = Next() };
            player = player with { FieldCrafting = Next(), FieldRepair = Next(), Tagging = Next() };
            player = player with { RoundComponents = [.. _imports.RoundComponents.Select(_ => Next())] };
            player = player with { Courier = Next(), Quests = Next(), Codex = Next(), Trials = Next() };
            _players[principal.UserId] = player;
            return player;
        }
    }

    /// <summary>A player's current actors.</summary>
    /// <param name="principal">The player.</param>
    /// <returns>The player.</returns>
    public WorldPlayer Player(SessionPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        lock (_lock)
        {
            return _players.TryGetValue(principal.UserId, out WorldPlayer? player) && player.Principal == principal
                ? player
                : throw new InvalidPacketException("Connection has no player in this world");
        }
    }

    /// <summary>A player's actors, if that player has joined the world.</summary>
    /// <param name="userId">The player's user id.</param>
    /// <returns>The player, or null.</returns>
    public WorldPlayer? FindPlayer(long userId)
    {
        lock (_lock)
        {
            return _players.GetValueOrDefault(userId);
        }
    }

    /// <summary>Updates a reconnecting player's pawn transform and controller spawn location.</summary>
    /// <param name="player">The player's existing world actors.</param>
    /// <param name="location">The capsule centre where the character spawns on reconnect.</param>
    /// <param name="rotation">The facing rotation to restore.</param>
    internal void UpdatePawnSpawn(WorldPlayer player, Vector3D location, Rotator rotation)
    {
        ArgumentNullException.ThrowIfNull(player);
        lock (_lock)
        {
            WorldActor pawn = _actors[player.Pawn];
            _actors[player.Pawn] = pawn with { Location = location, Rotation = rotation };
            WorldActor controller = _actors[player.Controller];
            Dictionary<string, object?> properties = new(controller.Properties)
            {
                [PropertyNames.SpawnLocation] = location,
            };
            _actors[player.Controller] = controller with { Properties = properties };
        }
    }

    /// <summary>The player whose character an ARC targets.</summary>
    /// <param name="target">The character's <see cref="ArcAiState.TargetComponentName"/> component.</param>
    /// <returns>The player, or null.</returns>
    public WorldPlayer? FindAiTarget(ulong target)
    {
        lock (_lock)
        {
            return target == 0 ? null : _players.Values.FirstOrDefault(player => player.AiTarget == target);
        }
    }

    /// <summary>Names the character's component ARCs target, so an ARC's AI state can name the character as its target.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports.</returns>
    public static ObjectExports AiTargetExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new ObjectExports([
            new DynamicActorExport(player.Pawn),
            new StableSubobjectExport(player.AiTarget, player.Pawn, ArcAiState.TargetComponentName, 0),
        ]);
    }

    /// <summary>
    /// Another player's player state as an observer sees it: simulated, with its id and unique id; a squadmate's also
    /// names their squad and slot.
    /// </summary>
    /// <param name="other">The observed player.</param>
    /// <param name="squadmate">Whether the observer shares the other player's squad, which the observer's client then has.</param>
    /// <returns>The opening properties.</returns>
    public ActorContentBlock ObservedPlayerStateProperties(WorldPlayer other, bool squadmate = false)
    {
        ArgumentNullException.ThrowIfNull(other);
        WorldActor state = Actor(other.PlayerState);
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.PlayerId] = state.Properties[PropertyNames.PlayerId],
            [PropertyNames.UniqueId] = state.Properties[PropertyNames.UniqueId],
        };
        if (!squadmate)
        {
            return Replication.Encode(state.ClassPath, values, Objects([]));
        }

        values[PropertyNames.Squad] = other.Squad;
        values[PropertyNames.SquadSlotIndex] = other.SquadSlot;
        return Replication.Encode(state.ClassPath, values, Objects([other.Squad]));
    }

    /// <summary>
    /// Another player's character as an observer sees it: a simulated proxy linked to its player state, with its
    /// aim pitch; its movement arrives in blackboard frames. The client compares squads through the last relevant player state
    /// when it offers the revive or the knockout of a downed character.
    /// </summary>
    /// <param name="other">The observed player.</param>
    /// <param name="pitch">Aim pitch, compressed (see <see cref="CompressedPitch"/>).</param>
    /// <returns>The opening properties.</returns>
    public ActorContentBlock ObservedPawnProperties(WorldPlayer other, ushort pitch = 0)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Replication.Encode(PawnClass, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.PlayerState] = other.PlayerState,
            [PropertyNames.ReplicateMovement] = false,
            [PropertyNames.Hidden] = false,
            [PropertyNames.RemoteViewPitch16] = pitch,
            [PropertyNames.LastRelevantPlayerState] = other.PlayerState,
        }, Objects([other.PlayerState]));
    }

    /// <summary>Another player's aim pitch, as an observer's copy of the character receives it.</summary>
    /// <param name="pitch">Aim pitch, compressed (see <see cref="CompressedPitch"/>).</param>
    /// <returns>The character's properties.</returns>
    public ActorContentBlock ObservedPitch(ushort pitch) =>
        Replication.Encode(PawnClass, new Dictionary<string, object?> { [PropertyNames.RemoteViewPitch16] = pitch }, Objects([]));

    /// <summary>An aim pitch as the pawn replicates it: 65536 steps per turn, negative angles wrapped.</summary>
    /// <param name="radians">Pitch in radians, positive up.</param>
    /// <returns>The compressed pitch.</returns>
    public static ushort CompressedPitch(double radians) => (ushort)((int)Math.Round(radians * 32768 / Math.PI) & 0xFFFF);

    /// <summary>One content block with properties followed by field payloads (a blackboard frame).</summary>
    /// <param name="properties">Property content (with its layout flag).</param>
    /// <param name="fields">Field content (without layout).</param>
    /// <returns>The merged block.</returns>
    public static ActorContentBlock Merge(ActorContentBlock properties, ActorContentBlock fields)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(fields);
        if (!properties.HasRepLayout || fields.HasRepLayout)
        {
            throw new InvalidPacketException("Merging needs a property block and a field block");
        }

        BitWriter writer = new();
        writer.WriteBits(properties.Payload, properties.PayloadBits);
        writer.WriteBits(fields.Payload, fields.PayloadBits);
        return new ActorContentBlock(writer.ToArray(), writer.Length, true);
    }

    /// <summary>Links another player's player state to its character once the observer has both.</summary>
    /// <param name="other">The observed player.</param>
    /// <returns>The player-state properties.</returns>
    public ActorContentBlock ObservedPawnLinks(WorldPlayer other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Replication.Encode(PlayerClasses.PlayerState.Class, new Dictionary<string, object?>
        {
            [PropertyNames.PioneerCharacter] = other.Pawn,
            [PropertyNames.CurrentPawn] = other.Pawn,
        }, Objects([other.PlayerState, other.Pawn]));
    }

    /// <summary>An actor.</summary>
    /// <param name="guid">Its id.</param>
    /// <returns>The actor.</returns>
    public WorldActor Actor(ulong guid)
    {
        lock (_lock)
        {
            return _actors.TryGetValue(guid, out WorldActor? actor) ? actor : throw new InvalidPacketException("Unknown world actor");
        }
    }

    /// <summary>Object ids with their classes, as a codec needs them.</summary>
    /// <param name="guids">Mapped actor ids.</param>
    /// <returns>The mapping.</returns>
    public Dictionary<ulong, string> Objects(IEnumerable<ulong> guids)
    {
        ArgumentNullException.ThrowIfNull(guids);
        lock (_lock)
        {
            return guids.ToDictionary(guid => guid, guid => Actor(guid).ClassPath);
        }
    }

    /// <summary>The controller's roles and planned spawn location, applied before its BeginPlay.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The opening properties.</returns>
    public ActorContentBlock ControllerOpeningProperties(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        WorldActor controller = Actor(player.Controller);
        return Replication.Encode(controller.ClassPath, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = controller.Properties[PropertyNames.Role],
            [PropertyNames.RemoteRole] = controller.Properties[PropertyNames.RemoteRole],
            [PropertyNames.SpawnLocation] = controller.Properties[PropertyNames.SpawnLocation],
        }, Objects([]));
    }

    /// <summary>Assigns the controller's HUD before world play initializes its widgets.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The HUD assignment.</returns>
    public ActorContentBlock HudAssignment(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return Replication.Calls(Objects([player.Controller])).Call(PlayerClasses.PlayerController.Class, FunctionNames.ClientSetHud, new Dictionary<string, object?>
        {
            [PropertyNames.NewHudClass] = _imports.Classes[PlayerClasses.Hud],
        }, RpcDirection.Client);
    }

    /// <summary>
    /// The controller and player-state properties. Pawn creation follows loading; its
    /// links and readiness follow component delivery
    /// and the client's confirmation that its initial levels are loaded.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="mapped">Actor ids the client has mapped.</param>
    /// <returns>Content by actor, in order.</returns>
    public IReadOnlyList<(ulong Actor, ActorContentBlock Content)> InitialProperties(WorldPlayer player, IReadOnlyCollection<ulong> mapped)
    {
        ArgumentNullException.ThrowIfNull(player);
        Dictionary<ulong, string> objects = Objects(mapped);
        List<(ulong Actor, ActorContentBlock Content)> contents = [];
        foreach (ulong guid in (ulong[])[player.Controller, player.PlayerState])
        {
            WorldActor actor = Actor(guid);
            Dictionary<string, object?> values = new(actor.Properties);
            if (guid == player.Controller)
            {
                values.Remove(PropertyNames.Role);
                values.Remove(PropertyNames.RemoteRole);
                values.Remove(PropertyNames.SpawnLocation);
                values.Remove(PropertyNames.Pawn);
                values.Remove(PropertyNames.IsServerReady);
            }

            if (guid == player.PlayerState)
            {
                values.Remove(PropertyNames.PioneerCharacter);
                values.Remove(PropertyNames.CurrentPawn);
            }

            contents.Add((guid, Replication.Encode(actor.ClassPath, values, objects)));
        }

        return contents;
    }

    /// <summary>
    /// The character's properties for its opening, with its controller: the client knows it as its own player's
    /// character before it begins play.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="mapped">Actor ids the client has mapped, the controller and the player state among them.</param>
    /// <returns>The character's properties.</returns>
    public ActorContentBlock PawnOpeningProperties(WorldPlayer player, IReadOnlyCollection<ulong> mapped)
    {
        ArgumentNullException.ThrowIfNull(player);
        WorldActor pawn = Actor(player.Pawn);
        return Replication.Encode(pawn.ClassPath, new Dictionary<string, object?>(pawn.Properties), Objects(mapped));
    }

    /// <summary>
    /// The calls and properties that complete the player's start: the ability system's initialization notice, the
    /// view of the pawn, the pawn and ready flag together, the player-state links and a restart if needed.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="mapped">Actor ids the client has mapped.</param>
    /// <returns>Content by actor, in order.</returns>
    public IReadOnlyList<(ulong Actor, ActorContentBlock Content)> InitialCalls(WorldPlayer player, IReadOnlyCollection<ulong> mapped)
    {
        ArgumentNullException.ThrowIfNull(player);
        Dictionary<ulong, string> objects = Objects(mapped);
        RpcCodec calls = Replication.Calls(objects);
        string controllerClass = PlayerClasses.PlayerController.Class;
        return
        [
            (player.Pawn, calls.Call(PawnClass, FunctionNames.ClientPostInitializeAbilitySystem, new Dictionary<string, object?>(), RpcDirection.Client)),
            // Viewing the pawn turns the camera to the pawn's facing.
            (player.Controller, calls.Call(controllerClass, FunctionNames.ClientSetViewTarget, new Dictionary<string, object?>
            {
                [PropertyNames.A] = player.Pawn,
                [PropertyNames.TransitionParams] = new Dictionary<string, object?>
                {
                    [PropertyNames.BlendTime] = 0f,
                    [PropertyNames.BlendFunction] = (ulong)ViewTargetBlendFunction.Cubic,
                    [PropertyNames.BlendExp] = 2f,
                    [PropertyNames.LockOutgoing] = false,
                },
            }, RpcDirection.Client)),
            (player.Controller, Replication.Encode(controllerClass, new Dictionary<string, object?>
            {
                [PropertyNames.Pawn] = player.Pawn,
                [PropertyNames.IsServerReady] = true,
            }, objects)),
            (player.PlayerState, Replication.Encode(PlayerClasses.PlayerState.Class, new Dictionary<string, object?>
            {
                [PropertyNames.PioneerCharacter] = player.Pawn,
                [PropertyNames.CurrentPawn] = player.Pawn,
            }, objects)),
            (player.Controller, calls.Call(controllerClass, FunctionNames.ClientRetryClientRestart, new Dictionary<string, object?> { [PropertyNames.NewPawn] = player.Pawn }, RpcDirection.Client)),
        ];
    }

    /// <summary>Exports naming the character's inventory component.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The component exports.</returns>
    public ObjectExports InventoryExports(WorldPlayer player) => new([
        new DynamicActorExport(player.Pawn),
        new StableSubobjectExport(player.Inventory, player.Pawn, InventoryBlackboard.ComponentName, Replication.Catalog.Class(ClassPaths.InventoryComponent).Checksum),
        new StableSubobjectExport(player.Health, player.Pawn, ShieldProtocol.ComponentName, Replication.Catalog.Class(ClassPaths.HealthComponent).Checksum),
    ]);

    /// <summary>Names the character's interactor component.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports.</returns>
    public ObjectExports InteractorExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new ObjectExports([
            new DynamicActorExport(player.Pawn),
            new StableSubobjectExport(player.Interactor, player.Pawn, PawnBlackboard.InteractorComponentName, Replication.Catalog.Class(ClassPaths.InteractorComponent).Checksum),
        ]);
    }

    /// <summary>A call on the character's interactor component about one interaction.</summary>
    /// <param name="player">The player.</param>
    /// <param name="function">Client function of the interactor component.</param>
    /// <param name="interaction">The interaction component.</param>
    /// <param name="interactionClass">Its class.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent InteractorCall(WorldPlayer player, string function, ulong interaction, string interactionClass)
    {
        ArgumentNullException.ThrowIfNull(player);
        ActorContentBlock call = Replication.Calls(new Dictionary<ulong, string> { [interaction] = interactionClass })
            .Call(ClassPaths.InteractorComponent, function, new Dictionary<string, object?> { [PropertyNames.Interaction] = interaction }, RpcDirection.Client);
        return new StableSubobjectContent(player.Interactor, call);
    }

    /// <summary>A call on the character's interactor component about no interaction in particular: whichever it runs.</summary>
    /// <param name="player">The player.</param>
    /// <param name="function">Client function of the interactor component.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent InteractorCall(WorldPlayer player, string function)
    {
        ArgumentNullException.ThrowIfNull(player);
        ActorContentBlock call = Replication.Calls(Objects([]))
            .Call(ClassPaths.InteractorComponent, function, new Dictionary<string, object?> { [PropertyNames.Interaction] = 0UL }, RpcDirection.Client);
        return new StableSubobjectContent(player.Interactor, call);
    }

    /// <summary>Tells the character's interactor which interactions are special to it.</summary>
    /// <param name="player">The player.</param>
    /// <param name="access">The interactions, which the client must have named.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent InteractorAccess(WorldPlayer player, SpecialAccess access)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(access);
        IReadOnlyList<ulong> interactions = access.Interactions;
        return new StableSubobjectContent(player.Interactor, Replication.Encode(ClassPaths.InteractorComponent, new Dictionary<string, object?>
        {
            [PropertyNames.SpecialAccessInteractions] = interactions.Cast<object?>().ToArray(),
            [PropertyNames.ForcedExitInteraction] = access.WayOut ?? 0UL,
        }, interactions.ToDictionary(interaction => interaction, _ => ClassPaths.StandardInteractionComponent)));
    }

    /// <summary>Names the controller's end-of-round component.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports.</returns>
    public ObjectExports EndOfRoundExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new ObjectExports([
            new DynamicActorExport(player.Controller),
            new StableSubobjectExport(player.EndOfRound, player.Controller, PlayerClasses.EndOfRoundComponent, Replication.Catalog.Class(ClassPaths.EndOfRoundComponent).Checksum),
        ]);
    }

    /// <summary>Names the controller's bullet proxy component.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports.</returns>
    public ObjectExports BulletProxyExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new ObjectExports([
            new DynamicActorExport(player.Controller),
            new StableSubobjectExport(player.BulletProxy, player.Controller, BulletProxyCall.ComponentName, Replication.Catalog.Class(BulletProxyCall.ComponentClass).Checksum),
        ]);
    }

    /// <summary>A call on the controller's end-of-round component.</summary>
    /// <param name="player">The player.</param>
    /// <param name="function">Client function of the end-of-round component.</param>
    /// <param name="parameters">Parameter values by name.</param>
    /// <param name="objects">The classes of the objects the parameters name, by id; null when they name none.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent EndOfRoundCall(WorldPlayer player, string function, IReadOnlyDictionary<string, object?> parameters,
        IReadOnlyDictionary<ulong, string>? objects = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.EndOfRound, Replication.Calls(objects).Call(ClassPaths.EndOfRoundComponent, function, parameters, RpcDirection.Client));
    }

    /// <summary>The inventory handles that enable the client's container-state receiver.</summary>
    /// <param name="player">The player.</param>
    /// <param name="inventory">The player's containers.</param>
    /// <returns>The component properties.</returns>
    public StableSubobjectContent InventoryContent(WorldPlayer player, RaidInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(inventory);
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.Replicates] = true,
            [PropertyNames.IsActive] = true,
            [PropertyNames.EquippedLoadoutFrameItemAssetId] = inventory.FrameAssetId,
        };
        foreach ((string name, int id) in ((string, int)[])[
            (PropertyNames.Loadout, inventory.Loadout),
            (PropertyNames.Backpack, inventory.Backpack),
            (PropertyNames.Belt, inventory.Belt),
            (PropertyNames.SafePouch, inventory.SafePouch),
            (PropertyNames.Auxiliary, inventory.Auxiliary),
        ])
        {
            values[$"{name}.{PropertyNames.Id}"] = id;
            values[$"{name}.{PropertyNames.Revision}"] = (ushort)0;
        }

        return new StableSubobjectContent(player.Inventory, Replication.Encode(ClassPaths.InventoryComponent, values, Objects([])));
    }

    /// <summary>
    /// Creates a held item's gameplay object on the player controller's channel, owned by the character, with its item base
    /// members (<see cref="ItemObjectValues"/>).
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="item">The held item.</param>
    /// <param name="itemObject">Network id of the object.</param>
    /// <returns>The construction block.</returns>
    public DynamicSubobjectContent HeldItemCreation(WorldPlayer player, ContainerItem item, ulong itemObject)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(item);
        return new DynamicSubobjectContent(itemObject, _imports.Classes[_imports.HeldItemClasses[item.AssetIndex]],
            Replication.Encode(ClassPaths.ItemBase, ItemObjectValues(item), Objects([])), player.Pawn);
    }

    /// <summary>
    /// An item object's item base members as its creation sends them: its identity and quality, its durability once the item
    /// is worn, and its mod container when it has one; the others stay at the class defaults.
    /// </summary>
    private static Dictionary<string, object?> ItemObjectValues(ContainerItem item)
    {
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.QualityLevel] = item.Quality,
        };
        if (!item.Durability.Equals(FullDurability))
        {
            values[PropertyNames.DurabilityVal] = item.Durability;
        }

        if (item.ModContainerId is { } mods)
        {
            values[$"{PropertyNames.SubItemContainer}.{PropertyNames.Id}"] = mods;
            values[$"{PropertyNames.SubItemContainer}.{PropertyNames.Revision}"] = ushort.MinValue;
        }

        string id = item.Id.ToString("N");
        foreach ((string name, int index) in ((string, int)[])
            [(PropertyNames.A, 0), (PropertyNames.B, 1), (PropertyNames.C, 2), (PropertyNames.D, 3)])
        {
            values[$"{PropertyNames.Id}.{name}"] = unchecked((int)uint.Parse(id.AsSpan(index * 8, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }

        return values;
    }

    /// <summary>Exports naming the character's ability system component.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports and the component id.</returns>
    public static (ObjectExports Exports, ulong Root) AbilityExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        AbilitySystemComponentInfo component = CharacterDefaults.AbilitySystem;
        return (new ObjectExports([
            new DynamicActorExport(player.Pawn),
            new StableSubobjectExport(player.AbilitySystem, player.Pawn, component.ComponentName, component.ExportChecksum),
        ]), player.AbilitySystem);
    }

    /// <summary>The ability system's actor info, before its attribute sets exist.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent AbilityComponentContent(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.AbilitySystem, Replication.Encode(CharacterDefaults.AbilitySystem.Class, AbilityValues(player), Objects([player.Pawn])));
    }

    /// <summary>Registers the attribute sets on the ability system.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent AttributeSetRegistration(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        Dictionary<ulong, string> objects = Objects([player.Controller, player.PlayerState, player.Pawn]);
        objects[player.AbilitySystem] = CharacterDefaults.AbilitySystem.Class;
        for (int index = 0; index < player.AttributeSets.Count; index++)
        {
            objects[player.AttributeSets[index]] = CharacterDefaults.AttributeSets[index].Class;
        }

        Dictionary<string, object?> values = AbilityValues(player);
        values[PropertyNames.SpawnedAttributes] = player.AttributeSets.Select(guid => (object?)guid).ToArray();
        return new StableSubobjectContent(player.AbilitySystem, Replication.Encode(CharacterDefaults.AbilitySystem.Class, values, objects));
    }

    /// <summary>The ability system's granted abilities.</summary>
    /// <param name="player">The player.</param>
    /// <param name="abilities">The abilities.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent AbilityGrants(WorldPlayer player, IReadOnlyList<GrantedAbility> abilities)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.AbilitySystem, Field(CharacterDefaults.AbilitySystem.Class, PropertyNames.ActivatableAbilities, writer => ActivatableAbilities.WriteInitial(writer, abilities)));
    }

    /// <summary>Adds granted abilities to the ability system's fast array.</summary>
    /// <param name="player">The player.</param>
    /// <param name="arrayKey">The list's replication key after the change.</param>
    /// <param name="baseKey">The list's replication key the client last received (-1 before the first update).</param>
    /// <param name="abilities">The added abilities.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent AbilityGrantsAdded(WorldPlayer player, int arrayKey, int baseKey, IReadOnlyList<GrantedAbility> abilities)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.AbilitySystem, Field(CharacterDefaults.AbilitySystem.Class, PropertyNames.ActivatableAbilities,
            writer => ActivatableAbilities.WriteAdded(writer, arrayKey, baseKey, abilities)));
    }

    /// <summary>Removes granted abilities from the ability system's fast array.</summary>
    /// <param name="player">The player.</param>
    /// <param name="arrayKey">The list's replication key after the change.</param>
    /// <param name="baseKey">The list's replication key the client last received.</param>
    /// <param name="replicationIds">Replication ids of the removed abilities.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent AbilityGrantsRemoved(WorldPlayer player, int arrayKey, int baseKey, IReadOnlyList<int> replicationIds)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.AbilitySystem, Field(CharacterDefaults.AbilitySystem.Class, PropertyNames.ActivatableAbilities,
            writer => ActivatableAbilities.WriteRemoved(writer, arrayKey, baseKey, replicationIds)));
    }

    /// <summary>Adds the spawn-in effect to the character's active effects, which are empty before.</summary>
    /// <param name="player">The player.</param>
    /// <param name="effect">The effect's exported class default.</param>
    /// <param name="startedAt">World time the character spawned at, in seconds.</param>
    /// <param name="keys">The client's active effect keys before the change: no effect added yet.</param>
    /// <returns>The content and the keys after it.</returns>
    public (StableSubobjectContent Content, ActiveEffectKeys Keys) SpawnInEffectAdded(WorldPlayer player, ulong effect, double startedAt, ActiveEffectKeys keys)
    {
        ArgumentNullException.ThrowIfNull(player);
        ActiveEffectKeys after = keys.Next with { LastId = keys.LastId + 1 };
        if (after.LastId != SpawnInEffectId)
        {
            throw new InvalidOperationException("The spawn-in effect is the first effect a character gets");
        }

        ActiveEffect added = new(SpawnInEffectId, effect, SpawnInEffect.Seconds, (float)startedAt);
        return (new StableSubobjectContent(player.AbilitySystem, Field(CharacterDefaults.AbilitySystem.Class, PropertyNames.ActiveGameplayEffects,
            writer => ActiveGameplayEffects.WriteAdded(writer, after.Key, keys.BaseKey, [added]))), after);
    }

    /// <summary>Removes the spawn-in effect from the character's active effects.</summary>
    /// <param name="player">The player.</param>
    /// <param name="keys">The client's active effect keys before the change.</param>
    /// <returns>The content and the keys after it.</returns>
    public (StableSubobjectContent Content, ActiveEffectKeys Keys) SpawnInEffectRemoved(WorldPlayer player, ActiveEffectKeys keys) =>
        EffectsRemoved(player, [SpawnInEffectId], keys);

    /// <summary>Exports naming the controller's input-correction component.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports and the component id.</returns>
    public static (ObjectExports Exports, ulong Root) CorrectionExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return (new ObjectExports([
            new DynamicActorExport(player.Controller),
            new StableSubobjectExport(player.Correction, player.Controller, PlayerClasses.CorrectionComponent, 0),
        ]), player.Correction);
    }

    /// <summary>Acknowledges the latest client input frame the server received (no correction of its state).</summary>
    /// <param name="player">The player.</param>
    /// <param name="frame">Latest input frame.</param>
    /// <param name="initial">Whether this is the component's first content.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent CorrectionContent(WorldPlayer player, uint frame, bool initial)
    {
        ArgumentNullException.ThrowIfNull(player);
        Dictionary<string, object?> values = [];
        if (initial)
        {
            values[PropertyNames.Replicates] = true;
            values[PropertyNames.IsActive] = false;
        }

        values[PropertyNames.RepServerProcessedLatestInputFrame] = frame <= int.MaxValue ? (int)frame : throw new InvalidPacketException("Input frame out of range");
        return new StableSubobjectContent(player.Correction, Replication.Encode(PlayerClasses.CorrectionComponentClass, values, Objects([])));
    }

    /// <summary>A pawn blackboard frame: a reset when there is no baseline, otherwise a delta from it.</summary>
    /// <param name="baseline">Delivery number of the previous snapshot (0 for a reset).</param>
    /// <param name="frame">The next delivery number, independent of the simulation tick in the state.</param>
    /// <param name="state">The frame's state.</param>
    /// <param name="previous">The previous frame's state (empty for a reset).</param>
    /// <param name="codec">The codec: the owner's (default) or <see cref="PendulumCodec.Others"/> for another player's character.</param>
    /// <returns>The pawn content.</returns>
    public ActorContentBlock BlackboardFrame(uint baseline, uint frame, IReadOnlyDictionary<int, PendulumSlot> state, IReadOnlyDictionary<int, PendulumSlot> previous,
        PendulumCodec? codec = null) =>
        Field(PawnClass, PropertyNames.BlackBoardReplicationPtr, writer =>
        {
            PendulumCodec encoder = codec ?? PendulumCodec.Default;
            writer.WriteBit(true); // The server supports the delta-struct form.
            BitWriter body = new();
            PawnBlackboardFrames.Write(body, state, previous, encoder);
            // The header names the body's field set: the client reads the body with the set the header names.
            BlackboardUpdate.Write(writer, baseline, frame, baseline == 0, encoder.Fields, body.ToArray(), body.Length,
                preferShortHeader: encoder == PendulumCodec.Others);
        });

    /// <summary>Records that the client confirmed possessing its character.</summary>
    /// <param name="player">The player.</param>
    public void AcknowledgePossession(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        lock (_lock)
        {
            _players[player.Principal.UserId] = Player(player.Principal) with { PossessionAcknowledged = true };
        }
    }

    private static Dictionary<string, object?> AbilityValues(WorldPlayer player) => new()
    {
        [PropertyNames.Replicates] = true,
        [PropertyNames.IsActive] = false,
        [PropertyNames.OwnerActor] = player.Pawn,
        [PropertyNames.AvatarActor] = player.Pawn,
    };

    // A field with its own serializer, sent as a field payload of the class.
    private ActorContentBlock Field(string classPath, string property, Action<BitWriter> write)
    {
        NetFieldTable table = Replication.Calls().Fields(classPath);
        NetField field = table.Field(property);
        BitWriter payload = new();
        write(payload);
        return ActorContentBlock.OfFields(table.Count, new ActorFieldPayload(field.Index, payload.ToArray(), payload.Length));
    }

    private WorldActor Add(string classPath, Vector3D location, Dictionary<string, object?> properties, Rotator rotation = default)
    {
        WorldActor actor = new(Next(), classPath, location, properties, rotation);
        _actors[actor.Guid] = actor;
        return actor;
    }

    private ulong Next()
    {
        ulong guid = _nextGuid;
        _nextGuid += 2;
        return guid;
    }
}
