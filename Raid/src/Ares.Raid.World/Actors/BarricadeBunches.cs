using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>What clients are sent about the barricades raiders put down (<see cref="WorldBarricades"/>).</summary>
public sealed class BarricadeBunches
{
    // Static ids of the classes' defaults: clear of GrenadeBunches (0x3E1801).
    private const ulong FirstExportGuid = 0x3E2001;

    // Dynamic ids, clear of MineBunches (0x3F000000) and LaunchedZiplines (0x372000).
    private const ulong FirstGuid = 0x41000000;
    private const ulong GuidStride = 8;
    private const ulong MeshOffset = 2;

    private readonly ReplicationContext _replication;
    private readonly WorldState _state;
    private readonly Dictionary<string, ulong> _archetypes = new(StringComparer.Ordinal);
    private readonly ObjectExports _exports;

    /// <summary>Names the classes of the barricades.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="state">The raid's actors: the characters that put barricades down.</param>
    /// <param name="barricades">The barricade definitions.</param>
    public BarricadeBunches(ReplicationContext replication, WorldState state, IEnumerable<BarricadeDefinition> barricades)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        ArgumentNullException.ThrowIfNull(barricades);
        List<StaticObjectExport> records = [];
        foreach (string path in barricades.Select(b => b.ActorClass).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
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

    /// <summary>The actor of a barricade.</summary>
    /// <param name="index">Index of the barricade.</param>
    /// <returns>Its dynamic id.</returns>
    public static ulong Guid(int index) => FirstGuid + (GuidStride * (ulong)index);

    /// <summary>The barricade a client names by its actor id.</summary>
    /// <param name="guid">Object id.</param>
    /// <returns>Index the barricade has if there is one; null for another object.</returns>
    public static int? IndexOf(ulong guid) =>
        guid >= FirstGuid && !NetGuid.IsStatic(guid) && (guid - FirstGuid) % GuidStride == 0 && (guid - FirstGuid) / GuidStride is <= int.MaxValue and var index
            ? (int)index
            : null;

    /// <summary>The class default of a barricade, which a client needs before the actor.</summary>
    /// <param name="barricade">The barricade.</param>
    /// <returns>Its static id.</returns>
    public ulong Archetype(RaidBarricade barricade)
    {
        ArgumentNullException.ThrowIfNull(barricade);
        return _archetypes[barricade.Barricade.ActorClass];
    }

    /// <summary>Exports class defaults by name; the client loads them.</summary>
    /// <param name="archetype">The class default (<see cref="Archetype"/>).</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ExportBunch(ulong archetype) => Bunches.Exports(_exports, [archetype]);

    /// <summary>Opens a barricade's channel: spawns it where it stands with collision enabled.</summary>
    /// <param name="barricade">The barricade.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="named">Whether the client has the character of who put it down.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OpenBunch(RaidBarricade barricade, int channel, int sequence, bool named)
    {
        ArgumentNullException.ThrowIfNull(barricade);
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.ReplicatedMovement] = new RepMovement(barricade.Location, barricade.Rotation),
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.MyRepCollisionEnabled] = JumpMines.CollisionEnabled,
        };
        if (named)
        {
            values[PropertyNames.Instigator] = (ulong)barricade.Owner.Pawn;
        }

        ActorContentBlock actor = _replication.Encode(JumpMines.ActorClass, values, named ? _state.Objects([barricade.Owner.Pawn]) : null);
        return new ActorInitialization(new ActorSpawn(Guid(barricade.Index), Archetype(barricade), 0, barricade.Location, barricade.Rotation), null, [actor])
            .ToBunch(channel, sequence, []);
    }

    /// <summary>Names a barricade's mesh component.</summary>
    /// <param name="index">Index of the barricade.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch ComponentExportBunch(int index)
    {
        ulong actor = Guid(index);
        ObjectExports exports = new([
            new DynamicActorExport(actor),
            new StableSubobjectExport(actor + MeshOffset, actor, JumpMines.Mesh, 0),
        ]);
        return Bunches.Exports(exports, [actor + MeshOffset]);
    }

    /// <summary>Names the owner's character on a barricade whose owner the client got later.</summary>
    /// <param name="barricade">The barricade.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OwnerBunch(RaidBarricade barricade, int channel)
    {
        ArgumentNullException.ThrowIfNull(barricade);
        return Bunches.Actor(channel, _replication.Encode(JumpMines.ActorClass, new Dictionary<string, object?> { [PropertyNames.Instigator] = (ulong)barricade.Owner.Pawn },
            _state.Objects([barricade.Owner.Pawn])).Write);
    }

    /// <summary>Tells a client why a barricade is destroyed.</summary>
    /// <param name="barricade">The barricade, which is gone.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch EndBunch(RaidBarricade barricade, int channel)
    {
        ArgumentNullException.ThrowIfNull(barricade);
        ulong reason = barricade.Phase == BarricadePhase.Broken ? JumpMines.Broken : JumpMines.TakenAway;
        return Bunches.Actor(channel, _replication.Calls().Call(
            JumpMines.ActorClass,
            JumpMines.Destroy,
            new Dictionary<string, object?> { [PropertyNames.DestructionTriggerType] = reason },
            RpcDirection.Multicast));
    }
}
