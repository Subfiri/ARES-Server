using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// What clients are sent about the barricades raiders put up (<see cref="WorldBarricades"/>). A client knows the health of one
/// from an attribute set and the ability system that holds it. A barricade nothing hurt yet does without them.
/// </summary>
public sealed class BarricadeBunches : IPutDownBunches<RaidBarricade>
{
    // Static ids of the classes' defaults: clear of those of the throwables.
    private const ulong FirstExportGuid = 0x3E2001;

    // Dynamic ids, clear of every other family's. Each barricade takes its actor id and those of what is on it after it.
    private const ulong FirstGuid = 0x41000000;
    private const ulong GuidStride = 8;
    private const ulong AttributeSetOffset = 2;
    private const ulong AbilitySystemOffset = 4;
    private const ulong InteractionOffset = 6;

    private readonly ReplicationContext _replication;
    private readonly WorldState _state;
    private readonly Dictionary<string, ulong> _classes = new(StringComparer.Ordinal);
    private readonly ObjectExports _exports;

    /// <summary>Names the classes of the game's barricades.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="state">The raid's actors: the characters that put barricades up.</param>
    /// <param name="barricades">The game's barricades.</param>
    public BarricadeBunches(ReplicationContext replication, WorldState state, IEnumerable<BarricadeDefinition> barricades)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        ArgumentNullException.ThrowIfNull(barricades);
        List<StaticObjectExport> records = [];
        foreach (string path in barricades.Select(barricade => barricade.ActorClass).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            Export(path, "Default__");
        }

        Export(Barricades.AttributeSetClass, "");
        Export(Barricades.AbilitySystemClass, "");
        _exports = new ObjectExports(records);
        return;

        void Export(string path, string prefix)
        {
            int dot = path.LastIndexOf('.');
            ulong package = FirstExportGuid + (2 * (ulong)records.Count);
            records.Add(new StaticObjectExport(package, 0, path[..dot], 0, false));
            ulong named = package + 2;
            records.Add(new StaticObjectExport(named, package, prefix + path[(dot + 1)..], 0, false));
            _classes[path] = named;
        }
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

    /// <summary>The interaction that dismantles a barricade.</summary>
    /// <param name="index">Index of the barricade.</param>
    /// <returns>Its dynamic id.</returns>
    public static ulong FoldInteraction(int index) => Guid(index) + InteractionOffset;

    /// <summary>The barricade whose interaction a client names.</summary>
    /// <param name="guid">Object id.</param>
    /// <returns>Index the barricade has if there is one; null for another object.</returns>
    public static int? IndexOfInteraction(ulong guid) => guid > FirstGuid ? IndexOf(guid - InteractionOffset) : null;

    /// <summary>The class default of a barricade, which a client needs before the barricade.</summary>
    /// <param name="barricade">The barricade.</param>
    /// <returns>Its static id.</returns>
    public ulong Archetype(RaidBarricade barricade)
    {
        ArgumentNullException.ThrowIfNull(barricade);
        return _classes[barricade.Barricade.ActorClass];
    }

    /// <summary>Exports a barricade's class default and the classes that hold its health by name; the client loads them.</summary>
    /// <param name="archetype">The class default (<see cref="Archetype"/>).</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ExportBunch(ulong archetype) =>
        Bunches.Exports(_exports, [archetype, _classes[Barricades.AttributeSetClass], _classes[Barricades.AbilitySystemClass]]);

    /// <summary>Opens a barricade's channel: spawns it where it stands. The client unfolds it by itself.</summary>
    /// <param name="barricade">The barricade.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="named">Whether the client has the character of who put it up.</param>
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

