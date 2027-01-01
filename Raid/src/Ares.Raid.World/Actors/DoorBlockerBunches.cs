using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>What clients are sent about the Door Blockers that hang on doors (<see cref="WorldDoorBlockers"/>).</summary>
public sealed class DoorBlockerBunches : IPutDownBunches<RaidDoorBlocker>
{
    // Static ids of the classes' defaults, and dynamic ids of the actors, clear of every other family's.
    private const ulong FirstExportGuid = 0x3E5801;
    private const ulong FirstGuid = 0x3A800000;
    private const ulong GuidStride = 8;

    private readonly ReplicationContext _replication;
    private readonly WorldState _state;
    private readonly DoorCatalog _doors;
    private readonly Dictionary<string, ulong> _archetypes = new(StringComparer.Ordinal);
    private readonly ObjectExports _exports;

    /// <summary>Names the classes of the game's Door Blockers.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="state">The raid's actors: the characters that put blockers up.</param>
    /// <param name="doors">The map's doors.</param>
    /// <param name="blockers">The game's Door Blockers.</param>
    public DoorBlockerBunches(ReplicationContext replication, WorldState state, DoorCatalog doors, IEnumerable<DoorBlockerDefinition> blockers)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _doors = doors ?? throw new ArgumentNullException(nameof(doors));
        ArgumentNullException.ThrowIfNull(blockers);
        NamedExports exports = new(FirstExportGuid);
        foreach (string path in blockers.Select(blocker => blocker.ActorClass).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            _archetypes[path] = exports.AddClassDefault(path);
        }

        _exports = exports.Build();
    }

    /// <inheritdoc />
    public ulong Archetype(RaidDoorBlocker thing)
    {
        ArgumentNullException.ThrowIfNull(thing);
        return _archetypes[thing.Blocker.ActorClass];
    }

    /// <inheritdoc />
    public ChannelBunch ExportBunch(ulong archetype) => Bunches.Exports(_exports, [archetype]);

    /// <inheritdoc />
    /// <remarks>It names its door, which tells it when the blocker comes off.</remarks>
    public ChannelBunch OpenBunch(RaidDoorBlocker thing, int channel, int sequence, bool named)
    {
        ArgumentNullException.ThrowIfNull(thing);
        ulong door = _doors.Doors[thing.Door].Guid;
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.ReplicatedMovement] = new RepMovement(thing.Location, thing.Rotation),
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.LinkedDoor] = door,
        };
        Dictionary<ulong, string> objects = _state.Objects(named ? [thing.Owner.Pawn] : []);
        objects[door] = DoorClasses.ActorClass;
        if (named)
        {
            values[PropertyNames.Instigator] = (ulong)thing.Owner.Pawn;
        }

        ActorContentBlock actor = _replication.Encode(ClassPaths.DeployedDoorBlocker, values, objects);
        ulong guid = FirstGuid + (GuidStride * (ulong)thing.Index);
        return new ActorInitialization(new ActorSpawn(guid, Archetype(thing), 0, thing.Location, thing.Rotation), null, [actor]).ToBunch(channel, sequence, []);
    }

    /// <inheritdoc />
    public ChannelBunch OwnerBunch(RaidDoorBlocker thing, int channel)
    {
        ArgumentNullException.ThrowIfNull(thing);
        return Bunches.Actor(channel, _replication.Encode(ClassPaths.DeployedDoorBlocker,
            new Dictionary<string, object?> { [PropertyNames.Instigator] = (ulong)thing.Owner.Pawn }, _state.Objects([thing.Owner.Pawn])));
    }

    /// <inheritdoc />
    public ChannelBunch ComponentBunch(RaidDoorBlocker thing) => throw new InvalidOperationException("Nobody takes a Door Blocker back");

    /// <inheritdoc />
    public ChannelBunch InteractionBunch(RaidDoorBlocker thing, int channel) => throw new InvalidOperationException("Nobody takes a Door Blocker back");
}
