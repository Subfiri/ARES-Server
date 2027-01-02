using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// What clients are sent about the missiles of throwables (<see cref="ThrownMissiles"/>). A client moves one from place to place, as
/// it does an ARC's missile that finds its target by itself (<see cref="ArcHomingMissiles"/>), and shows how it ends by whether it got a target.
/// </summary>
public sealed class ThrownMissileBunches
{
    private const ulong FirstExportGuid = 0x3E6001;

    // Dynamic ids: after those of the ziplines raiders put up (0x42000000). A missile takes three, its own and its components'.
    private const ulong FirstGuid = 0x43000000;
    private const ulong GuidStride = 6;

    private readonly ReplicationContext _replication;
    private readonly WorldState _state;
    private readonly Dictionary<string, ulong> _archetypes = new(StringComparer.Ordinal);
    private readonly ObjectExports _exports;

    /// <summary>Names the actor classes of the missiles.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="state">The raid's actors: the characters that throw them.</param>
    /// <param name="throwables">The extracted throwables.</param>
    public ThrownMissileBunches(ReplicationContext replication, WorldState state, IEnumerable<ThrowableDefinition> throwables)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        ArgumentNullException.ThrowIfNull(throwables);
        List<StaticObjectExport> records = [];
        foreach (string path in throwables.Select(item => item.Missiles?.ActorClass).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            int dot = path.LastIndexOf('.');
            ulong package = FirstExportGuid + (2 * (ulong)records.Count);
            _archetypes[path] = package + 2;
            records.Add(new StaticObjectExport(package, 0, path[..dot], 0, false));
            records.Add(new StaticObjectExport(package + 2, package, $"Default__{path[(dot + 1)..]}", 0, false));
        }

        _exports = new ObjectExports(records);
    }

    /// <summary>The class default of a throwable's missiles, which a client needs before one spawns.</summary>
    /// <param name="missiles">What the throwable sends.</param>
    /// <returns>Its static id.</returns>
    public ulong Archetype(ThrowableMissiles missiles)
    {
        ArgumentNullException.ThrowIfNull(missiles);
        return _archetypes[missiles.ActorClass];
    }

    /// <summary>Names a class default for a client.</summary>
    /// <param name="archetype">The class default (<see cref="Archetype"/>).</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ExportBunch(ulong archetype) => Bunches.Exports(_exports, [archetype]);

    /// <summary>Names a missile's components. Send it just before the open, whose content already refers to them.</summary>
    /// <param name="missile">The missile.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch ComponentExportBunch(ThrownMissile missile)
    {
        ArgumentNullException.ThrowIfNull(missile);
        ulong actor = Guid(missile.Index);
        ObjectExports exports = new([
            new DynamicActorExport(actor),
            new StableSubobjectExport(Mover(missile), actor, ArcHomingMissiles.MovementComponent, ArcHomingMissiles.MovementExportChecksum),
            new StableSubobjectExport(Targeting(missile), actor, ThrowableMissileComponent.Name, ThrowableMissileComponent.ExportChecksum),
        ]);
        return Bunches.Exports(exports, Own(missile) is null ? [Mover(missile), Targeting(missile)] : [Mover(missile)]);
    }

    /// <summary>Opens a missile's channel: spawns it where it is, as it is now.</summary>
    /// <param name="missile">The missile.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="named">Whether the client has the character who threw it.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OpenBunch(ThrownMissile missile, int channel, int sequence, bool named)
    {
        ArgumentNullException.ThrowIfNull(missile);
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.ReplicatedMovement] = Movement(missile),
            [PropertyNames.Role] = (ulong)NetRole.Authority,
        };
        uint thrower = missile.Grenade.Owner.Pawn;
        if (named)
        {
            values[PropertyNames.Instigator] = (ulong)thrower;
        }

        ActorContentBlock actor = _replication.Encode(Layout(missile), values, named ? _state.Objects([thrower]) : null);
        ActorSpawn spawn = new(Guid(missile.Index), Archetype(missile.Missiles), 0, missile.Location, missile.Rotation)
        {
            Velocity = missile.Velocity == default ? null : missile.Velocity,
        };
        return new ActorInitialization(spawn, null, [actor])
        {
            Components =
            [
                Moved(missile),
                .. missile.Armed && Own(missile) is null ? (StableSubobjectContent[])[new StableSubobjectContent(Targeting(missile), ThrowableMissileComponent.TargetReceived(true))] : [],
            ],
        }.ToBunch(channel, sequence, []);
    }

    /// <summary>A missile's movement now.</summary>
    /// <param name="missile">The missile.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch MovementBunch(ThrownMissile missile, int channel)
    {
        ArgumentNullException.ThrowIfNull(missile);
        ActorContentBlock actor = _replication.Encode(Layout(missile), new Dictionary<string, object?> { [PropertyNames.ReplicatedMovement] = Movement(missile) });
        return Bunches.Actor(channel, writer =>
        {
            actor.Write(writer);
            Moved(missile).Write(writer);
        });
    }

    /// <summary>Tells a client that a missile got its target.</summary>
    /// <param name="missile">The missile.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch ArmedBunch(ThrownMissile missile, int channel)
    {
        ArgumentNullException.ThrowIfNull(missile);
        return Bunches.Actor(channel, new StableSubobjectContent(Targeting(missile), ThrowableMissileComponent.TargetReceived(true)).Write);
    }

    /// <summary>Tells a client where a missile hit something: it shows an explosion, or a dud for one without a target.</summary>
    /// <param name="missile">The missile, ended.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch HitBunch(ThrownMissile missile, int channel)
    {
        ArgumentNullException.ThrowIfNull(missile);
        return Own(missile) is { } own
            ? Bunches.Actor(channel, _replication.Calls().Call(own, FunctionNames.MulticastExploded, new Dictionary<string, object?>(), RpcDirection.Multicast))
            : ArcShellBunches.HitBunch(_replication, missile.Location, missile.HitNormal, channel);
    }

    // The class of a missile that knows no target and ends with a call of its own; null for any other.
    private static string? Own(ThrownMissile missile) => ThrownItems.Of(missile.Grenade.Definition.TechnicalName)?.MissileClass;

    private static string Layout(ThrownMissile missile) => Own(missile) ?? ThrowableMissileComponent.ActorClass;

    // The dynamic id of the missile with an index.
    private static ulong Guid(int index) => FirstGuid + (GuidStride * (ulong)index);

    private static ulong Mover(ThrownMissile missile) => Guid(missile.Index) + 2;

    private static ulong Targeting(ThrownMissile missile) => Guid(missile.Index) + 4;

    private static StableSubobjectContent Moved(ThrownMissile missile) => new(Mover(missile), ArcHomingMissiles.Movement(missile.MaxSpeed, missile.MovedAt));

    private static RepMovement Movement(ThrownMissile missile) => new(missile.Location, missile.Rotation) { LinearVelocity = missile.Velocity };
}
