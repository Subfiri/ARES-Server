using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>What clients are sent about the mines raiders put down (<see cref="WorldMines"/>).</summary>
public sealed class MineBunches : IPutDownBunches<RaidMine>
{
    // Static ids of the classes' defaults: past those of the generators.
    private const ulong FirstExportGuid = 0x3DF801;

    // Dynamic ids, clear of every other family's. Each mine takes its actor id and those of its components after it.
    private const ulong FirstGuid = 0x3F000000;
    private const ulong GuidStride = 8;
    private const ulong MeshOffset = 2;
    private const ulong InteractionOffset = 4;

    private readonly ReplicationContext _replication;
    private readonly WorldState _state;
    private readonly Dictionary<string, ulong> _archetypes = new(StringComparer.Ordinal);
    private readonly ObjectExports _exports;

    /// <summary>Names the classes of the game's mines and stationary deployable traps.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="state">The raid's actors: the characters that put mines down.</param>
    /// <param name="mines">The game's mines.</param>
    /// <param name="traps">Optional stationary deployable traps.</param>
    public MineBunches(ReplicationContext replication, WorldState state, IEnumerable<JumpMineDefinition> mines, IEnumerable<DeployableTrapDefinition>? traps = null)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        ArgumentNullException.ThrowIfNull(mines);
        List<StaticObjectExport> records = [];
        IEnumerable<string> classes = mines.Select(mine => mine.ActorClass).Concat(traps?.Select(trap => trap.ActorClass) ?? []);
        foreach (string path in classes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            int dot = path.LastIndexOf('.');
            ulong package = FirstExportGuid + (2 * (ulong)records.Count);
            records.Add(new StaticObjectExport(package, 0, path[..dot], 0, false));
            ulong archetype = FirstExportGuid + (2 * (ulong)records.Count);
            records.Add(new StaticObjectExport(archetype, package, $"Default__{path[(dot + 1)..]}", 0, false));
            _archetypes[path] = archetype;
        }