        ActorContentBlock actor = _replication.Encode(Barricades.ActorClass, values, named ? _state.Objects([barricade.Owner.Pawn]) : null);
        return new ActorInitialization(new ActorSpawn(Guid(barricade.Index), Archetype(barricade), 0, barricade.Location, barricade.Rotation), null, [actor])
            .ToBunch(channel, sequence, []);
    }

    /// <summary>Names the interaction that dismantles a barricade, which the client made with it.</summary>
    /// <param name="barricade">The barricade.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ComponentBunch(RaidBarricade barricade)
    {
        ArgumentNullException.ThrowIfNull(barricade);
        ulong actor = Guid(barricade.Index);
        ObjectExports exports = new([new DynamicActorExport(actor), new StableSubobjectExport(FoldInteraction(barricade.Index), actor, Barricades.FoldInteraction, 0)]);
        return Bunches.Exports(exports, [FoldInteraction(barricade.Index)]);
    }

    /// <summary>
    /// The interaction that dismantles a barricade: whether it is usable, and since when somebody holds it. Once it is done the
    /// client is also told that the barricade goes without falling apart.
    /// </summary>
    /// <param name="barricade">The barricade, which can be dismantled.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch InteractionBunch(RaidBarricade barricade, int channel)
    {
        ArgumentNullException.ThrowIfNull(barricade);
        Dictionary<string, object?> values = new() { [PropertyNames.CurrentInteractionState] = (ulong)barricade.Interaction };
        if (barricade is { Interaction: CurrentInteractionState.Ongoing, Hold: { } hold, Barricade.Fold: { } fold })
        {
            values[PropertyNames.InteractionServerHoldStartedTime] = fold.Interaction.HoldStartsAt(hold.PressedAt);
        }

        StableSubobjectContent interaction = new(FoldInteraction(barricade.Index), _replication.Encode(Barricades.InteractionClass, values));
        ActorContentBlock? quiet = barricade.Folding is null ? null
            : _replication.Encode(Barricades.ActorClass, new Dictionary<string, object?> { [PropertyNames.DontSpawnDestroyedVfx] = true });
        return Bunches.Actor(channel, writer =>
        {
            quiet?.Write(writer);
            interaction.Write(writer);
        });
    }

    /// <summary>Names the owner's character on a barricade whose owner the client got later.</summary>
    /// <param name="barricade">The barricade.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OwnerBunch(RaidBarricade barricade, int channel)
    {
        ArgumentNullException.ThrowIfNull(barricade);
        return Bunches.Actor(channel, _replication.Encode(Barricades.ActorClass, new Dictionary<string, object?> { [PropertyNames.Instigator] = (ulong)barricade.Owner.Pawn },
            _state.Objects([barricade.Owner.Pawn])).Write);
    }

    /// <summary>
    /// Gives a barricade its full health on the client, so that the next change (<see cref="HealthBunch"/>) is a loss: the client
    /// shows damage by what changes.
    /// </summary>
    /// <param name="barricade">The barricade.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch FullHealthBunch(RaidBarricade barricade, int channel)
    {
        ArgumentNullException.ThrowIfNull(barricade);
        ulong actor = Guid(barricade.Index);
        ulong attributes = actor + AttributeSetOffset;
        DynamicSubobjectContent set = new(attributes, _classes[Barricades.AttributeSetClass],
            Attributes(barricade.Barricade.Health, PropertyNames.MaxHealth, PropertyNames.Health), null);
        DynamicSubobjectContent system = new(actor + AbilitySystemOffset, _classes[Barricades.AbilitySystemClass], _replication.Encode(Barricades.AbilitySystemClass, new Dictionary<string, object?>
        {
            [PropertyNames.OwnerActor] = actor,
            [PropertyNames.AvatarActor] = actor,
            [PropertyNames.SpawnedAttributes] = (object?[])[attributes],
        }, new Dictionary<ulong, string> { [actor] = Barricades.ActorClass, [attributes] = Barricades.AttributeSetClass }), null);
        return Bunches.Actor(channel, writer =>
        {
            set.Write(writer);
            system.Write(writer);
        });
    }

    /// <summary>Tells a client what health a barricade has left.</summary>
    /// <param name="barricade">The barricade, of which the client has the full health (<see cref="FullHealthBunch"/>).</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch HealthBunch(RaidBarricade barricade, int channel)
    {
        ArgumentNullException.ThrowIfNull(barricade);
        return Bunches.Actor(channel, new StableSubobjectContent(Guid(barricade.Index) + AttributeSetOffset, Attributes(barricade.Health, PropertyNames.Health)).Write);
    }

    /// <summary>Tells a client why a barricade is destroyed.</summary>
    /// <param name="barricade">The barricade, which is gone.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch EndBunch(RaidBarricade barricade, int channel)
    {
        ArgumentNullException.ThrowIfNull(barricade);
        return Bunches.Actor(channel, _replication.Calls().Call(
            Barricades.ActorClass,
            JumpMines.Destroy,
            new Dictionary<string, object?> { [PropertyNames.DestructionTriggerType] = barricade.Phase == BarricadePhase.Removed ? JumpMines.TakenAway : JumpMines.Burst },
            RpcDirection.Multicast));
    }

    private ActorContentBlock Attributes(double value, params string[] names) => _replication.Encode(Barricades.AttributeSetClass,
        names.SelectMany(name => (string[])[$"{name}.{PropertyNames.BaseValue}", $"{name}.{PropertyNames.CurrentValue}"]).ToDictionary(path => path, object? (_) => (float)value));
}
