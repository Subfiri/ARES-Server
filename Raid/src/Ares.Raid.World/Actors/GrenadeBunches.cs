using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// What clients are sent about the standard timed grenades raiders throw (<see cref="WorldGrenades"/>).
/// Uses the game's real <c>AGrenadeWorldItem</c> replication layout (<see cref="ClassPaths.GrenadeWorldItem"/>)
/// and each grenade's own extracted <see cref="ThrowableDefinition.ThrowActorClass"/> default object.
/// </summary>
public sealed class GrenadeBunches
{
    /// <summary>The replication layout class for standard timed grenades (<c>AGrenadeWorldItem</c>).</summary>
    public const string ActorClass = ClassPaths.GrenadeWorldItem;
    private const ulong FirstExportGuid = 0x3E1801;

    // Dynamic ids: between those of the buried mines (0x3B000000) and the fires of ARCs (0x3C000000).
    private const ulong FirstGuid = 0x3B800000;
    private const ulong GuidStride = 2;

    private readonly ReplicationContext _replication;
    private readonly WorldState? _state;
    private readonly Dictionary<string, ulong> _archetypes = new(StringComparer.Ordinal);
    private readonly ObjectExports _exports;

    /// <summary>Names the actor classes of the supported throwable grenades.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="state">The raid's actors: the characters that throw grenades.</param>
    /// <param name="throwables">The extracted throwables.</param>
    public GrenadeBunches(ReplicationContext replication, WorldState? state, IEnumerable<ThrowableDefinition> throwables)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _state = state;
        ArgumentNullException.ThrowIfNull(throwables);

        List<StaticObjectExport> records = [];
        foreach (string path in throwables.Select(item => item.ThrowActorClass).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            int dot = path.LastIndexOf('.');
            if (dot <= 0 || dot == path.Length - 1)
            {
                throw new ArgumentException($"Invalid throw actor class path '{path}': expected '<package>.<class>'.", nameof(throwables));
            }

            ulong package = FirstExportGuid + (2 * (ulong)records.Count);
            records.Add(new StaticObjectExport(package, 0, path[..dot], 0, false));
            ulong archetype = FirstExportGuid + (2 * (ulong)records.Count);
            records.Add(new StaticObjectExport(archetype, package, $"Default__{path[(dot + 1)..]}", 0, false));
            _archetypes[path] = archetype;
        }

        _exports = new ObjectExports(records);
    }

    /// <summary>The dynamic actor id of a grenade.</summary>
    /// <param name="index">Index of the grenade.</param>
    /// <returns>Its dynamic id.</returns>
    public static ulong Guid(int index) => FirstGuid + (GuidStride * (ulong)index);

    /// <summary>The class default of a grenade, which a client needs before the actor spawns.</summary>
    /// <param name="grenade">The grenade.</param>
    /// <returns>Its static id.</returns>
    public ulong Archetype(RaidGrenade grenade)
    {
        ArgumentNullException.ThrowIfNull(grenade);
        return _archetypes[grenade.Definition.ThrowActorClass];
    }

    /// <summary>Exports a grenade's class default by name so clients load the real blueprint.</summary>
    /// <param name="archetype">The class default (<see cref="Archetype"/>).</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ExportBunch(ulong archetype) => Bunches.Exports(_exports, [archetype]);

    /// <summary>Opens a grenade's channel: spawns the real <c>AGrenadeWorldItem</c> actor with simulated physics.</summary>
    /// <param name="grenade">The grenade.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="named">Whether the client has the character who threw it.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OpenBunch(RaidGrenade grenade, int channel, int sequence, bool named)
    {
        ArgumentNullException.ThrowIfNull(grenade);
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.ReplicatedMovement] = Movement(grenade),
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.MyRepCollisionEnabled] = ArcGrenades.CollisionEnabled,
            [PropertyNames.MyRepCollisionProfile] = new NetworkName(ArcGrenades.CollisionProfile, 0),
            [PropertyNames.MyRepSimulatePhysics] = true,
        };
        if (named && _state is not null)
        {
            values[PropertyNames.Instigator] = (ulong)grenade.Owner.Pawn;
        }

        ActorContentBlock actor = _replication.Encode(ClassPaths.GrenadeWorldItem, values, named && _state is not null ? _state.Objects([grenade.Owner.Pawn]) : null);
        ActorSpawn spawn = new(Guid(grenade.Index), Archetype(grenade), 0, grenade.Location, grenade.Rotation)
        {
            Velocity = grenade.Velocity == default ? null : grenade.Velocity,
        };
        return new ActorInitialization(spawn, null, [actor]).ToBunch(channel, sequence, []);
    }

    /// <summary>Sends the grenade's updated movement.</summary>
    /// <param name="grenade">The grenade.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch MovementBunch(RaidGrenade grenade, int channel)
    {
        ArgumentNullException.ThrowIfNull(grenade);
        return Bunches.Actor(channel, _replication.Encode(ClassPaths.GrenadeWorldItem, new Dictionary<string, object?>
        {
            [PropertyNames.ReplicatedMovement] = Movement(grenade),
        }));
    }

    /// <summary>Tells a client that the grenade exploded so it plays its detonation effects.</summary>
    /// <param name="channel">Channel index.</param>
    /// <param name="impact">Whether it went off on impact rather than on its fuse.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ExplodeBunch(int channel, bool impact = false) =>
        Bunches.Actor(channel, _replication.Calls().Call(
            ClassPaths.GrenadeWorldItem,
            ArcGrenades.Destroy,
            new Dictionary<string, object?> { [PropertyNames.DestructionTriggerType] = impact ? ArcGrenades.Impact : ArcGrenades.Exploded },
            RpcDirection.Multicast));

    private static RepMovement Movement(RaidGrenade grenade) =>
        new(grenade.Location, grenade.Rotation) { LinearVelocity = grenade.Velocity, RepPhysics = true };
}
