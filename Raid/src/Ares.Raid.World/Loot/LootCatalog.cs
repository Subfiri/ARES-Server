using Ares.Common.Game.Loot;
using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Loot;

/// <summary>How a raid's dynamic loot spawners turned into containers.</summary>
/// <param name="Spawners">Spawners that can run (<see cref="FreeStandingLoot.Spawners"/>).</param>
/// <param name="Run">Spawners that run in every raid or that an active group picked.</param>
/// <param name="NotPicked">Spawners no active group picked (groups of other rounds, inactive groups, or not drawn).</param>
/// <param name="InactiveLayer">Spawners that stream with a data layer the round leaves inactive.</param>
/// <param name="Spawned">Containers the spawners that ran placed.</param>
/// <param name="ClassDisabled">Containers not placed because the drawn class is not enabled for spawners.</param>
/// <param name="ClassUnsupported">Containers not placed because the server cannot serve the drawn class yet.</param>
/// <param name="WithoutPlace">Containers not placed because their spawner's volumes had no place for them.</param>
public readonly record struct LootSpawnerCounts(int Spawners, int Run, int NotPicked, int InactiveLayer, int Spawned, int ClassDisabled, int ClassUnsupported, int WithoutPlace);

/// <summary>How a raid's placed (or observed) containers turned into containers.</summary>
/// <param name="Containers">Containers the map data lists.</param>
/// <param name="Spawned">Containers spawned.</param>
/// <param name="InactiveLayer">Containers that stream with a data layer the round leaves inactive.</param>
/// <param name="Unsupported">Containers whose class the server cannot serve yet.</param>
/// <param name="NoContainerType">Containers without a loot type whose class no container type lists (no tag to roll).</param>
/// <param name="SkippedByRoll">Servable containers whose spawn roll failed.</param>
public readonly record struct LootPlacedCounts(int Containers, int Spawned, int InactiveLayer, int Unsupported, int NoContainerType, int SkippedByRoll);

/// <summary>How a raid's container sockets and free-standing containers turned into containers.</summary>
/// <param name="Sockets">Container sockets of the map.</param>
/// <param name="Spawned">Containers spawned on sockets.</param>
/// <param name="InactiveLayer">Sockets skipped because their prop streams with a data layer the round leaves inactive.</param>
/// <param name="NoContainerType">Sockets skipped because no container type has their tag.</param>
/// <param name="Unsupported">Sockets skipped because the server cannot serve any of their classes yet.</param>
/// <param name="Facing">Sockets skipped because they face right into another prop's socket (<see cref="FacingSockets"/>).</param>
/// <param name="Classes">Distinct classes of the spawned containers, from every source.</param>
/// <param name="SkippedByRoll">Servable sockets whose spawn roll failed.</param>
/// <param name="SkippedByGroupCap">Servable sockets whose group was full.</param>
/// <param name="SkippedByLimiter">Servable sockets under a placement limiter cap that was reached.</param>
/// <param name="SpawnedByLootValue">Containers spawned on sockets, by the loot value of the area around their socket.</param>
/// <param name="Spawners">The dynamic loot spawners.</param>
/// <param name="Placed">The containers the map places.</param>
public readonly record struct LootSpawnCounts(int Sockets, int Spawned, int InactiveLayer, int NoContainerType, int Unsupported, int Facing, int Classes, int SkippedByRoll, int SkippedByGroupCap, int SkippedByLimiter, IReadOnlyDictionary<PointOfInterestLootValue, int> SpawnedByLootValue, LootSpawnerCounts Spawners, LootPlacedCounts Placed);

/// <summary>
/// The loot containers of a raid: among the container sockets of the active data layers whose class the server can
/// serve, those the raid's spawn rolls pick (<see cref="LootSpawnSelection"/>); then the containers the round's dynamic
/// loot spawners place (<see cref="DynamicLootRuns"/>); then the placed containers whose roll succeeds. The operator's
/// loot rules (<see cref="RaidGameData.LootRules"/>) replace the spawn decision and the contents of the containers they cover.
/// Ids continue across the sources. A connection gets each container in four steps: the class default (loadable, as the
/// containers are not part of the map), the spawned actor at its place, the names of its components, then the state of
/// its search.
/// </summary>
public sealed class LootCatalog
{
    // Static ids of the container classes and dynamic ids of the containers: clear of the other ranges.
    private const ulong FirstClassGuid = 0x2F0001;
    private const ulong FirstGuid = 0x380000;

