using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// What clients are sent about the ziplines raiders put up (<see cref="WorldPlacedZiplines"/>): the anchor next to the raider, the
/// one at the far end, and the line, which is attached to the first and names the component of the second at which it ends. The
/// client draws the cable between the two.
/// </summary>
public sealed class PlacedZiplineBunches
{
    // Static ids of the classes' defaults: clear of those of the barricades.
    private const ulong FirstExportGuid = 0x3E2801;

    // Dynamic ids, clear of every other family's. Each zipline takes the ids of its actors and of their components.
    private const ulong FirstGuid = 0x42000000;
    private const ulong GuidStride = 16;
    private const ulong EndOffset = 2;
    private const ulong EndPointOffset = 4;
    private const ulong LineOffset = 6;
    private const ulong InteractionOffset = 8;
    private const ulong SceneRootOffset = 10;
    private const ulong PromptOffset = 12;

    private readonly ReplicationContext _replication;
    private readonly WorldPlacedZiplines _ziplines;
    private readonly Dictionary<string, ulong> _classes = new(StringComparer.Ordinal);
    private readonly ObjectExports _exports;

    /// <summary>Names the classes of the game's ziplines that raiders put up.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="ziplines">The raid's ziplines that raiders put up.</param>
    /// <param name="definitions">The game's.</param>
    public PlacedZiplineBunches(ReplicationContext replication, WorldPlacedZiplines ziplines, IReadOnlyList<DeployableZiplineDefinition> definitions)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _ziplines = ziplines ?? throw new ArgumentNullException(nameof(ziplines));
        ArgumentNullException.ThrowIfNull(definitions);
        List<StaticObjectExport> records = [];
        foreach (string path in definitions.SelectMany(zipline => (string[])[zipline.Start.ActorClass, zipline.End.ActorClass, zipline.LineClass]).Distinct(StringComparer.Ordinal))
        {
            int dot = path.LastIndexOf('.');
            ulong package = FirstExportGuid + (2 * (ulong)records.Count);
            records.Add(new StaticObjectExport(package, 0, path[..dot], 0, false));
            _classes[path] = package + 2;
            records.Add(new StaticObjectExport(package + 2, package, $"Default__{path[(dot + 1)..]}", 0, false));
        }

