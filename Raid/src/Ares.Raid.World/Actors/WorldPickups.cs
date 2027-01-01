using System.Globalization;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>An item stack lying in the raid: a pickup actor.</summary>
/// <param name="Index">Index in <see cref="WorldPickups.All"/>.</param>
/// <param name="Guid">
/// The pickup actor (dynamic id); its interaction and collider components take the next two ids. Those of a pickup that is part of a level
/// (<see cref="InLevel"/>) have the static ids of their map paths.
/// </param>
/// <param name="DataAsset">Static id of the item's data asset.</param>
/// <param name="Item">The stack lying there; its amount is 0 once the whole stack was picked up.</param>
/// <param name="Location">Where the actor stands.</param>
/// <param name="Rotation">The actor's rotation.</param>
/// <param name="DroppedBy">User id of the player who dropped the item; 0 for a map pickup or one the raid spawned.</param>
/// <param name="DroppingPlayerId">Player id (of the player state) of the player who dropped the item; 0 for a map pickup or one the raid spawned.</param>
/// <param name="DroppedAt">Raid world time of the drop or spawn, in seconds; 0 for a map pickup.</param>
public sealed record WorldPickup(int Index, ulong Guid, ulong DataAsset, ContainerItem Item, Vector3D Location, Rotator Rotation, long DroppedBy, int DroppingPlayerId, double DroppedAt)
{
    /// <summary>The pickup's interaction component (the "Pickup" prompt).</summary>
    public ulong Interaction => InLevel?.Interaction ?? Guid + 2;

    /// <summary>The pickup's collision mesh component.</summary>
    public ulong RootCollider => InLevel?.RootCollider ?? Guid + 4;

    /// <summary>The pickup's optional dynamic component (such as Fossilized Lightning's glow component).</summary>
    public ulong ExtraComponent => Guid + 6;

    /// <summary>
    /// Static id of an extra dynamic component class attached to this pickup (such as the Fossilized Lightning glow
    /// component), or null for none.
    /// </summary>
    public ulong? ComponentClass { get; init; }

    /// <summary>
    /// Changes since the spawn (coming to rest, merges and pickups); clients that have an older revision get the pickup
    /// again. The movement of a falling pickup is no change.
    /// </summary>
    public int Revision { get; init; }

    /// <summary>
    /// The pickup was let go in the raid, or what it lay on went away: clients get it as a simulated body, awake while it
    /// falls and asleep once it rests.
    /// </summary>
    public bool Simulated { get; init; }

    /// <summary>The pickup falls now: its location, rotation and velocities change until it comes to rest.</summary>
    public bool Falling { get; init; }

    /// <summary>Velocity while it falls, in cm/s.</summary>
    public Vector3D Velocity { get; init; }

    /// <summary>Angular velocity while it falls, in degrees per second.</summary>
    public Vector3D AngularVelocity { get; init; }

    /// <summary>The map placed the item at the start of the raid (a loose item); no player dropped it.</summary>
    public bool FromMap { get; init; }

    /// <summary>The pickup as part of a level, whose actor clients have from the level; null for one the raid spawns on clients.</summary>
    public MapPickup? InLevel { get; init; }

    /// <summary>The raid spawned the item: an operator's stack, or what a breach gave. No player dropped it.</summary>
    public bool FromRaid { get; init; }

    /// <summary>The item took the place of something that stood there. Clients get no drop time, so they play no drop effects.</summary>
    public bool Left { get; init; }

    /// <summary>The character that picked the whole stack up, once one has.</summary>
    public ulong? PickedUpBy { get; init; }

    /// <summary>When the whole stack was picked up, on the raid clock.</summary>
    public double? PickedUpAt { get; init; }

    /// <summary>The actor is gone: every client that has it destroys it.</summary>
    public bool Destroyed { get; init; }
}

