using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The wrecks of ARCs as clients get them. The map places them: a wreck and its components are named by their map paths, and its
/// channel opens with its state. Until then a client offers both of its interactions, and neither does anything.
/// </summary>
public sealed class HuskCatalog : IPlacedDevices<HuskView>, IWreckNames
{
    private const ulong FirstExportGuid = 0x3BD001;

    private readonly ReplicationContext _replication;
    private readonly ObjectExports _exports;
    private readonly ObjectExports _animationExports;
    private readonly Dictionary<string, ulong> _animations;
    private readonly Placed[] _husks;
    private readonly Dictionary<ulong, HuskTarget> _byInteraction = [];

    private HuskCatalog(ReplicationContext replication, MapPaths paths, Husks husks)
    {
        _replication = replication;
        _husks =
        [
            .. husks.Placed.Select(husk =>
            {
                HuskModel model = husks.Models[husk.Model];
                ulong actor = paths.MapObject(paths.Level(husk.Cell), husk.Actor);
                return new Placed(model, husk.Cell, actor, paths.MapObject(actor, HuskClasses.BreachInteraction), paths.MapObject(actor, HarvesterClasses.LootState),
                    [.. model.Containers.Select(entry => (paths.MapObject(actor, entry.Container.Interaction), paths.MapObject(actor, entry.Container.Container)))]);
            }),
        ];
        foreach ((int index, Placed husk) in _husks.Index())
        {
            _byInteraction[husk.Breach] = new HuskTarget(index, null);
            foreach ((int container, (ulong search, _)) in husk.Containers.Index())
            {
                _byInteraction[search] = new HuskTarget(index, container);
            }
        }

        NamedExports exports = new(FirstExportGuid);
        _animations = WreckContents.Export(husks.Models, exports);
        _exports = paths.Exports();
        _animationExports = exports.Build();
    }

    /// <summary>The wrecks of a map.</summary>
    /// <param name="replication">Replication context (knows the interaction and loot-state enums).</param>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data.</param>
    /// <returns>The wrecks, or null on a map without any.</returns>
    public static HuskCatalog? Of(ReplicationContext replication, MapPaths paths, MapData map)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        return map.Husks is { } husks ? new HuskCatalog(replication, paths, husks) : null;
    }

    /// <summary>Package of the level a wreck is in.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <returns>The package.</returns>
    public string Cell(int husk) => _husks[husk].Cell;

    /// <inheritdoc />
    public ulong Interaction(HuskTarget target) => target.Container is { } container ? _husks[target.Husk].Containers[container].Search : _husks[target.Husk].Breach;

    /// <inheritdoc />
    public HuskTarget? Find(ulong interaction) => _byInteraction.TryGetValue(interaction, out HuskTarget found) ? found : null;

    /// <inheritdoc />
    public ulong Animation(string? container) => container is null ? 0 : _animations.GetValueOrDefault(container);

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device)
    {
        Placed husk = _husks[device];
        return
        [
            .. WreckContents.Animations(husk.Model).Distinct().Select(animation => Bunches.Exports(_animationExports, [_animations[animation]])),

            // One each, as for doors: every name repeats the whole path, and all of them do not fit in one packet.
            .. ((ulong[])[husk.Breach, husk.LootState, .. husk.Containers.SelectMany(container => (ulong[])[container.Search, container.Items])])
                .Select(component => Bunches.Exports(_exports, [component])),
        ];
    }

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int device, int channel, int sequence, HuskView state) =>
        new StaticActorInitialization(new StaticActorReference(_husks[device].Actor),
            [_replication.Encode(HuskClasses.HuskClass, new Dictionary<string, object?> { [PropertyNames.Role] = (ulong)NetRole.Authority, [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy })])
        {
            Components = [.. Components(_husks[device], null, state)],
        }.ToBunch(channel, sequence);

    /// <inheritdoc />
    public ChannelBunch UpdateBunch(int device, int channel, HuskView previous, HuskView state)
    {
        StaticSubobjectContent[] components = [.. Components(_husks[device], previous, state)];
        return Bunches.Actor(channel, writer => Array.ForEach(components, component => component.Write(writer)));
    }

    // The components of a wreck that differ from what a client shows, or all of them for a client that has none yet.
    private IEnumerable<StaticSubobjectContent> Components(Placed husk, HuskView? shown, HuskView view) =>
        WreckContents.Of(_replication, husk.Model, shown, view).Select(entry => new StaticSubobjectContent(entry.Part switch
        {
            WreckPart.LootState => husk.LootState,
            WreckPart.Breach => husk.Breach,
            WreckPart.Search => husk.Containers[entry.Container].Search,
            WreckPart.Items => husk.Containers[entry.Container].Items,
            _ => throw new InvalidOperationException($"A wreck has no {entry.Part}"),
        }, entry.Content));

    private sealed record Placed(HuskModel Model, string Cell, ulong Actor, ulong Breach, ulong LootState, ImmutableArray<(ulong Search, ulong Items)> Containers);
}