        _exports = new ObjectExports(records);
        Starts = new Anchors(this, 0, zipline => zipline.Start.ActorClass, definitions);
        Ends = new Anchors(this, EndOffset, zipline => zipline.End.ActorClass, definitions);
        Lines = new Cables(this, definitions);
    }

    /// <summary>The anchors next to the raiders who put them up.</summary>
    internal ISpawnedActors<DeployPlacement> Starts { get; }

    /// <summary>The anchors at the far ends.</summary>
    internal ISpawnedActors<DeployPlacement> Ends { get; }

    /// <summary>The lines between them. A client needs both anchors before it can get one.</summary>
    internal ISpawnedActors<ZiplineSpan> Lines { get; }

    /// <summary>The near anchor of a zipline.</summary>
    /// <param name="index">Index of the zipline.</param>
    /// <returns>Its dynamic id.</returns>
    public static ulong Start(int index) => FirstGuid + (GuidStride * (ulong)index);

    /// <summary>The far anchor of a zipline.</summary>
    /// <param name="index">Index of the zipline.</param>
    /// <returns>Its dynamic id.</returns>
    public static ulong End(int index) => Start(index) + EndOffset;

    /// <summary>The component of the far anchor at which the line ends.</summary>
    /// <param name="index">Index of the zipline.</param>
    /// <returns>Its dynamic id.</returns>
    public static ulong EndPoint(int index) => Start(index) + EndPointOffset;

    /// <summary>The line of a zipline.</summary>
    /// <param name="index">Index of the zipline.</param>
    /// <returns>Its dynamic id.</returns>
    public static ulong Line(int index) => Start(index) + LineOffset;

    /// <summary>The interaction that attaches a character to the line of a zipline.</summary>
    /// <param name="index">Index of the zipline.</param>
    /// <returns>Its dynamic id.</returns>
    public static ulong AttachInteraction(int index) => Start(index) + InteractionOffset;

    /// <summary>The zipline an attach interaction belongs to.</summary>
    /// <param name="interaction">Object id.</param>
    /// <returns>Index the zipline has if there is one; null for another object.</returns>
    public static int? IndexOf(ulong interaction)
    {
        const ulong First = FirstGuid + InteractionOffset;
        return interaction >= First && (interaction - First) % GuidStride == 0 && (interaction - First) / GuidStride is <= int.MaxValue and var index ? (int)index : null;
    }

    private IReadOnlyList<ChannelBunch> Export(IEnumerable<string> classes) => [Bunches.Exports(_exports, [.. classes.Distinct(StringComparer.Ordinal).Select(path => _classes[path])])];

    // The anchors of one end.
    private sealed class Anchors(PlacedZiplineBunches bunches, ulong offset, Func<DeployableZiplineDefinition, string> type, IReadOnlyList<DeployableZiplineDefinition> definitions)
        : ISpawnedActors<DeployPlacement>
    {
        public IReadOnlyList<ChannelBunch> ExportBunches() => bunches.Export(definitions.Select(type));

        public ChannelBunch OpenBunch(int actor, int channel, int sequence, DeployPlacement state)
        {
            ActorContentBlock content = bunches._replication.Encode(DeployableZiplines.AnchorClass, new Dictionary<string, object?>
            {
                [PropertyNames.Role] = (ulong)NetRole.Authority,
                [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            });
            ActorSpawn spawn = new(Start(actor) + offset, bunches._classes[type(bunches._ziplines.All[actor].Zipline)], 0, state.Location, state.Rotation);
            return new ActorInitialization(spawn, null, [content]).ToBunch(channel, sequence, []);
        }

        // The line names a component of the far anchor; nothing names one of the near anchor.
        public ChannelBunch? ComponentExportBunch(int actor) => offset != EndOffset ? null : Bunches.Exports(new ObjectExports([
            new DynamicActorExport(End(actor)),
            new StableSubobjectExport(EndPoint(actor), End(actor), DeployableZiplines.LinePoint, 0),
        ]), [EndPoint(actor)]);

        public ChannelBunch? UpdateBunch(int actor, int channel, DeployPlacement shown, DeployPlacement state) => null;
    }

    private sealed class Cables(PlacedZiplineBunches bunches, IReadOnlyList<DeployableZiplineDefinition> definitions) : ISpawnedActors<ZiplineSpan>
    {
        public IReadOnlyList<ChannelBunch> ExportBunches() => bunches.Export(definitions.Select(zipline => zipline.LineClass));

        public ChannelBunch OpenBunch(int actor, int channel, int sequence, ZiplineSpan state)
        {
            const string Attachment = PropertyNames.AttachmentReplication;
            RaidPlacedZipline zipline = bunches._ziplines.All[actor];
            ActorContentBlock content = bunches._replication.Encode(ZiplineClasses.LineReplicationClass, new Dictionary<string, object?>
            {
                [PropertyNames.Role] = (ulong)NetRole.Authority,
                [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,

                // The client applies the whole attachment, so it has to give the line the place and rotation it is spawned with.
                [$"{Attachment}.{PropertyNames.AttachParent}"] = Start(actor),
                [$"{Attachment}.{PropertyNames.LocationOffset}"] = zipline.Zipline.Start.LinePoint,
                [$"{Attachment}.{PropertyNames.RelativeScale3D}"] = Vector3D.One,
                [$"{Attachment}.{PropertyNames.RotationOffset}"] = ArcHoverMath.ToRotator(ArcHoverMath.Inverse(ArcHoverMath.FromRotator(state.Start.Rotation))),
                [PropertyNames.EndAttachmentComponent] = EndPoint(actor),
                [PropertyNames.EndAttachmentActor] = End(actor),
            }, new Dictionary<ulong, string> { [Start(actor)] = ClassPaths.Actor, [End(actor)] = ClassPaths.Actor, [EndPoint(actor)] = ClassPaths.SceneComponent });
            return new ActorInitialization(new ActorSpawn(Line(actor), bunches._classes[zipline.Zipline.LineClass], 0, zipline.Start), null, [content])
                .ToBunch(channel, sequence, []);
        }

        public ChannelBunch ComponentExportBunch(int actor)
        {
            ObjectExports exports = new([
                new DynamicActorExport(Line(actor)),
                new StableSubobjectExport(AttachInteraction(actor), Line(actor), ZiplineClasses.AttachInteraction, 0),
                new StableSubobjectExport(Start(actor) + SceneRootOffset, Line(actor), ZiplineClasses.DefaultSceneRoot, 0),
                new StableSubobjectExport(Start(actor) + PromptOffset, Line(actor), ZiplineClasses.InteractionProxyObject, 0),
            ]);
            return Bunches.Exports(exports, [AttachInteraction(actor), Start(actor) + SceneRootOffset, Start(actor) + PromptOffset]);
        }

        public ChannelBunch ComponentBunch(int actor, int channel, ZiplineSpan state) => Bunches.Actor(channel, new StableSubobjectContent(AttachInteraction(actor),
            ZiplineCatalog.Interaction(bunches._replication, Start(actor) + SceneRootOffset, Start(actor) + PromptOffset, CurrentInteractionState.Idle)).Write);

        // A line stays as it is.
        public ChannelBunch? UpdateBunch(int actor, int channel, ZiplineSpan shown, ZiplineSpan state) => null;
    }
}
