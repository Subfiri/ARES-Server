using System.Collections.Frozen;
using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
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
    private const ulong FirstQuestOffset = 10;
    private const ulong QuestStride = 2;

    private readonly ReplicationContext _replication;
    private readonly CrashedArcs _wrecks;
    private readonly SpawnedWreckParts _parts;
    private readonly ObjectExports _exports;
    private readonly ulong[] _archetypes;
    private readonly Dictionary<string, ulong> _animations;
    private readonly (ulong Offset, string Component)[][] _questComponents;
    private readonly FrozenDictionary<ulong, (int Wreck, QuestUse Use)> _questUses;
    private readonly ILookup<long, QuestUse> _questUsesByTarget;

    /// <summary>The crashed ARCs of a raid.</summary>
    /// <param name="replication">Replication context (knows the interaction and loot-state enums).</param>
    /// <param name="wrecks">The wrecks.</param>
    /// <param name="targets">What the numbers in quest goals stand for, and the quest interactions of spawned classes.</param>
    public CrashedArcCatalog(ReplicationContext replication, CrashedArcs wrecks, QuestTargets targets)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _wrecks = wrecks ?? throw new ArgumentNullException(nameof(wrecks));
        ArgumentNullException.ThrowIfNull(targets);

        FrozenDictionary<string, long> targetIds = targets.ById.Values.ToFrozenDictionary(target => target.Name, target => target.AssetId, StringComparer.Ordinal);
        _questComponents = new (ulong Offset, string Component)[wrecks.States.Count][];
        Dictionary<ulong, (int Wreck, QuestUse Use)> questUses = [];
        for (int wreck = 0; wreck < wrecks.States.Count; wreck++)
        {
            HuskModel model = wrecks.States.Model(wreck);
            if (!targets.Classes.TryGetValue(model.Class, out ImmutableArray<QuestInteraction> interactions))
            {
                _questComponents[wreck] = [];
                continue;
            }

            QuestInteraction[] limited = [.. interactions.Where(use => use is { Limited: true, Interaction: not null })];
            (ulong Offset, string Component)[] components = new (ulong Offset, string Component)[limited.Length];
            Vector3D location = wrecks.States.Design(wreck).Breach?.Location ?? wrecks.Place(wreck).Location;
            ulong wreckGuid = FirstGuid + (GuidStride * (ulong)wreck);
            for (int i = 0; i < limited.Length; i++)
            {
                ulong offset = FirstQuestOffset + (QuestStride * (ulong)i);
                if (offset >= GuidStride)
                {
                    throw new InvalidOperationException($"Crashed ARC {model.Class} has too many quest interactions ({limited.Length}) for stride {GuidStride}.");
                }

                QuestInteraction placed = limited[i] with { Location = location };
                ImmutableArray<long> countsAs = [.. placed.Quests.Where(targetIds.ContainsKey).Select(name => targetIds[name])];
                ulong id = wreckGuid + offset;
                components[i] = (offset, placed.Component);
                questUses[id] = (wreck, new QuestUse(id, null, new QuestObject("", model.Class, [placed], location), placed, countsAs));
            }

            _questComponents[wreck] = components;
        }

        _questUses = questUses.ToFrozenDictionary();
        _questUsesByTarget = _questUses.Values.OrderBy(entry => entry.Use.Id)
            .SelectMany(entry => entry.Use.CountsAs, (entry, target) => (entry.Use, target))
            .ToLookup(entry => entry.target, entry => entry.Use);
        _parts = new SpawnedWreckParts(replication, wrecks.States, FirstGuid, GuidStride, wreck => _questComponents[wreck]);
        NamedExports exports = new(FirstExportGuid);
        _archetypes = [.. wrecks.Models.Select(model => exports.AddClassDefault(model.Class))];
        _animations = WreckContents.Export(wrecks.Models, exports);
        _exports = exports.Build();
    }

    /// <summary>The quest-only interactions on crashed ARCs that count for a goal.</summary>
    /// <param name="target">The goal's number for what the use counts as.</param>
    /// <returns>The interactions, by id.</returns>
    public IEnumerable<QuestUse> QuestUsesFor(long target) => _questUsesByTarget[target];

    /// <summary>Finds a quest-only interaction on a crashed ARC by its id.</summary>
    /// <param name="interaction">Its id.</param>
    /// <returns>The interaction, or null when no crashed ARC has it.</returns>
    public QuestUse? FindQuestUse(ulong interaction) => _questUses.TryGetValue(interaction, out (int Wreck, QuestUse Use) entry) ? entry.Use : null;

    /// <summary>The wreck index owning a quest-only interaction.</summary>
    /// <param name="interaction">Its id.</param>
    /// <returns>The wreck index, or null when no crashed ARC has it.</returns>
    public int? WreckOfQuestUse(ulong interaction) => _questUses.TryGetValue(interaction, out (int Wreck, QuestUse Use) entry) ? entry.Wreck : null;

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