    // Where the raid's pickups start: containers spawned during the raid stay below it.
    private const ulong EndGuid = 0x400000;

    // Turns the raid's seed into the seed of its contents, so contents draw apart from the spawn rolls.
    private const int ContentSeedSalt = 0x4C4F4F54;

    // Turns the raid's seed into the seed of the rules' group fills, so they draw apart from the socket rolls.
    private const int GroupFillSeedSalt = 0x46494C4C;

    private readonly ReplicationContext _replication;
    private readonly LootData _loot;
    private readonly LootContentRolls _rolls;
    private readonly LootRules _lootRules;
    private readonly double _cullDistance;
    private readonly NamedExports _classes = new(FirstClassGuid);
    private readonly ObjectExports _classExports;
    private readonly List<LootContainer> _containers = [];
    private ulong _nextGuid = FirstGuid;
    private readonly Dictionary<ulong, LootContainer> _interactions = [];
    private readonly Dictionary<string, BuriedContainer> _buriedClasses;
    private readonly List<LootContainer> _buried = [];
    private readonly Dictionary<ulong, LootContainer> _digs = [];
    private readonly Dictionary<(long X, long Y), List<LootContainer>> _cells = [];
    private readonly Random _contents;
    private readonly LootValueAreas _areas;
    private readonly SortedDictionary<string, int> _placeholders = new(StringComparer.Ordinal);

    /// <summary>Spawns the containers of a raid of the game data's map.</summary>
    /// <param name="gameData">The game data: the map's sockets, the loot definitions and the content rolls.</param>
    /// <param name="replication">Replication context.</param>
    /// <param name="round">The content query of the raid's round: it picks the dynamic loot groups.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="seed">The raid's seed: it rolls the sockets and picks among a socket's classes when there are several.</param>
    /// <param name="rules">Spawn chances, limiters and free-standing containers, for this raid (<see cref="LootSpawnRules.ForRaid"/>).</param>
    /// <param name="volumes">Finds the places of containers that spawners put in volumes; null places none there.</param>
    public LootCatalog(RaidGameData gameData, ReplicationContext replication, GameplayTagQuery round, IReadOnlyCollection<string> activeDataLayers, int seed,
        LootSpawnRules rules, LootVolumePlacer? volumes = null)
        : this(gameData, replication, gameData.Map.LootSockets, gameData.Map.LootSocketMeshes, round, activeDataLayers, seed, rules, volumes)
    {
    }

