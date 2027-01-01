using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>What clients are sent about the traps, flags and boxes raiders put down (<see cref="WorldTraps"/>).</summary>
public sealed class TrapBunches : IPutDownBunches<RaidTrap>
{
    // Static ids of the classes' defaults, clear of every other family's.
    private const ulong FirstExportGuid = 0x3E5001;

    // Dynamic ids, clear of every other family's. Each trap takes its actor id and those of its components after it.
    private const ulong FirstGuid = 0x3A000000;
    private const ulong GuidRoom = 0x800000;
    private const ulong GuidStride = 8;
    private const ulong InteractionOffset = 4;

    private readonly ReplicationContext _replication;
    private readonly WorldState _state;
    private readonly Dictionary<string, ulong> _archetypes = new(StringComparer.Ordinal);
    private readonly ObjectExports _exports;

    /// <summary>Names the classes of the game's traps and of what is left of them.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="state">The raid's actors: the characters that put traps down.</param>
    /// <param name="traps">The game's traps.</param>
    public TrapBunches(ReplicationContext replication, WorldState state, IEnumerable<DeployableTrapDefinition> traps)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        ArgumentNullException.ThrowIfNull(traps);
        NamedExports exports = new(FirstExportGuid);
        foreach (string path in traps.Select(trap => trap.ActorClass).Concat(DeployedTraps.Remains.Values).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            _archetypes[path] = exports.AddClassDefault(path);
        }

        _exports = exports.Build();
    }

    /// <summary>The actor of a trap.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <returns>Its dynamic id.</returns>
    public static ulong Guid(int index) => FirstGuid + (GuidStride * (ulong)index);

    /// <summary>The interaction that disarms a trap.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <returns>Its id.</returns>
    public static ulong DisarmInteraction(int index) => Guid(index) + InteractionOffset;

    /// <summary>The trap a client names by one of its ids.</summary>
    /// <param name="guid">Object id.</param>
    /// <param name="interaction">Whether the id is to be that of its interaction instead of its actor.</param>
    /// <returns>Index the trap has if there is one; null for another object.</returns>
    public static int? IndexOf(ulong guid, bool interaction) =>
        guid is >= FirstGuid and < FirstGuid + GuidRoom && !NetGuid.IsStatic(guid) && (guid - FirstGuid) % GuidStride == (interaction ? InteractionOffset : 0)
            ? (int)((guid - FirstGuid) / GuidStride)
            : null;

    /// <summary>The class default of a trap, which a client needs before the trap.</summary>
    /// <param name="trap">The trap.</param>
    /// <returns>Its static id.</returns>
    public ulong Archetype(RaidTrap trap)
    {
        ArgumentNullException.ThrowIfNull(trap);
        return _archetypes[trap.ActorClass];
    }

    /// <summary>Exports a class default by name; the client loads it.</summary>
    /// <param name="archetype">The class default (<see cref="Archetype"/>).</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ExportBunch(ulong archetype) => Bunches.Exports(_exports, [archetype]);

    /// <summary>Opens a trap's channel: spawns it where it is, as it is now.</summary>
    /// <param name="trap">The trap.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="named">Whether the client has the character of who put it down, so that it can be named.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OpenBunch(RaidTrap trap, int channel, int sequence, bool named)
    {
        ArgumentNullException.ThrowIfNull(trap);
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.ReplicatedMovement] = new RepMovement(trap.Location, trap.Rotation),
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.MyRepCollisionEnabled] = JumpMines.CollisionEnabled,
        };
        if (named)
        {
            values[PropertyNames.Instigator] = (ulong)trap.Owner.Pawn;
        }

        // Clients draw the trails of each box's rockets together.
        if (trap.Kind == TrapKind.Fireworks)
        {
            values[PropertyNames.BoxId] = (short)(trap.Index + 1);
        }

        AddState(trap, values);
        ActorContentBlock actor = _replication.Encode(DeployedTraps.LayoutOf(trap.Kind), values, named ? _state.Objects([trap.Owner.Pawn]) : null);
        return new ActorInitialization(new ActorSpawn(Guid(trap.Index), Archetype(trap), 0, trap.Location, trap.Rotation), null, [actor]).ToBunch(channel, sequence, []);
    }

    /// <inheritdoc />
    public ChannelBunch ComponentBunch(RaidTrap thing)
    {
        ArgumentNullException.ThrowIfNull(thing);
        return MineBunches.Components(Guid(thing.Index));
    }

    /// <inheritdoc />
    public ChannelBunch InteractionBunch(RaidTrap thing, int channel) => MineBunches.DisarmingBunch(_replication, thing, Guid(thing.Index), channel);

    /// <summary>Names who put a trap down, once the client has their character: they may always disarm it.</summary>
    /// <param name="trap">The trap.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OwnerBunch(RaidTrap trap, int channel)
    {
        ArgumentNullException.ThrowIfNull(trap);
        return Bunches.Actor(channel, _replication.Encode(DeployedTraps.LayoutOf(trap.Kind), new Dictionary<string, object?> { [PropertyNames.Instigator] = (ulong)trap.Owner.Pawn },
            _state.Objects([trap.Owner.Pawn])));
    }

    /// <summary>What a trap shows now: whether it rings, or how long its laser is.</summary>
    /// <param name="trap">The trap, which shows something.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch StateBunch(RaidTrap trap, int channel)
    {
        ArgumentNullException.ThrowIfNull(trap);
        Dictionary<string, object?> values = [];
        AddState(trap, values);
        return Bunches.Actor(channel, _replication.Encode(DeployedTraps.LayoutOf(trap.Kind), values));
    }

    /// <summary>Tells a client something that happened to a trap.</summary>
    /// <param name="trap">The trap.</param>
    /// <param name="call">What happened.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch CallBunch(RaidTrap trap, TrapCall call, int channel)
    {
        ArgumentNullException.ThrowIfNull(trap);
        ArgumentNullException.ThrowIfNull(call);
        return Bunches.Actor(channel, _replication.Calls().Call(DeployedTraps.LayoutOf(trap.Kind), call.Function, call.Values, RpcDirection.Multicast));
    }

    /// <summary>Tells a client why a trap is destroyed, for it to show that.</summary>
    /// <param name="trap">The trap, which was destroyed or taken away.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch EndBunch(RaidTrap trap, int channel)
    {
        ArgumentNullException.ThrowIfNull(trap);
        return CallBunch(trap, new TrapCall(JumpMines.Destroy, new Dictionary<string, object?>
        {
            [PropertyNames.DestructionTriggerType] = trap.Destroyed ? JumpMines.Burst : JumpMines.TakenAway,
        }), channel);
    }

    private static void AddState(RaidTrap trap, Dictionary<string, object?> values)
    {
        if (trap.Kind == TrapKind.Noisemaker)
        {
            values[PropertyNames.CurrentTrapState] = (ulong)(trap.Rings ? NoisemakerState.Alarmed : NoisemakerState.Idle);
        }

        if (trap.Laser is { } laser)
        {
            values[PropertyNames.LaserLength] = laser;
        }
    }
}