        _exports = new ObjectExports(records);
    }

    /// <summary>The actor of a mine.</summary>
    /// <param name="index">Index of the mine.</param>
    /// <returns>Its dynamic id.</returns>
    public static ulong Guid(int index) => FirstGuid + (GuidStride * (ulong)index);

    /// <summary>The interaction that disarms a mine.</summary>
    /// <param name="index">Index of the mine.</param>
    /// <returns>Its id.</returns>
    public static ulong DisarmInteraction(int index) => Guid(index) + InteractionOffset;

    /// <summary>The mine a client names by one of its ids.</summary>
    /// <param name="guid">Object id.</param>
    /// <param name="interaction">Whether the id is to be that of its interaction instead of its actor.</param>
    /// <returns>Index the mine has if there is one; null for another object.</returns>
    public static int? IndexOf(ulong guid, bool interaction) =>
        guid >= FirstGuid && !NetGuid.IsStatic(guid) && (guid - FirstGuid) % GuidStride == (interaction ? InteractionOffset : 0) && (guid - FirstGuid) / GuidStride is <= int.MaxValue and var index
            ? (int)index
            : null;

    /// <summary>The class default of a mine, which a client needs before the mine.</summary>
    /// <param name="mine">The mine.</param>
    /// <returns>Its static id.</returns>
    public ulong Archetype(RaidMine mine)
    {
        ArgumentNullException.ThrowIfNull(mine);
        return _archetypes[mine.ActorClass];
    }

    /// <summary>Exports class defaults by name; the client loads them.</summary>
    /// <param name="archetype">The class default (<see cref="Archetype"/>).</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ExportBunch(ulong archetype) => Bunches.Exports(_exports, [archetype]);

    /// <summary>Opens a mine's channel: spawns it where it is.</summary>
    /// <param name="mine">The mine.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="named">Whether the client has the character of who put it down, so that it can be named.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OpenBunch(RaidMine mine, int channel, int sequence, bool named)
    {
        ArgumentNullException.ThrowIfNull(mine);
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.ReplicatedMovement] = Movement(mine),
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.MyRepCollisionEnabled] = JumpMines.CollisionEnabled,
        };
        if (named)
        {
            values[PropertyNames.Instigator] = (ulong)mine.Owner.Pawn;
        }

        ActorContentBlock actor = _replication.Encode(JumpMines.ActorClass, values, named ? _state.Objects([mine.Owner.Pawn]) : null);
        return new ActorInitialization(new ActorSpawn(Guid(mine.Index), Archetype(mine), 0, mine.Location, mine.Rotation), null, [actor]).ToBunch(channel, sequence, []);
    }

    /// <summary>Names a mine's components.</summary>
    /// <param name="mine">The mine.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ComponentBunch(RaidMine mine)
    {
        ArgumentNullException.ThrowIfNull(mine);
        return Components(Guid(mine.Index));
    }

    // The mesh and the interaction of something with the components of a mine, whose ids come after that of its actor.
    internal static ChannelBunch Components(ulong actor)
    {
        ObjectExports exports = new([
            new DynamicActorExport(actor),
            new StableSubobjectExport(actor + MeshOffset, actor, JumpMines.Mesh, 0),
            new StableSubobjectExport(actor + InteractionOffset, actor, JumpMines.DisarmInteraction, 0),
        ]);
        return Bunches.Exports(exports, [actor + MeshOffset, actor + InteractionOffset]);
    }

    /// <summary>A mine's interaction: usable while the mine stands there and nobody disarms it, and since when somebody does.</summary>
    /// <param name="mine">The mine.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch InteractionBunch(RaidMine mine, int channel)
    {
        ArgumentNullException.ThrowIfNull(mine);
        return DisarmingBunch(_replication, mine, Guid(mine.Index), channel);
    }

    // The interaction that disarms something with the components of a mine.
    internal static ChannelBunch DisarmingBunch(ReplicationContext replication, IPutDown thing, ulong actor, int channel)
    {
        ulong mesh = actor + MeshOffset;
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.AttachParent] = mesh,
            [PropertyNames.CurrentInteractionState] = (ulong)thing.Interaction,
        };
        if (thing is { Hold: { } hold, TakingBack: { } taking })
        {
            values[PropertyNames.InteractionServerHoldStartedTime] = taking.HoldStartsAt(hold.PressedAt);
        }

        return Bunches.Actor(channel, new StableSubobjectContent(actor + InteractionOffset,
            replication.Encode(JumpMines.InteractionClass, values, new Dictionary<ulong, string> { [mesh] = JumpMines.MeshClass })).Write);
    }

    /// <summary>Names who put a mine down, once the client has their character: they may always disarm it.</summary>
    /// <param name="mine">The mine.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OwnerBunch(RaidMine mine, int channel)
    {
        ArgumentNullException.ThrowIfNull(mine);
        return Bunches.Actor(channel, _replication.Encode(JumpMines.ActorClass, new Dictionary<string, object?> { [PropertyNames.Instigator] = (ulong)mine.Owner.Pawn },
            _state.Objects([mine.Owner.Pawn])));
    }

    /// <summary>Tells a client that a mine was set off.</summary>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch TargetFoundBunch(int channel) => Call(channel, JumpMines.TargetFound, []);

    /// <summary>A mine that jumped becomes a body that flies.</summary>
    /// <param name="mine">The mine.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch JumpBunch(RaidMine mine, int channel)
    {
        ArgumentNullException.ThrowIfNull(mine);
        return Bunches.Actor(channel, _replication.Encode(JumpMines.ActorClass, new Dictionary<string, object?>
        {
            [PropertyNames.ReplicatedMovement] = Movement(mine),
            [PropertyNames.MyRepCollisionProfile] = new NetworkName(JumpMines.FlyingCollisionProfile, 0),
            [PropertyNames.MyRepSimulatePhysics] = true,
        }));
    }

    /// <summary>The movement of a flying mine now.</summary>
    /// <param name="mine">The mine.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch MovementBunch(RaidMine mine, int channel)
    {
        ArgumentNullException.ThrowIfNull(mine);
        return Bunches.Actor(channel, _replication.Encode(JumpMines.ActorClass, new Dictionary<string, object?> { [PropertyNames.ReplicatedMovement] = Movement(mine) }));
    }

    /// <summary>Tells a client why a mine is destroyed, for it to show that.</summary>
    /// <param name="mine">The mine, which burst or was taken away.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch EndBunch(RaidMine mine, int channel)
    {
        ArgumentNullException.ThrowIfNull(mine);
        ulong reason = mine.Phase == MinePhase.Burst ? JumpMines.Burst : JumpMines.TakenAway;
        return Call(channel, JumpMines.Destroy, new Dictionary<string, object?> { [PropertyNames.DestructionTriggerType] = reason });
    }

    private static RepMovement Movement(RaidMine mine) =>
        new(mine.Location, mine.Rotation) { LinearVelocity = mine.Velocity, RepPhysics = mine.Phase is MinePhase.Flying or MinePhase.Burst };

    private ChannelBunch Call(int channel, string function, Dictionary<string, object?> values) =>
        Bunches.Actor(channel, _replication.Calls().Call(JumpMines.ActorClass, function, values, RpcDirection.Multicast));
}