    /// <summary>Spawns the containers of a raid on the sockets of the active data layers.</summary>
    /// <param name="gameData">The game data: the loot definitions, the world item list and the content rolls.</param>
    /// <param name="replication">Replication context.</param>
    /// <param name="sockets">The map's container sockets.</param>
    /// <param name="meshes">The meshes <see cref="LootSocket.Mesh"/> indexes.</param>
    /// <param name="round">The content query of the raid's round: it picks the dynamic loot groups.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="seed">
    /// The raid's seed: it rolls the sockets, picks among a socket's classes when there are several, picks the spawners
    /// and rolls the placed containers; a second stream drawn from it rolls every container's contents.
    /// </param>
    /// <param name="rules">Spawn chances, limiters and free-standing containers, for this raid (<see cref="LootSpawnRules.ForRaid"/>).</param>
    /// <param name="volumes">Finds the places of containers that spawners put in volumes; null places none there.</param>
    public LootCatalog(RaidGameData gameData, ReplicationContext replication, IReadOnlyList<LootSocket> sockets, IReadOnlyList<LootSocketMesh> meshes, GameplayTagQuery round,
        IReadOnlyCollection<string> activeDataLayers, int seed, LootSpawnRules rules, LootVolumePlacer? volumes = null)
    {
        ArgumentNullException.ThrowIfNull(gameData);
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _loot = gameData.Data.Loot;
        _rolls = gameData.LootRolls;
        _lootRules = gameData.LootRules;
        _buriedClasses = gameData.Data.BuriedLoot?.Containers.ToDictionary(container => container.Class, StringComparer.Ordinal) ?? [];
        LootRules lootRules = _lootRules;
        _cullDistance = gameData.Settings.LootCullDistance;
        LootData loot = _loot;
        ArgumentNullException.ThrowIfNull(sockets);
        ArgumentNullException.ThrowIfNull(meshes);
        ArgumentNullException.ThrowIfNull(round);
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        ArgumentNullException.ThrowIfNull(rules);
        HashSet<string> active = new(activeDataLayers, StringComparer.Ordinal);
        Random random = new(seed);
        _contents = new Random(seed ^ ContentSeedSalt);
        _areas = new LootValueAreas(rules.Areas);
        List<LootContainer> containers = _containers;
        List<(LootSocket Socket, List<LootContainerClass> Classes)> servable = [];
        (int inactive, int untyped, int unsupported, int blocked) = (0, 0, 0, 0);
        IReadOnlySet<LootSocket> facing = FacingSockets.Find(sockets.Where(socket => socket.DataLayer is not { } layer || active.Contains(layer)));
        foreach (LootSocket socket in sockets)
        {
            if (socket.DataLayer is { } layer && !active.Contains(layer))
            {
                inactive++;
                continue;
            }

            if (facing.Contains(socket))
            {
                blocked++;
                continue;
            }

            IReadOnlyList<ArchetypeClass> candidates = LootSocketClasses.Candidates(loot, socket, meshes);
            if (candidates.Count == 0)
            {
                untyped++;
                continue;
            }

            List<LootContainerClass> supported = [.. candidates.Select(candidate => LootSocketClasses.Served(loot, candidate.Class)).OfType<LootContainerClass>()];
            if (supported.Count == 0)
            {
                unsupported++;
                continue;
            }

            servable.Add((socket, supported));
        }

        LootSocket[] rolled = [.. servable.Select(entry => entry.Socket)];
        double?[] setChances = SocketDecisions(rolled, lootRules, socket => rules.GroupFillMultiplier(_areas.At(socket.Location)), new Random(seed ^ GroupFillSeedSalt));
        LootSpawnSelection selection = LootSpawnSelection.Select(loot, rolled, rules, activeDataLayers, random, setChances);
        for (int candidate = 0; candidate < servable.Count; candidate++)
        {
            if (!selection.Spawns[candidate])
            {
                continue;
            }

            (LootSocket socket, List<LootContainerClass> supported) = servable[candidate];
            LootContainerClass type = supported.Count == 1 ? supported[0] : supported[random.Next(supported.Count)];
            Add(LootContainerSource.Socket, socket.Location, socket.Rotation, socket, type, LootContainerIds.Of(socket));
        }

        int onSockets = containers.Count;
        FreeStandingLoot free = rules.FreeStanding ?? FreeStandingLoot.None;
        LootSpawnerCounts spawners = Spawners();
        LootPlacedCounts placed = Placed(LootContainerSource.Placed, free.Placed);

        // Every servable class may also be spawned during the raid, so each has its export and its world item bit.
        WorldItemClasses worldItemList = gameData.Data.WorldItems;
        ulong[] worldItems = new ulong[worldItemList.WordCount];
        foreach (LootContainerClass type in LootSocketClasses.ServedClasses(loot))
        {
            _ = Export(type);
            int bit = worldItemList.IndexOf(type.Container.Class) ?? throw new InvalidOperationException($"{type.Container.Class} is not a world item class");
            worldItems[bit / WorldItemClasses.WordBits] |= 1UL << (bit % WorldItemClasses.WordBits);
        }

        WorldItemClassBits = worldItems;

        _classExports = _classes.Build();
        Seed = seed;
        FreeStandingAreas names = new(rules.Areas);
        FreeStanding = [.. containers.Where(container => container.Source != LootContainerSource.Socket).Select(container => names.Describe(container.Class.Container.Class, container.Location))];
        Counts = new LootSpawnCounts(sockets.Count, onSockets, inactive, untyped, unsupported, blocked, containers.Select(container => container.Class).Distinct().Count(), selection.SkippedByRoll, selection.SkippedByGroupCap, selection.SkippedByLimiter, Enum.GetValues<PointOfInterestLootValue>().ToDictionary(value => value, selection.Spawned), spawners, placed);
        return;

        void Add(LootContainerSource source, Vector3D location, Rotator rotation, LootSocket? socket, LootContainerClass type, string id, string? lootType = null)
        {
            (ulong archetype, ulong animation) = Export(type);
            Place(source, location, rotation, socket, type, archetype, animation, id, lootType);
        }

        // The round's spawners: those that run in every raid and those their groups pick from every listed spawner, then
        // those of inactive data layers dropped; a drawn class that is not enabled or not servable places nothing (the
        // other draws stay as they are). A spawner that can run in the round and that an operator rule sets a chance for
        // runs on that chance instead, with every servable class enabled.
        LootSpawnerCounts Spawners()
        {
            IReadOnlyList<DynamicLootSpawner> all = free.Spawners;
            IReadOnlyList<DynamicLootSpawner> atStart = free.AtStart ?? [];
            IReadOnlyList<DynamicLootSpawner> picked = [.. atStart.Concat(DynamicLootRuns.Pick(free.Groups, round, random)).Distinct()];
            Dictionary<DynamicLootSpawner, double?> set = all.ToDictionary(spawner => spawner, spawner => lootRules.SpawnChance(LootContainerIds.Of(spawner),
                [.. spawner.Classes.Select(entry => LootSocketClasses.ContainerTag(loot, entry.Class)).OfType<string>()]));
            HashSet<DynamicLootSpawner> inRound = [.. atStart, .. free.Groups.Where(group => DynamicLootRuns.InRound(group.Rounds, round)).SelectMany(group => group.Spawners)];
            List<DynamicLootSpawner> runs = [.. picked.Where(spawner => set.GetValueOrDefault(spawner) is null),
                .. all.Where(spawner => inRound.Contains(spawner) && set[spawner] is { } chance && random.NextDouble() < chance)];
            int layer = all.Count(spawner => spawner.DataLayer is { } name && !active.Contains(name));
            (int run, int spawned, int disabled, int unservable, int withoutPlace) = (0, 0, 0, 0, 0);
            foreach (DynamicLootSpawner spawner in runs.Where(spawner => spawner.DataLayer is null || active.Contains(spawner.DataLayer)))
            {
                run++;
                bool operatorSet = set.GetValueOrDefault(spawner) is not null;
                IReadOnlyList<DynamicLootPlacement> placements = DynamicLootRuns.Run(spawner, round, free.SpawnerCount, volumes, random, out int missing);
                withoutPlace += missing;
                foreach (DynamicLootPlacement placement in placements)
                {
                    if (!operatorSet && !free.SpawnerClassEnabled(placement.Class))
                    {
                        disabled++;
                    }
                    else if (LootSocketClasses.Served(loot, placement.Class) is not { } type)
                    {
                        unservable++;
                    }
                    else
                    {
                        spawned++;
                        Add(LootContainerSource.Spawner, placement.Location, placement.Rotation, null, type, LootContainerIds.Of(spawner));
                    }
                }
            }

            return new LootSpawnerCounts(all.Count, run, all.Count - run - layer, layer, spawned, disabled, unservable, withoutPlace);
        }

        // Containers at fixed places: each rolls the chance an operator rule sets, else the chance of its class's container tag
        // in the area's loot value, or of its own loot type when its class has none.
        LootPlacedCounts Placed(LootContainerSource source, IReadOnlyList<PlacedLootContainer> entries)
        {
            (int spawned, int layer, int unservable, int untagged, int rolls) = (0, 0, 0, 0, 0);
            foreach (PlacedLootContainer entry in entries)
            {
                string id = LootContainerIds.Of(entry);
                string? socketTag = LootSocketClasses.ContainerTag(loot, entry.Class);
                if (entry.DataLayer is { } dataLayer && !active.Contains(dataLayer))
                {
                    layer++;
                }
                else if (LootSocketClasses.Served(loot, entry.Class) is not { } type)
                {
                    unservable++;
                }
                else if ((socketTag ?? entry.LootType) is not { } tag)
                {
                    untagged++;
                }
                else if (rules.Rolls && random.NextDouble() >= (lootRules.SpawnChance(id, [tag])
                    ?? (socketTag is null && rules.LootTypeChance is { } own ? own(tag) : rules.Chance(tag, _areas.At(entry.Location)))))
                {
                    rolls++;
                }
                else
                {
                    spawned++;
                    Add(source, entry.Location, entry.Rotation, null, type, id, entry.LootType);
                }
            }

            return new LootPlacedCounts(entries.Count, spawned, layer, unservable, untagged, rolls);
        }
    }