/// <summary>
/// The item stacks lying in a raid: the loose items the map places at the start, the pickups that are part of its levels,
/// player drops, the stacks the raid spawns for an operator or a breach and the mines that were disarmed. A drop joins the
/// same player's nearby pickup of the item when it can, or spawns a pickup actor; a pickup is taken whole or in part,
/// first come first served; a pickup taken whole floats to its picker on the clients and is destroyed shortly after.
/// Drops and spawned stacks fall to the ground below them and rest there; a resting pickup is not simulated.
/// </summary>
public sealed class WorldPickups
{
    /// <summary>Seconds between a pickup taken whole and the destruction of its actor; clients float the item to the picker meanwhile.</summary>
    public const double DestroySeconds = 1.0;

    /// <summary>Seconds between two movement updates of a falling pickup on an open channel.</summary>
    public const double MovementInterval = 0.1;

    // Most fall steps one advance simulates per pickup (a quarter second): a late tick catches up over the next ones.
    private const int MostFallSteps = 15;

    // Static ids of the pickup class default and the item data assets: clear of the other static ranges.
    private const ulong FirstExportGuid = 0x3F0001;

    // Dynamic ids start here, or above the raid's loot containers when they reach further: clear of the players'
    // actors, the ladders and the loot containers. Each pickup takes its actor id and the three after it.
    private const ulong FirstGuid = 0x400000;
    private const ulong GuidStride = 8;

    private readonly ReplicationContext _replication;
    private readonly RaidItems _items;
    private readonly WorldState _state;
    private readonly ulong _firstGuid;
    private readonly NamedExports _namedExports;
    private ObjectExports _exports;
    private readonly Dictionary<ushort, ulong> _dataAssets = [];
    private readonly List<WorldPickup> _pickups = [];
    private readonly List<string> _events = [];
    private readonly CollisionWorld? _collision;

    // The pickups that fall now, by index; empty while every pickup rests.
    private readonly Dictionary<int, PickupFall> _falls = [];

    // The pickups that are part of a level, by the ids of their actors and interactions.
    private readonly Dictionary<ulong, int> _inLevels = [];

    // The pickups that do not lie there for ever, by index, with the world time they vanish.
    private readonly List<(int Index, double At)> _vanishing = [];

    /// <summary>Creates the raid's empty set of pickups.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="state">The raid's actors (the characters that pick items up).</param>
    /// <param name="items">The raid's item rules: the items a player can carry (and so drop) and their data assets.</param>
    /// <param name="firstFreeGuid">First dynamic id no other actor of the raid uses.</param>
    /// <param name="collision">What pickups fall on; without it they land at the height of the feet of whoever lets go of them.</param>
    public WorldPickups(ReplicationContext replication, WorldState state, RaidItems items, ulong firstFreeGuid, CollisionWorld? collision)
    {
        _collision = collision;
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        if (NetGuid.IsStatic(firstFreeGuid))
        {
            throw new ArgumentOutOfRangeException(nameof(firstFreeGuid), "Dynamic ids are even.");
        }

        _firstGuid = Math.Max(FirstGuid, firstFreeGuid);
        _namedExports = new NamedExports(FirstExportGuid);
        Archetype = _namedExports.Add(Pickups.Class.Archetype);
        foreach ((ushort index, ItemDefinition item) in items.Carried)
        {
            _dataAssets[index] = _namedExports.Add(item.DataAsset);
        }

        _exports = _namedExports.Build();
    }

    /// <summary>Static id of the pickup class default, the archetype of every pickup.</summary>
    public ulong Archetype { get; }

    /// <summary>Every pickup of the raid, also those picked up and destroyed, by index.</summary>
    public IReadOnlyList<WorldPickup> All => _pickups;

    /// <summary>What happened to the pickups, oldest first, one line each.</summary>
    public IReadOnlyList<string> Events => _events;

    /// <summary>The data asset of an item a player can carry, whether or not one lies in the raid.</summary>
    /// <param name="item">Usable index of the item.</param>
    /// <returns>Its static id, for <see cref="ExportBunch"/>.</returns>
    public ulong DataAsset(ushort item) => _dataAssets[item];

