using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>The components of wrecks that a raid spawns, as clients get them: their ids follow that of their wreck.</summary>
/// <param name="replication">Replication context (knows the interaction and loot-state enums).</param>
/// <param name="wrecks">The wrecks.</param>
/// <param name="firstGuid">Dynamic id of the first wreck.</param>
/// <param name="stride">Ids each wreck has for itself and its components.</param>
/// <param name="questComponents">Optional quest-only interactions on each wreck, as (guid offset, component name).</param>
internal sealed class SpawnedWreckParts(
    ReplicationContext replication,
    HuskStates wrecks,
    ulong firstGuid,
    ulong stride,
    Func<int, IReadOnlyList<(ulong Offset, string Component)>>? questComponents = null)
{
    private const ulong LootStateOffset = 2;
    private const ulong BreachOffset = 4;
    private const ulong FirstSearchOffset = 6;
    private const ulong SearchStride = 4;
    private const ulong ItemsOffset = 2;

    /// <summary>Id of a wreck.</summary>
    /// <param name="wreck">Wreck index.</param>
    /// <returns>The id.</returns>
    public ulong Guid(int wreck) => firstGuid + (stride * (ulong)wreck);

    /// <inheritdoc cref="IWreckNames.Interaction" />
    public ulong Interaction(HuskTarget target) => Guid(target.Husk) + (target.Container is { } container ? Search(container) : BreachOffset);

    /// <inheritdoc cref="IWreckNames.Find" />
    public HuskTarget? Find(ulong interaction)
    {
        if (interaction < firstGuid || (interaction - firstGuid) / stride >= (ulong)wrecks.Count)
        {
            return null;
        }

        int wreck = (int)((interaction - firstGuid) / stride);
        ulong offset = (interaction - firstGuid) % stride;
        if (offset == BreachOffset)
        {
            return new HuskTarget(wreck, null);
        }

        int container = offset >= FirstSearchOffset && (offset - FirstSearchOffset) % SearchStride == 0 ? (int)((offset - FirstSearchOffset) / SearchStride) : -1;
        return container >= 0 && container < wrecks.Model(wreck).Containers.Length ? new HuskTarget(wreck, container) : null;
    }

    /// <summary>Names the components of a wreck the client has spawned.</summary>
    /// <param name="wreck">Wreck index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ExportBunch(int wreck)
    {
        ulong guid = Guid(wreck);
        StableSubobjectExport[] components =
        [
            new(guid + LootStateOffset, guid, HarvesterClasses.LootState, 0),
            new(guid + BreachOffset, guid, HuskClasses.BreachInteraction, 0),
            .. wrecks.Model(wreck).Containers.Index().SelectMany(entry => (StableSubobjectExport[])
            [
                new StableSubobjectExport(guid + Search(entry.Index), guid, entry.Item.Container.Interaction, 0),
                new StableSubobjectExport(guid + Search(entry.Index) + ItemsOffset, guid, entry.Item.Container.Container, 0),
            ]),
            .. (questComponents?.Invoke(wreck) ?? []).Select(quest => new StableSubobjectExport(guid + quest.Offset, guid, quest.Component, 0)),
        ];
        return Bunches.Exports(new ObjectExports([new DynamicActorExport(guid), .. components]), [.. components.Select(component => component.Guid)]);
    }

    /// <summary>The components of a wreck that differ from what a client shows, or all of them for a client that has none yet.</summary>
    /// <param name="wreck">Wreck index.</param>
    /// <param name="shown">What the client shows, or null for nothing yet.</param>
    /// <param name="view">The wreck as the player sees it now.</param>
    /// <returns>The components.</returns>
    public List<StableSubobjectContent> Changed(int wreck, HuskView? shown, HuskView view) =>
    [
        .. WreckContents.Of(replication, wrecks.Model(wreck), shown, view).Select(entry => new StableSubobjectContent(Guid(wreck) + entry.Part switch
        {
            WreckPart.LootState => LootStateOffset,
            WreckPart.Breach => BreachOffset,
            WreckPart.Search => Search(entry.Container),
            WreckPart.Items => Search(entry.Container) + ItemsOffset,
            _ => throw new InvalidOperationException($"A wreck has no {entry.Part}"),
        }, entry.Content)),
        .. shown is null
            ? (questComponents?.Invoke(wreck) ?? []).Select(quest => new StableSubobjectContent(Guid(wreck) + quest.Offset,
                replication.Encode(ClassPaths.StandardInteractionComponent, new Dictionary<string, object?> { [PropertyNames.InteractionAccess] = (ulong)InteractionAccess.AllowedById })))
            : [],
    ];

    private static ulong Search(int container) => FirstSearchOffset + (SearchStride * (ulong)container);
}