    /// <summary>All containers, including those spawned during the raid.</summary>
    public IReadOnlyList<LootContainer> Containers => _containers;

    /// <summary>How the sockets turned into containers.</summary>
    public LootSpawnCounts Counts { get; }

    /// <summary>The seed the raid's containers were rolled with.</summary>
    public int Seed { get; }

    /// <summary>
    /// The game state's world item class bitfield: the bit of every container class the raid can spawn, so the client
    /// loads those classes before it receives the containers.
    /// </summary>
    public IReadOnlyList<ulong> WorldItemClassBits { get; }

    /// <summary>The spawned containers that do not stand on prop sockets, with their areas.</summary>
    public IReadOnlyList<FreeStandingContainer> FreeStanding { get; }

    /// <summary>
    /// Containers holding the placeholder duck because no pool has an item for them, by class name (see
    /// <see cref="LootContainer.ClassName"/>), including those spawned during the raid.
    /// </summary>
    public IReadOnlyDictionary<string, int> Placeholders => _placeholders;

    /// <summary>
    /// Spawns a container during the raid. Every player within its relevance gets it like the others; its contents are
    /// drawn like those of any container.
    /// </summary>
    /// <param name="type">Its class.</param>
    /// <param name="location">World location.</param>
    /// <param name="rotation">World rotation in degrees.</param>
    /// <returns>The container, or null when the raid has no ids left for it.</returns>
    public LootContainer? Spawn(LootContainerClass type, Vector3D location, Rotator rotation)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (_nextGuid + (2 * (ulong)(type.Components.Count + 1)) > EndGuid)
        {
            return null;
        }