    /// <summary>The pickup an interaction target names: the pickup's interaction component or the actor itself.</summary>
    /// <param name="target">Object id.</param>
    /// <returns>The pickup, or null.</returns>
    public WorldPickup? ByTarget(ulong target)
    {
        if (_inLevels.TryGetValue(target, out int inLevel))
        {
            return _pickups[inLevel];
        }

        if (target < _firstGuid || NetGuid.IsStatic(target))
        {
            return null;
        }

        ulong offset = (target - _firstGuid) % GuidStride;
        ulong index = (target - _firstGuid) / GuidStride;
        return offset is 0 or 2 && index < (ulong)_pickups.Count ? _pickups[(int)index] : null;
    }

    /// <summary>
    /// Puts a dropped item into the world. It joins the dropping player's pickup of the same item when that lies within
    /// the merge distance of the player, the item stacks above the merge threshold and the whole amount fits; otherwise it
    /// spawns a new pickup, which falls.
    /// </summary>
    /// <param name="player">User id of the dropping player.</param>
    /// <param name="playerId">Player id of the dropping player's player state.</param>
    /// <param name="item">The dropped item.</param>
    /// <param name="release">Where the player lets go of it.</param>
    /// <param name="worldSeconds">Raid world time.</param>
    /// <returns>The pickup that now holds the item.</returns>
    public WorldPickup Drop(long player, int playerId, ContainerItem item, PickupRelease release, double worldSeconds)
    {
        ArgumentNullException.ThrowIfNull(item);
        int maximum = _items.MaxAmount(item.AssetIndex);
        if (maximum > Pickups.MergeStackSizeThreshold
            && _pickups.Find(pickup => pickup is { PickedUpBy: null, Destroyed: false, FromMap: false, FromRaid: false } && pickup.DroppedBy == player
                && pickup.Item.AssetIndex == item.AssetIndex && pickup.Item.Amount + item.Amount <= maximum
                && Distance(pickup.Location, release.Center) <= Pickups.MergeDistance) is { } target)
        {
            WorldPickup merged = target with { Item = target.Item with { Amount = target.Item.Amount + item.Amount }, Revision = target.Revision + 1 };
            _pickups[target.Index] = merged;
            _events.Add($"merge #{target.Index} {Describe(item)} into {merged.Item.Amount} by {player}");
            return merged;
        }

        WorldPickup spawned = Release(item, release, worldSeconds) with { DroppedBy = player, DroppingPlayerId = playerId };
        _pickups[spawned.Index] = spawned;
        _events.Add($"drop #{spawned.Index} {Describe(item)} by {player} at {Describe(spawned.Location)} guid 0x{spawned.Guid:x}");
        return spawned;
    }

    /// <summary>Places an item stack of the map (a loose item) in the world: a pickup no player dropped, which never takes merges.</summary>
    /// <param name="item">The stack.</param>
    /// <param name="location">Where the pickup stands.</param>
    /// <param name="rotation">The pickup's rotation.</param>
    /// <param name="vanishesAt">Raid world time what is left of it vanishes, or null for never.</param>
    /// <param name="componentClass">Optional class path of an extra dynamic component to attach (such as Fossilized Lightning's glow component).</param>
    /// <returns>The pickup.</returns>
    public WorldPickup Place(ContainerItem item, Vector3D location, Rotator rotation, double? vanishesAt = null, string? componentClass = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!_dataAssets.TryGetValue(item.AssetIndex, out ulong dataAsset))
        {
            throw new InvalidOperationException("The item has no data asset to show in the world");
        }

        ulong? component = null;
        if (componentClass is not null)
        {
            component = _namedExports.Add(componentClass);
            _exports = _namedExports.Build();
        }

        WorldPickup placed = new(_pickups.Count, _firstGuid + (GuidStride * (ulong)_pickups.Count), dataAsset, item, location, rotation, 0, 0, 0)
        {
            FromMap = true,
            ComponentClass = component,
        };
        _pickups.Add(placed);
        if (vanishesAt is { } at)
        {
            _vanishing.Add((placed.Index, at));
        }

