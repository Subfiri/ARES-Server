using System.Collections.Frozen;
using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>An interaction of a placed object whose use counts for quests.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Index">The object's index among those only players on a quest may use; null when everyone may use the interaction.</param>
/// <param name="Object">The object.</param>
/// <param name="Interaction">The interaction.</param>
/// <param name="CountsAs">The numbers goals have for what a use counts as.</param>
public sealed record QuestUse(ulong Id, int? Index, QuestObject Object, QuestInteraction Interaction, ImmutableArray<long> CountsAs);

/// <summary>
/// The objects a map places for quests as clients get them. A client offers their interactions to everyone until it hears that
/// only characters whose interactor lists them may use them (<see cref="InteractionAccess.AllowedById"/>). That is the same for
/// every player and never changes, so each object needs one short visit; who may use one after all is up to
/// <see cref="Players.SpecialAccess"/>.
/// </summary>
public sealed class QuestObjectCatalog
{
    private readonly ReplicationContext _replication;
    private readonly ObjectExports _exports;
    private readonly (ulong Actor, ImmutableArray<ulong> Interactions)[] _objects;
    private readonly FrozenDictionary<string, long> _targets;
    private readonly FrozenDictionary<ulong, QuestUse> _uses;
    private readonly ILookup<long, QuestUse> _byTarget;

    /// <summary>Names the objects.</summary>
    /// <param name="replication">Replication context (knows the access enum).</param>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data: its quest objects.</param>
    /// <param name="targets">What the numbers in goals stand for.</param>
    public QuestObjectCatalog(ReplicationContext replication, MapPaths paths, MapData map, QuestTargets targets)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(targets);
        _objects =
        [
            .. map.QuestObjects.Select(placed =>
            {
                ulong actor = paths.MapObject(paths.Level(placed.Cell), placed.Actor);
                return (actor, placed.Interactions.Select(interaction => paths.MapObject(actor, interaction.Component)).ToImmutableArray());
            }),
        ];
        Cells = [.. map.QuestObjects.Index().GroupBy(entry => entry.Item.Cell, entry => entry.Index, StringComparer.Ordinal).Select(cell => (cell.Key, cell.ToImmutableArray()))];
        _targets = targets.ById.Values.ToFrozenDictionary(target => target.Name, target => target.AssetId, StringComparer.Ordinal);
        Dictionary<(string Cell, string Actor), int> indices = map.QuestObjects.Index().ToDictionary(entry => (entry.Item.Cell, entry.Item.Actor), entry => entry.Index);
        _uses = map.QuestUses
            .SelectMany(placed => placed.Interactions, (placed, interaction) => new QuestUse(
                paths.MapObject(paths.MapObject(paths.Level(placed.Cell), placed.Actor), interaction.Component),
                interaction.Limited ? indices[(placed.Cell, placed.Actor)] : null, placed, interaction, Ids(interaction.Quests)))
            .ToFrozenDictionary(use => use.Id);
        _byTarget = _uses.Values.Where(use => use.Index is not null).OrderBy(use => use.Id)
            .SelectMany(use => use.CountsAs, (use, target) => (use, target)).ToLookup(entry => entry.target, entry => entry.use);
        _exports = paths.Exports();
    }

    /// <summary>Number of objects.</summary>
    public int Count => _objects.Length;

    /// <summary>The levels with quest objects, each with the indices of those in it.</summary>
    public ImmutableArray<(string Cell, ImmutableArray<int> Objects)> Cells { get; }

    /// <summary>The interactions of an object that only players on a quest may use.</summary>
    /// <param name="index">The object's index.</param>
    /// <returns>Their ids.</returns>
    public ImmutableArray<ulong> Interactions(int index) => _objects[index].Interactions;

    /// <summary>The interactions only players on a quest may use that count for a goal.</summary>
    /// <param name="target">The goal's number for what the use counts as.</param>
    /// <returns>The interactions, by id; none for a goal the map has no object for.</returns>
    public IEnumerable<QuestUse> For(long target) => _byTarget[target];

    /// <summary>An interaction whose use counts for a quest, also one that everyone may use.</summary>
    /// <param name="interaction">Its id.</param>
    /// <returns>The interaction, or null when the map says of none with that id that it counts.</returns>
    public QuestUse? Find(ulong interaction) => _uses.GetValueOrDefault(interaction);

    /// <summary>The numbers goals have for what a use counts as.</summary>
    /// <param name="interactions">Asset names of what it counts as.</param>
    /// <returns>The numbers; those the game data does not have are left out.</returns>
    public ImmutableArray<long> Ids(IEnumerable<string> interactions)
    {
        ArgumentNullException.ThrowIfNull(interactions);
        return [.. interactions.Where(_targets.ContainsKey).Select(name => _targets[name])];
    }

    /// <summary>Names an object's interactions, with the object and its level.</summary>
    /// <param name="index">The object's index.</param>
    /// <returns>A bunch for each: every name repeats the whole path, and those of an object with several do not fit in one packet.</returns>
    public IEnumerable<ChannelBunch> ExportBunches(int index) => _objects[index].Interactions.Select(interaction => Bunches.Exports(_exports, [interaction]));

    /// <summary>Opens an object's channel with who may use its interactions.</summary>
    /// <param name="index">The object's index.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OpenBunch(int index, int channel, int sequence)
    {
        // The objects are of many classes, whose own members the server says nothing of.
        ActorContentBlock actor = _replication.Encode(ClassPaths.Actor, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
        });
        return new StaticActorInitialization(new StaticActorReference(_objects[index].Actor), [actor])
        {
            Components =
            [
                .. _objects[index].Interactions.Select(interaction => new StaticSubobjectContent(interaction, _replication.Encode(ClassPaths.StandardInteractionComponent,
                    new Dictionary<string, object?> { [PropertyNames.InteractionAccess] = (ulong)InteractionAccess.AllowedById }))),
            ],
        }.ToBunch(channel, sequence);
    }
}
