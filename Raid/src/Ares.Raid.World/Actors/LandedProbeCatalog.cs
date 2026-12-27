using Ares.Raid.World.Loot;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>An ARC Probe that landed, or is about to, as one player sees it.</summary>
/// <param name="Wreck">Its hatch and what can be searched on it.</param>
/// <param name="State">What it is doing.</param>
public readonly record struct LandedProbeView(HuskView Wreck, LandedProbeState State);

/// <summary>The way of a probe down, and up again.</summary>
/// <param name="DescendsAt">Server world time it began to come down.</param>
/// <param name="LiftsOffAt">Server world time it took off, or null while it has not.</param>
public readonly record struct LandedProbeMotion(double DescendsAt, double? LiftsOffAt);

/// <summary>
/// The ARC Probes that land during a raid as clients get them. A probe is spawned with what it is doing, then its components are
/// named and get their state, as those of a crashed one. A second actor moves it: each client works out from the start of the
/// landing, or of the lift-off, where on its way the probe is.
/// </summary>
public sealed class LandedProbeCatalog : ISpawnedActors<LandedProbeView>, ISpawnedActors<LandedProbeMotion>, IWreckNames
{
    // Static ids of the exports, between those of the carried objects and of the generators, and dynamic ids of the probes, between
    // those of the arriving ARCs' trails and of the fire patches. The components of a probe and the actor that moves it take the
    // ids after its own.
    private const ulong FirstExportGuid = 0x3DE801;
    private const ulong FirstGuid = 0x38800000;
    private const ulong GuidStride = 32;
    private const ulong MotionOffset = 24;

    // How far above its place a probe on its way down is spawned, in centimetres: out of sight until a client moves it.
    private const double ApproachHeight = 200000;

    // What the game has for a time that has not come yet.
    private const float NotYet = -1;

    private readonly ReplicationContext _replication;
    private readonly LandedProbes _probes;
    private readonly SpawnedWreckParts _parts;
    private readonly ObjectExports _exports;
    private readonly ulong[] _archetypes;
    private readonly ulong _motion;
    private readonly Dictionary<string, ulong> _animations;

    /// <summary>The probes of a raid.</summary>
    /// <param name="replication">Replication context (knows the interaction, loot-state and probe-state enums).</param>
    /// <param name="probes">The probes.</param>
    public LandedProbeCatalog(ReplicationContext replication, LandedProbes probes)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _probes = probes ?? throw new ArgumentNullException(nameof(probes));
        _parts = new SpawnedWreckParts(replication, probes.States, FirstGuid, GuidStride);
        NamedExports exports = new(FirstExportGuid);
        _archetypes = [.. probes.Models.Select(model => exports.AddClassDefault(model.Class))];
        _motion = exports.Add(LandedProbeClasses.Descent.Archetype);
        _animations = WreckContents.Export(probes.Models, exports);
        _exports = exports.Build();
    }

    /// <inheritdoc />
    public ulong Interaction(HuskTarget target) => _parts.Interaction(target);

    /// <inheritdoc />
    public HuskTarget? Find(ulong interaction) => _parts.Find(interaction);

    /// <inheritdoc />
    public ulong Animation(string? container) => container is null ? 0 : _animations.GetValueOrDefault(container);

    /// <inheritdoc />
    IReadOnlyList<ChannelBunch> ISpawnedActors<LandedProbeView>.ExportBunches() => [.. _archetypes.Concat(_animations.Values).Select(guid => Bunches.Exports(_exports, [guid]))];

    /// <inheritdoc />
    IReadOnlyList<ChannelBunch> ISpawnedActors<LandedProbeMotion>.ExportBunches() => [Bunches.Exports(_exports, [_motion])];

    /// <inheritdoc />
    public ChannelBunch OpenBunch(int actor, int channel, int sequence, LandedProbeView state)
    {
        DynamicLootPlacement place = _probes.Landing(actor).Place;
        ActorContentBlock content = _replication.Encode(LandedProbeClasses.ProbeClass, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.OperatingState] = (ulong)state.State,
        });
        Vector3D location = state.State == LandedProbeState.Landing ? place.Location with { Z = place.Location.Z + ApproachHeight } : place.Location;
        return new SpawnedWorldActor(channel, _parts.Guid(actor), _archetypes[_probes.States.Design(actor).Model], [], [content]) { Location = location, Rotation = place.Rotation }.Open(sequence);
    }

    /// <inheritdoc />
    /// <remarks>The client must have the probe.</remarks>
    public ChannelBunch OpenBunch(int actor, int channel, int sequence, LandedProbeMotion state)
    {
        DynamicLootPlacement place = _probes.Landing(actor).Place;
        return new SpawnedWorldActor(channel, _parts.Guid(actor) + MotionOffset, _motion, [], [Motion(actor, state, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
        })])
        {
            Location = place.Location,
            Rotation = place.Rotation,
        }.Open(sequence);
    }

    /// <inheritdoc />
    ChannelBunch ISpawnedActors<LandedProbeView>.ComponentExportBunch(int actor) => _parts.ExportBunch(actor);

    /// <inheritdoc />
    ChannelBunch ISpawnedActors<LandedProbeView>.ComponentBunch(int actor, int channel, LandedProbeView state)
    {
        List<StableSubobjectContent> components = _parts.Changed(actor, null, state.Wreck);
        return Bunches.Actor(channel, writer => components.ForEach(component => component.Write(writer)));
    }

    /// <inheritdoc />
    public ChannelBunch? UpdateBunch(int actor, int channel, LandedProbeView shown, LandedProbeView state)
    {
        ActorContentBlock? probe = shown.State == state.State
            ? null
            : _replication.Encode(LandedProbeClasses.ProbeClass, new Dictionary<string, object?> { [PropertyNames.OperatingState] = (ulong)state.State });
        List<StableSubobjectContent> components = _parts.Changed(actor, shown.Wreck, state.Wreck);
        return probe is null && components.Count == 0 ? null : Bunches.Actor(channel, writer =>
        {
            probe?.Write(writer);
            components.ForEach(component => component.Write(writer));
        });
    }

    /// <inheritdoc />
    public ChannelBunch UpdateBunch(int actor, int channel, LandedProbeMotion shown, LandedProbeMotion state)
    {
        ActorContentBlock content = Motion(actor, state, []);
        return Bunches.Actor(channel, content.Write);
    }

    private ActorContentBlock Motion(int probe, LandedProbeMotion motion, Dictionary<string, object?> values)
    {
        ulong guid = _parts.Guid(probe);
        values[$"{PropertyNames.OrchestrationInfo}.{PropertyNames.ActorOrchestratedAround}"] = guid;
        values[$"{PropertyNames.OrchestrationInfo}.{PropertyNames.LandingStartTimestamp}"] = (float)motion.DescendsAt;
        values[$"{PropertyNames.OrchestrationInfo}.{PropertyNames.SpawnRotation}"] = _probes.Landing(probe).Place.Rotation;
        values[$"{PropertyNames.OrchestrationInfo}.{PropertyNames.LiftoffStartTimestamp}"] = (float?)motion.LiftsOffAt ?? NotYet;
        return _replication.Encode(LandedProbeClasses.DescentClass, values, new Dictionary<ulong, string> { [guid] = LandedProbeClasses.ProbeClass });
    }
}