        return placed;
    }

    /// <summary>Gives the raid a pickup that is part of a level: one no player dropped, which never takes merges.</summary>
    /// <param name="pickup">The pickup in its level.</param>
    /// <param name="item">The stack it holds.</param>
    /// <returns>The pickup.</returns>
    public WorldPickup Place(MapPickup pickup, ContainerItem item)
    {
        ArgumentNullException.ThrowIfNull(pickup);
        WorldPickup placed = Place(item, pickup.Placement.Location, pickup.Placement.Rotation) with { Guid = pickup.Guid, InLevel = pickup };
        _pickups[placed.Index] = placed;
        _inLevels[placed.Guid] = placed.Index;
        _inLevels[placed.Interaction] = placed.Index;
        return placed;
    }

    /// <summary>
    /// Spawns an item stack the raid gives (an operator's, or a breach's): a pickup no player dropped, which never takes merges. Clients get its
    /// drop time (they play the item's drop effects) but no dropping player. It falls as a drop does.
    /// </summary>
    /// <param name="player">User id of the player it was spawned for, for the event line.</param>
    /// <param name="item">The stack.</param>
    /// <param name="release">The place the pickup falls from, as if the character there let go of it.</param>
    /// <param name="worldSeconds">Raid world time.</param>
    /// <returns>The pickup.</returns>
    public WorldPickup Spawn(long player, ContainerItem item, PickupRelease release, double worldSeconds)
    {
        ArgumentNullException.ThrowIfNull(item);
        WorldPickup spawned = Release(item, release, worldSeconds) with { FromRaid = true };
        _pickups[spawned.Index] = spawned;
        _events.Add($"spawn #{spawned.Index} {Describe(item)} for {player} at {Describe(spawned.Location)} guid 0x{spawned.Guid:x}");
        return spawned;
    }

    /// <summary>
    /// Leaves an item in the place of something that stood there: a pickup no player dropped, which never takes merges and
    /// falls from where that stood. Clients get neither a drop time nor a dropping player.
    /// </summary>
    /// <param name="player">User id of the player whose doing it is, for the event line.</param>
    /// <param name="item">The stack.</param>
    /// <param name="location">Where it stood.</param>
    /// <param name="rotation">How it stood.</param>
    /// <param name="worldSeconds">Raid world time.</param>
    public void Leave(long player, ContainerItem item, Vector3D location, Rotator rotation, double worldSeconds)
    {
        ArgumentNullException.ThrowIfNull(item);
        WorldPickup left = Add(item, PickupFall.At(_collision, _items.PickupBodies.GetValueOrDefault(item.AssetIndex), location, rotation), worldSeconds) with
        {
            FromRaid = true,
            Left = true,
        };
        _pickups[left.Index] = left;
        _events.Add($"leave #{left.Index} {Describe(item)} by {player} at {Describe(left.Location)} guid 0x{left.Guid:x}");
    }

    /// <summary>
    /// Moves the falling pickups to where they are at a time, and destroys those whose time is up. One that comes to rest is
    /// a changed pickup and costs nothing from then on.
    /// </summary>
    /// <param name="worldSeconds">Raid world time.</param>
    public void Advance(double worldSeconds)
    {
        for (int index = _vanishing.Count - 1; index >= 0; index--)
        {
            (int pickup, double at) = _vanishing[index];
            if (worldSeconds < at)
            {
                continue;
            }

            _vanishing.RemoveAt(index);

            // One that floats to its picker goes the usual way.
            if (_pickups[pickup] is not { PickedUpBy: null, Destroyed: false })
            {
                continue;
            }

            _pickups[pickup] = _pickups[pickup] with { Destroyed = true, Falling = false };
            _falls.Remove(pickup);
            _events.Add($"vanish #{pickup} guid 0x{_pickups[pickup].Guid:x}");
        }

        if (_falls.Count == 0)
        {
            return;
        }

        foreach ((int index, PickupFall fall) in _falls.ToArray())
        {
            WorldPickup pickup = _pickups[index];
            fall.Advance(worldSeconds - pickup.DroppedAt, MostFallSteps);
            _pickups[index] = pickup with
            {
                Location = fall.Location,
                Rotation = fall.Rotation,
                Velocity = fall.Velocity,
                AngularVelocity = fall.AngularVelocity,
                Falling = !fall.Resting,
                Revision = fall.Resting ? pickup.Revision + 1 : pickup.Revision,
            };
            if (!fall.Resting)
            {
                continue;
            }

            _falls.Remove(index);
            _events.Add($"rest #{index} at {Describe(fall.Location)}");
        }
    }

    /// <summary>
    /// Makes the resting pickups fall that lay on or against placed bodies that are gone, those the map placed included. One
    /// that something else holds comes to rest where it is.
    /// </summary>
    /// <param name="gone">The bodies (<see cref="DoorCollision.TakeGone"/>).</param>
    /// <param name="worldSeconds">Raid world time.</param>
    public void DropFrom(IReadOnlyList<int> gone, double worldSeconds)
    {
        ArgumentNullException.ThrowIfNull(gone);
        if (_collision is null)
        {
            return;
        }

        for (int index = 0; index < _pickups.Count; index++)
        {
            WorldPickup pickup = _pickups[index];
            if (pickup is not { PickedUpBy: null, Destroyed: false, Falling: false }
                || PickupFall.From(_collision, _items.PickupBodies.GetValueOrDefault(pickup.Item.AssetIndex), pickup.Location, pickup.Rotation, gone,
                    worldSeconds - pickup.DroppedAt) is not { } fall)
            {
                continue;
            }

            _falls[index] = fall;
            _pickups[index] = pickup with { Simulated = true, Falling = true, Revision = pickup.Revision + 1 };
            _events.Add($"fall #{index} from {Describe(fall.Location)}");
        }
    }

    /// <summary>
    /// A player takes what fits of a pickup into their inventory. A pickup already taken whole is left alone; one
    /// taken whole keeps its actor until <see cref="Expire"/> destroys it.
    /// </summary>
    /// <param name="index">Pickup index.</param>
    /// <param name="player">User id of the picking player.</param>
    /// <param name="inventory">The picking player's inventory.</param>
    /// <param name="pawn">The picking player's character.</param>
    /// <param name="now">Raid clock.</param>
    /// <returns>The amount taken.</returns>
    public int PickUp(int index, long player, RaidInventory inventory, ulong pawn, double now)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        WorldPickup pickup = _pickups[index];
        if (pickup.PickedUpBy is not null || pickup.Destroyed)
        {
            _events.Add($"pickup #{index} by {player} ignored: already taken");
            return 0;
        }

        int taken = inventory.PickUp(pickup.Item);
        if (taken <= 0)
        {
            _events.Add($"pickup #{index} by {player} ignored: no room for {Describe(pickup.Item)}");
            return 0;
        }

        int left = pickup.Item.Amount - taken;
        _pickups[index] = pickup with
        {
            Item = pickup.Item with { Amount = left },
            Revision = pickup.Revision + 1,
            PickedUpBy = left == 0 ? pawn : null,
            PickedUpAt = left == 0 ? now : null,
            Falling = pickup.Falling && left > 0,
        };
        if (left == 0)
        {
            _falls.Remove(index);
        }

        _events.Add(left == 0
            ? $"pickup #{index} {Describe(pickup.Item)} by {player}"
            : $"pickup #{index} {taken} of {Describe(pickup.Item)} by {player}, {left} left");
        return taken;
    }

    /// <summary>Destroys the pickups taken whole at least <see cref="DestroySeconds"/> ago.</summary>
    /// <param name="now">Raid clock.</param>
    public void Expire(double now)
    {
        for (int index = 0; index < _pickups.Count; index++)
        {
            if (_pickups[index] is not { Destroyed: false, PickedUpAt: { } at } pickup || now < at + DestroySeconds)
            {
                continue;
            }

            _pickups[index] = pickup with { Destroyed = true };
            _events.Add($"destroy #{index} guid 0x{pickup.Guid:x}");
        }
    }

    /// <summary>The pickups a player at a location gets: those on the ground within their net cull distance.</summary>
    /// <param name="location">The player's location.</param>
    /// <returns>The pickups, nearest first.</returns>
    public IReadOnlyList<WorldPickup> Relevant(Vector3D location) =>
        [.. _pickups.Where(pickup => pickup is { PickedUpBy: null, Destroyed: false } && Distance(pickup.Location, location) <= Pickups.NetCullDistance)
            .OrderBy(pickup => Distance(pickup.Location, location)).ThenBy(pickup => pickup.Index)];

    /// <summary>Exports pickup class defaults and data assets by name; the client loads them.</summary>
    /// <param name="roots">Ids to export: <see cref="Archetype"/>, a pickup's <see cref="WorldPickup.DataAsset"/> or an item's (<see cref="DataAsset"/>).</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ExportBunch(IReadOnlyList<ulong> roots) => Bunches.Exports(_exports, roots);

    /// <summary>
    /// Opens a pickup's channel: spawns the actor where it lies with all its properties, or, for a client that keeps
    /// it dormant or has it from a level, names the actor it already has and brings it up to date. A map pickup sends no rounds in the clip,
    /// drop time or dropping player; an operator's pickup sends no dropping player, and one left in the place of something
    /// else no drop time either.
    /// </summary>
    /// <param name="pickup">The pickup.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OpenBunch(WorldPickup pickup, int channel, int sequence)
    {
        ArgumentNullException.ThrowIfNull(pickup);
        PickupProperties properties = new()
        {
            ReplicateMovement = pickup.PickedUpBy is null ? null : false,
            Role = NetRole.Authority,
            RemoteRole = NetRole.SimulatedProxy,
            Movement = pickup is { InLevel: not null, Simulated: false } ? null : Movement(pickup),
            DataAsset = pickup.DataAsset,
            Item = Item(pickup.Item, clip: !pickup.FromMap),
            ModVisualIndices = ModVisualIndices(pickup.Item),
            DropServerWorldTime = pickup.FromMap || pickup.Left ? null : pickup.DroppedAt,
            DroppingPlayerId = pickup.FromMap || pickup.FromRaid ? null : pickup.DroppingPlayerId,
            PickedUpBy = pickup.PickedUpBy,
        };
        ActorContentBlock actor = _replication.Encode(Pickups.ActorClass, properties.ToValues(), Objects(pickup));
        if (pickup.InLevel is not null)
        {
            return new StaticActorInitialization(new StaticActorReference(pickup.Guid), [actor]).ToBunch(channel, sequence);
        }

        ActorSpawn spawn = new(pickup.Guid, Archetype, 0, pickup.Location, pickup.Rotation);
        return new ActorInitialization(spawn, null, [actor]).ToBunch(channel, sequence, [pickup.DataAsset]);
    }

    /// <summary>Names the pickup's components.</summary>
    /// <param name="pickup">The pickup.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch ComponentExportBunch(WorldPickup pickup)
    {
        ArgumentNullException.ThrowIfNull(pickup);
        ObjectExports exports = new([
            new DynamicActorExport(pickup.Guid),
            new StableSubobjectExport(pickup.Interaction, pickup.Guid, Pickups.InteractionComponent, 0),
            new StableSubobjectExport(pickup.RootCollider, pickup.Guid, Pickups.RootColliderComponent, 0),
        ]);
        return Bunches.Exports(exports, [pickup.Interaction, pickup.RootCollider]);
    }

    /// <summary>
    /// Sends the pickup's interaction: attached to the collider that also carries its prompt, idle while the pickup lies
    /// there, succeeded and disabled once taken whole. That of a pickup in a level is attached already.
    /// </summary>
    /// <param name="pickup">The pickup.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch InteractionBunch(WorldPickup pickup, int channel)
    {
        ArgumentNullException.ThrowIfNull(pickup);
        if (pickup.InLevel is not null)
        {
            return Bunches.Actor(channel, writer => WriteInteraction(writer, pickup, InteractionStateContent(pickup)));
        }

        ActorContentBlock interaction = _replication.Encode(Pickups.InteractionClass, new Dictionary<string, object?>
        {
            [PropertyNames.AttachParent] = pickup.RootCollider,
            [PropertyNames.CurrentInteractionState] = (ulong)InteractionState(pickup),
            [PropertyNames.ProxyPromptComponentOrStyle] = new ComponentOrStyle(pickup.RootCollider),
        }, new Dictionary<ulong, string> { [pickup.RootCollider] = Pickups.RootColliderClass });
        return Bunches.Actor(channel, writer =>
        {
            new StableSubobjectContent(pickup.Interaction, interaction).Write(writer);
            if (pickup.ComponentClass is { } componentClass)
            {
                new DynamicSubobjectContent(pickup.ExtraComponent, componentClass, new ActorContentBlock([], 0, false), null).Write(writer);
            }
        });
    }

    /// <summary>
    /// Brings an open pickup channel up to date: the amount after a merge or a partial pickup and where a simulated pickup
    /// is; once taken whole, instead of that, movement off, the picker (clients float the item to them) and the interaction
    /// succeeded and disabled.
    /// </summary>
    /// <param name="pickup">The pickup.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch UpdateBunch(WorldPickup pickup, int channel)
    {
        ArgumentNullException.ThrowIfNull(pickup);
        PickupProperties properties = new()
        {
            ReplicateMovement = pickup.PickedUpBy is null ? null : false,
            Movement = pickup is { Simulated: true, PickedUpBy: null } ? Movement(pickup) : null,
            Item = new PickupItem { Amount = pickup.Item.Amount },
            PickedUpBy = pickup.PickedUpBy,
        };
        ActorContentBlock actor = _replication.Encode(Pickups.ActorClass, properties.ToValues(), Objects(pickup));
        ActorContentBlock? interaction = pickup.PickedUpBy is null ? null : InteractionStateContent(pickup);
        return Bunches.Actor(channel, writer =>
        {
            actor.Write(writer);
            if (interaction is not null)
            {
                WriteInteraction(writer, pickup, interaction);
            }
        });
    }

    /// <summary>Sends where a falling pickup is and how it moves; clients simulate it on from there.</summary>
    /// <param name="pickup">The pickup.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch MovementBunch(WorldPickup pickup, int channel)
    {
        ArgumentNullException.ThrowIfNull(pickup);
        return Bunches.Actor(channel, _replication.Encode(Pickups.ActorClass, new PickupProperties { Movement = Movement(pickup) }.ToValues()));
    }

    /// <summary>Destroys a pickup whose channel is closed (dormant) on the client: opens and closes it naming only the actor.</summary>
    /// <param name="pickup">The pickup.</param>
    /// <param name="channel">A free channel index.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch DestroyBunch(WorldPickup pickup, int channel)
    {
        ArgumentNullException.ThrowIfNull(pickup);
        BitWriter writer = new();
        NetGuid.Write(writer, pickup.Guid);
        return new ChannelBunch(channel, writer.ToArray(), writer.Length) { Name = ChannelName.Actor, Opened = true, CloseReason = Bunches.Destroyed };
    }

    // Adds a pickup that falls from where a character lets go of it.
    private WorldPickup Release(ContainerItem item, PickupRelease release, double worldSeconds) =>
        Add(item, PickupFall.Start(_collision, _items.PickupBodies.GetValueOrDefault(item.AssetIndex), release), worldSeconds);

    // Adds a pickup that falls.
    private WorldPickup Add(ContainerItem item, PickupFall fall, double worldSeconds)
    {
        if (!_dataAssets.TryGetValue(item.AssetIndex, out ulong dataAsset))
        {
            throw new InvalidOperationException("The item has no data asset to show in the world");
        }

        WorldPickup released = new(_pickups.Count, _firstGuid + (GuidStride * (ulong)_pickups.Count), dataAsset, item, fall.Location, fall.Rotation, 0, 0, worldSeconds)
        {
            Simulated = true,
            Falling = true,
        };
        _pickups.Add(released);
        _falls[released.Index] = fall;
        return released;
    }

    // A pickup's replicated movement: a placed one only stands there; one let go in the raid is a simulated body, asleep
    // once it rests.
    private static RepMovement Movement(WorldPickup pickup) => new(pickup.Location, pickup.Rotation)
    {
        LinearVelocity = pickup.Falling ? pickup.Velocity : default,
        AngularVelocity = pickup.Falling ? pickup.AngularVelocity : default,
        RepPhysics = pickup.Simulated,
        SimulatedPhysicSleep = pickup is { Simulated: true, Falling: false },
    };

    // The stack as a pickup replicates it. Durability goes only when below full, as with items that have none; the
    // rounds in the clip only with a clip.
    private static PickupItem Item(ContainerItem item, bool clip)
    {
        sbyte durability = ItemDurability.Quantize(item.Durability);
        return new PickupItem
        {
            DataAssetIndex = item.AssetIndex,
            Quality = checked((sbyte)item.Quality),
            Amount = item.Amount,
            QuantizedDurability = durability < ItemDurability.Full ? durability : null,
            AmmoInClip = clip ? checked((ushort)item.AmmoInClip) : null,
            Guid = item.Id,
            SkinReplicationIndex = item.Skin?.Index,
        };
    }

    // Installed weapon mod visual indices per mod slot, or null when the item has no installed mods.
    private byte[]? ModVisualIndices(ContainerItem item)
    {
        if (item.Mods is not { Count: > 0 } mods || !mods.Any(static mod => mod is not null)
            || !_items.Firearms.TryGetValue(item.AssetIndex, out FirearmDefinition? firearm) || firearm.ModSlots.Count == 0)
        {
            return null;
        }

        return [.. Enumerable.Range(0, firearm.ModSlots.Count).Select(slot => slot < mods.Count && mods[slot] is { } mod
            ? _items.ModPositions.GetValueOrDefault(mod.AssetIndex, (byte)WeaponProtocol.EmptyModSlot)
            : (byte)WeaponProtocol.EmptyModSlot)];
    }

    private static CurrentInteractionState InteractionState(WorldPickup pickup) =>
        pickup.PickedUpBy is null ? CurrentInteractionState.Idle : CurrentInteractionState.SuccessDisabled;

    private ActorContentBlock InteractionStateContent(WorldPickup pickup) =>
        _replication.Encode(Pickups.InteractionClass, new Dictionary<string, object?> { [PropertyNames.CurrentInteractionState] = (ulong)InteractionState(pickup) });

    private static void WriteInteraction(BitWriter writer, WorldPickup pickup, ActorContentBlock content)
    {
        if (pickup.InLevel is null)
        {
            new StableSubobjectContent(pickup.Interaction, content).Write(writer);
            return;
        }

        new StaticSubobjectContent(pickup.Interaction, content).Write(writer);
    }

    // The objects a pickup's properties name: its item's data asset and, once taken, the picker's character.
    private Dictionary<ulong, string> Objects(WorldPickup pickup)
    {
        Dictionary<ulong, string> objects = pickup.PickedUpBy is { } pawn ? _state.Objects([pawn]) : [];
        objects[pickup.DataAsset] = Pickups.DataAssetClass;
        return objects;
    }

    private static string Describe(ContainerItem item) => $"item {item.AssetIndex} x{item.Amount}";

    private static string Describe(Vector3D location) => string.Create(CultureInfo.InvariantCulture, $"({location.X:0},{location.Y:0},{location.Z:0})");

    private static double Distance(Vector3D a, Vector3D b) =>
        Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)) + ((a.Z - b.Z) * (a.Z - b.Z)));
}
