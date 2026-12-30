using System.Collections.Frozen;
using Ares.Common.GameData;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The loot containers aboard the Frigate as clients get them. The ship's level places them: a container and its components are
/// named by their paths in it, and its channel opens with its state. Until then a client offers its search, which does nothing.
/// </summary>
public sealed class FrigateContainerCatalog : IPlacedDevices<HuskView>, IWreckNames
{
    private const ulong FirstExportGuid = 0x3E3801;

    private readonly ReplicationContext _replication;
    private readonly ObjectExports _exports;
    private readonly ObjectExports _animationExports;
    private readonly Dictionary<string, ulong> _animations;
    private readonly Placed[] _containers;
    private readonly FrozenDictionary<ulong, HuskTarget> _byInteraction;

    private FrigateContainerCatalog(ReplicationContext replication, MapPaths paths, ulong level, Husks containers)
    {
        _replication = replication;
        _containers =
        [
            .. containers.Placed.Select(placed =>
            {
                HuskModel model = containers.Models[placed.Model];
                BeaconContainer container = model.Containers[0].Container;
                ulong actor = paths.MapObject(level, placed.Actor);
                return new Placed(model, actor, paths.MapObject(actor, container.Interaction), paths.MapObject(actor, container.Container));
            }),
        ];
        _byInteraction = _containers.Index().ToFrozenDictionary(entry => entry.Item.Search, entry => new HuskTarget(entry.Index, 0));
        NamedExports exports = new(FirstExportGuid);
        _animations = WreckContents.Export(containers.Models, exports);
        _exports = paths.Exports();
        _animationExports = exports.Build();
    }

    /// <summary>The containers aboard the Frigate of a round.</summary>
    /// <param name="replication">Replication context (knows the interaction enum).</param>
    /// <param name="paths">Map path ids.</param>
    /// <param name="map">The map's data.</param>
    /// <param name="round">The round configuration.</param>
    /// <returns>The containers, or null in a round without a Frigate, and with game data that does not hold them.</returns>
    public static FrigateContainerCatalog? Of(ReplicationContext replication, MapPaths paths, MapData map, RoundConfiguration round)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(round);
        return round is { Frigate.Containers: { } containers } && RoundFrigate.LevelOf(round) is not null && !map.FrigatePoses.IsEmpty
            ? new FrigateContainerCatalog(replication, paths, RoundFrigate.LevelIn(paths, round, map.CellLevels), containers)
            : null;
    }

    /// <inheritdoc />
    public ulong Interaction(HuskTarget target) => _containers[target.Husk].Search;

    /// <inheritdoc />
    public HuskTarget? Find(ulong interaction) => _byInteraction.TryGetValue(interaction, out HuskTarget found) ? found : null;

    /// <inheritdoc />
    public ulong Animation(string? container) => container is null ? 0 : _animations.GetValueOrDefault(container);

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device) => ExportBunches(device, FrozenDictionary<string, string>.Empty);

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches(int device, IReadOnlyDictionary<string, string> levels)
    {
        Placed container = _containers[device];
        return
        [
            .. WreckContents.Animations(container.Model).Select(animation => Bunches.Exports(_animationExports, [_animations[animation]])),

            // One each: every name repeats the whole path, with the client's own long name of the level.
            Bunches.Exports(_exports, [container.Search], levels),
            Bunches.Exports(_exports, [container.Items], levels),
        ];
    }

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int device, int channel, int sequence, HuskView state)
    {
        Dictionary<string, object?> values = new() { [PropertyNames.Role] = (ulong)NetRole.Authority, [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy };
        if (OpenedAt(state) is { } opened)
        {
            values[PropertyNames.CurrentOpenTime] = opened;
        }

        return new StaticActorInitialization(new StaticActorReference(_containers[device].Actor), [_replication.Encode(FrigateContainerClasses.ReplicatedClass, values)])
        {
            Components = [.. Components(_containers[device], null, state)],
        }.ToBunch(channel, sequence);
    }

    /// <inheritdoc />
    public ChannelBunch UpdateBunch(int device, int channel, HuskView previous, HuskView state)
    {
        // The client opens the lid by this.
        ActorContentBlock? actor = OpenedAt(state) is { } opened && OpenedAt(previous) is null
            ? _replication.Encode(FrigateContainerClasses.ReplicatedClass, new Dictionary<string, object?> { [PropertyNames.CurrentOpenTime] = opened })
            : null;
        StaticSubobjectContent[] components = [.. Components(_containers[device], previous, state)];
        return Bunches.Actor(channel, writer =>
        {
            actor?.Write(writer);
            Array.ForEach(components, component => component.Write(writer));
        });
    }

    private static double? OpenedAt(HuskView view) => view.Shared.Containers[0].Shared.OpenedAt;

    // The components that differ from what a client shows, or all of them for a client that has none yet. Such a container has
    // nothing but what searches it and what is inside.
    private IEnumerable<StaticSubobjectContent> Components(Placed container, HuskView? shown, HuskView view) =>
        from entry in WreckContents.Of(_replication, container.Model, shown, view)
        where entry.Part is WreckPart.Search or WreckPart.Items
        select new StaticSubobjectContent(entry.Part == WreckPart.Search ? container.Search : container.Items, entry.Content);

    private sealed record Placed(HuskModel Model, ulong Actor, ulong Search, ulong Items);
}