        (ulong archetype, ulong animation) = Export(type);
        return Place(LootContainerSource.Operator, location, rotation, null, type, archetype, animation, null);
    }

    // The ids of a class's default and of the animation set of its search (0 without one). The constructor names those of
    // every class it can spawn, so later ones are among the exports.
    private (ulong Archetype, ulong Animation) Export(LootContainerClass type) =>
        (_classes.Add(type.Container.Archetype), type.SearchAnimation is { } animation ? _classes.Add(animation) : 0);

    /// <summary>The container a search interaction belongs to.</summary>
    /// <param name="interaction">Interaction id.</param>
    /// <returns>The container, or null.</returns>
    public LootContainer? ByInteraction(ulong interaction) => _interactions.GetValueOrDefault(interaction);

    /// <summary>The containers that lie or lay buried, including those spawned during the raid.</summary>
    public IReadOnlyList<LootContainer> Buried => _buried;

    /// <summary>The buried container an interaction digs up.</summary>
    /// <param name="interaction">Interaction id.</param>
    /// <returns>The container, or null.</returns>
    public LootContainer? ByDigInteraction(ulong interaction) => _digs.GetValueOrDefault(interaction);

    /// <summary>The containers relevant to a player at a location: those within the containers' net cull distance.</summary>
    /// <param name="location">The player's location.</param>
    /// <returns>The containers, nearest first.</returns>
    public IReadOnlyList<LootContainer> Relevant(Vector3D location)
    {
        double limit = _cullDistance * _cullDistance;
        (long x, long y) = Cell(location);
        List<(LootContainer Container, double Distance)> found = [];
        for (long cellX = x - 1; cellX <= x + 1; cellX++)
        {
            for (long cellY = y - 1; cellY <= y + 1; cellY++)
            {
                if (!_cells.TryGetValue((cellX, cellY), out List<LootContainer>? inCell))
                {
                    continue;
                }

                found.AddRange(inCell
                    .Select(container => (Container: container, Distance: DistanceSquared(container.Location, location)))
                    .Where(entry => entry.Distance <= limit));
            }
        }

        return [.. found.OrderBy(entry => entry.Distance).ThenBy(entry => entry.Container.Index).Select(entry => entry.Container)];
    }

    /// <summary>Exports the container's class default and the animation set of its search.</summary>
    /// <param name="container">The container.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ExportBunch(LootContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return Bunches.Exports(_classExports, container.SearchAnimation == 0 ? [container.Archetype] : [container.Archetype, container.SearchAnimation]);
    }

    /// <summary>
    /// Opens the container's channel: spawns the actor at its place, or, for a client that keeps it dormant, names the
    /// actor it already has.
    /// </summary>
    /// <param name="container">The container.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="openedAt">Server time it was first opened, once it has been (it then shows open).</param>
    /// <param name="hidden">Whether the container is gone (<see cref="LootStates.IsHidden"/>).</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OpenBunch(LootContainer container, int channel, int sequence, double? openedAt = null, bool hidden = false)
    {
        ArgumentNullException.ThrowIfNull(container);
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
        };
        if (openedAt is { } opened)
        {
            values[PropertyNames.CurrentOpenTime] = opened;
        }

        if (hidden)
        {
            values[PropertyNames.Hidden] = true;
        }

        ActorContentBlock actor = _replication.Encode(container.Class.ActorClass, values);
        ActorSpawn spawn = new(container.Guid, container.Archetype, 0, container.Location, container.Rotation);
        return new ActorInitialization(spawn, null, [actor]).ToBunch(channel, sequence, []);
    }

    /// <summary>Names the container's components.</summary>
    /// <param name="container">The container.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch ComponentExportBunch(LootContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        ObjectExports exports = new([
            new DynamicActorExport(container.Guid),
            .. container.Components.Select((part, index) => new StableSubobjectExport(part, container.Guid, container.Class.Components[index].Name, 0)),
        ]);
        return Bunches.Exports(exports, container.Components);
    }

    /// <summary>
    /// Sends what a player sees of the container: the search's state (and its hold while it is held), once opened the
    /// open container and the search as opened, that the container is gone once it is, the item container while this player has it open, and the container's
    /// sound while it makes one or the client still plays one. Of a buried container also how far it is dug up.
    /// </summary>
    /// <param name="container">The container.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="view">What the player sees.</param>
    /// <param name="shown">What the client's copy of the container shows, or null when it has none yet.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch StateBunch(LootContainer container, int channel, LootView view, LootView? shown = null)
    {
        ArgumentNullException.ThrowIfNull(container);
        ActorContentBlock search = _replication.Encode(container.InteractionClass, LootSearchValues.Interaction(view, shown, container.Class.HoldsEverySearch));
        Dictionary<string, object?> actorValues = [];
        if (view.OpenedAt is not null || LootSearchValues.Closes(view, shown))
        {
            actorValues[PropertyNames.CurrentOpenTime] = view.OpenedAt ?? LootInteractions.NotOpenedTime;
        }

        if (view.Hidden || shown is { Hidden: true })
        {
            actorValues[PropertyNames.Hidden] = view.Hidden;
        }

        // The client brings the container up by this.
        if (view.Dig is { Dug: true })
        {
            actorValues[PropertyNames.IsLootable] = true;
        }

        ActorContentBlock? actor = actorValues.Count > 0 ? _replication.Encode(container.Class.ActorClass, actorValues) : null;
        Dictionary<string, object?> itemValues = LootSearchValues.ItemContainer(view, shown);
        ActorContentBlock? items = itemValues.Count > 0 ? _replication.Encode(container.ItemContainerClass, itemValues) : null;
        Dictionary<string, object?> digValues = LootSearchValues.Digging(view, shown);
        ActorContentBlock? digging = digValues.Count > 0 ? _replication.Encode(BuriedLootClasses.DigInteractionClass, digValues) : null;
        return Bunches.Actor(channel, writer =>
        {
            actor?.Write(writer);
            if (digging is not null)
            {
                new StableSubobjectContent(container.DigInteraction, digging).Write(writer);
            }

            new StableSubobjectContent(container.Interaction, search).Write(writer);
            if (items is not null)
            {
                new StableSubobjectContent(container.ItemContainer, items).Write(writer);
            }
        });
    }

    // Gives a container the next ids, draws its contents (from the operator rule that sets them, else the default roll)
    // and indexes it by its interaction and its place. Its own loot type is its tag when no container type lists its class.
    private LootContainer Place(LootContainerSource source, Vector3D location, Rotator rotation, LootSocket? socket, LootContainerClass type, ulong archetype, ulong animation,
        string? id, string? lootType = null)
    {
        ulong guid = _nextGuid;
        ulong[] parts = [.. type.Components.Select((_, index) => guid + (2 * (ulong)(index + 1)))];
        _nextGuid = guid + (2 * (ulong)(type.Components.Count + 1));
        string? tag = socket?.ContainerTag ?? LootSocketClasses.ContainerTag(_loot, type.Container.Class) ?? lootType;
        PointOfInterestLootValue value = _areas.At(location);
        LootContents contents = Draw(id, tag, type, value);
        LootContainer container = new(_containers.Count, source, location, rotation, socket, type, guid, archetype, animation, parts, tag, value, contents, id)
        {
            Buried = _buriedClasses.GetValueOrDefault(type.Container.Class),
        };
        if (contents.Stacks.Count == 0)
        {
            _placeholders[container.ClassName] = _placeholders.GetValueOrDefault(container.ClassName) + 1;
        }

        _containers.Add(container);
        _interactions[container.Interaction] = container;
        if (container.Buried is not null)
        {
            _buried.Add(container);
            _digs[container.DigInteraction] = container;
        }

        (long X, long Y) cell = Cell(location);
        if (!_cells.TryGetValue(cell, out List<LootContainer>? inCell))
        {
            _cells[cell] = inCell = [];
        }

        inCell.Add(container);
        return container;
    }

    /// <summary>Draws new contents for a container that fills again, like those it got at its creation.</summary>
    /// <param name="container">The container.</param>
    /// <returns>The contents.</returns>
    public LootContents Draw(LootContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return Draw(container.Id, container.Tag, container.Class, container.LootValue);
    }

    private LootContents Draw(string? id, string? tag, LootContainerClass type, PointOfInterestLootValue value) =>
        _lootRules.LootOf(id, tag) is { Loot: { } list } rule ? _rolls.Roll(rule.Name, list, type.SlotCount, _contents)
            : _buriedClasses.GetValueOrDefault(type.Container.Class)?.ItemTable is { } table ? _rolls.RollItem(table, _contents)
            : _rolls.Roll(tag, type.Container.Class, type.SlotCount, value, _contents);

    // What the rules decide for each socket: the chance a rule sets, or 1 or 0 for the sockets of groups a rule's group
    // fill filled or left empty (each group draws its number, its weights scaled by the area multiplier of its first
    // socket, then that many of its sockets at random); null to keep the game's decision.
    private static double?[] SocketDecisions(LootSocket[] sockets, LootRules rules, Func<LootSocket, double> areaMultiplier, Random random)
    {
        double?[] decisions = new double?[sockets.Length];
        Dictionary<LootRule, int> positions = new(ReferenceEqualityComparer.Instance);
        for (int index = 0; index < rules.Rules.Count; index++)
        {
            positions[rules.Rules[index]] = index;
        }

        // Groups in the order of their first socket, so the draws follow the socket order.
        List<(LootFill Fill, double Multiplier, List<int> Members)> groups = [];
        Dictionary<(int Rule, string Group), int> groupIndex = [];
        for (int index = 0; index < sockets.Length; index++)
        {
            LootSocket socket = sockets[index];
            string id = LootContainerIds.Of(socket);
            if (rules.SocketSpawn(id, socket.ContainerTag) is not { } rule)
            {
                continue;
            }

            if (rule.GroupFill is not { } fill)
            {
                decisions[index] = rule.SpawnChance;
                continue;
            }

            // The containers a rule lists form one group; otherwise the game's group: one placed prop's sockets of a tag.
            (int, string) key = (positions[rule], rule.Containers.Contains(id) ? string.Empty
                : $"{socket.Cell}/{socket.Actor}/{socket.Component}/{socket.ContainerTag.ToUpperInvariant()}");
            if (!groupIndex.TryGetValue(key, out int group))
            {
                groupIndex[key] = group = groups.Count;
                groups.Add((fill, areaMultiplier(socket), []));
            }

            groups[group].Members.Add(index);
        }

        foreach ((LootFill fill, double multiplier, List<int> members) in groups)
        {
            int filled = fill.Draw(members.Count, random, multiplier);
            int[] order = [.. members];
            random.Shuffle(order);
            for (int position = 0; position < order.Length; position++)
            {
                decisions[order[position]] = position < filled ? 1 : 0;
            }
        }

        return decisions;
    }

    private (long X, long Y) Cell(Vector3D location) =>
        ((long)Math.Floor(location.X / _cullDistance), (long)Math.Floor(location.Y / _cullDistance));

    private static double DistanceSquared(Vector3D a, Vector3D b) =>
        ((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)) + ((a.Z - b.Z) * (a.Z - b.Z));
}
