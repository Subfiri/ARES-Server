using Ares.Raid.World.Loot;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The wrecks that spawners put on the map as clients get them. Each is spawned from its class default, then its components are
/// named and get their state: the smoke of a Courier or a Probe is part of the class, and the client blows off the hatch once the
/// wreck is breached, or lifts the lid once someone searches it.
/// </summary>
public sealed class CrashedArcCatalog : ISpawnedActors<HuskView>, IWreckNames
{
    // Static ids of the exports, between those of the landed extractors and of the panels with an Emperor Beacon, and dynamic ids
    // of the wrecks, between those of the hatches and of the launched ziplines: room for 256, and no raid has 200. A wreck's
    // components take the ids after its own.
    private const ulong FirstExportGuid = 0x3BE801;
    private const ulong FirstGuid = 0x371000;
    private const ulong GuidStride = 16;

    private readonly ReplicationContext _replication;
    private readonly CrashedArcs _wrecks;
    private readonly SpawnedWreckParts _parts;
    private readonly ObjectExports _exports;
    private readonly ulong[] _archetypes;
    private readonly Dictionary<string, ulong> _animations;

    /// <summary>The crashed ARCs of a raid.</summary>
    /// <param name="replication">Replication context (knows the interaction and loot-state enums).</param>
    /// <param name="wrecks">The wrecks.</param>
    public CrashedArcCatalog(ReplicationContext replication, CrashedArcs wrecks)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _wrecks = wrecks ?? throw new ArgumentNullException(nameof(wrecks));
        _parts = new SpawnedWreckParts(replication, wrecks.States, FirstGuid, GuidStride);
        NamedExports exports = new(FirstExportGuid);
        _archetypes = [.. wrecks.Models.Select(model => exports.AddClassDefault(model.Class))];
        _animations = WreckContents.Export(wrecks.Models, exports);
        _exports = exports.Build();
    }

    /// <inheritdoc />
    public ulong Interaction(HuskTarget target) => _parts.Interaction(target);

    /// <inheritdoc />
    public HuskTarget? Find(ulong interaction) => _parts.Find(interaction);

    /// <inheritdoc />
    public ulong Animation(string? container) => container is null ? 0 : _animations.GetValueOrDefault(container);

    /// <inheritdoc />
    public IReadOnlyList<ChannelBunch> ExportBunches() => [.. _archetypes.Concat(_animations.Values).Select(guid => Bunches.Exports(_exports, [guid]))];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int actor, int channel, int sequence, HuskView state)
    {
        DynamicLootPlacement place = _wrecks.Place(actor);
        ActorContentBlock content = _replication.Encode(HuskClasses.HuskClass, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
        });
        return new SpawnedWorldActor(channel, _parts.Guid(actor), _archetypes[_wrecks.States.Design(actor).Model], [], [content]) { Location = place.Location, Rotation = place.Rotation }
            .Open(sequence);
    }

    /// <inheritdoc />
    public ChannelBunch ComponentExportBunch(int actor) => _parts.ExportBunch(actor);

    /// <inheritdoc />
    public ChannelBunch ComponentBunch(int actor, int channel, HuskView state)
    {
        List<StableSubobjectContent> components = _parts.Changed(actor, null, state);
        return Bunches.Actor(channel, writer => components.ForEach(component => component.Write(writer)));
    }

    /// <inheritdoc />
    public ChannelBunch? UpdateBunch(int actor, int channel, HuskView shown, HuskView state)
    {
        List<StableSubobjectContent> components = _parts.Changed(actor, shown, state);
        return components.Count == 0 ? null : Bunches.Actor(channel, writer => components.ForEach(component => component.Write(writer)));
    }
}
