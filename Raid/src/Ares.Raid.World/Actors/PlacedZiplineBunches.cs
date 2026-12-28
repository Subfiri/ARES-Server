using Ares.Raid.World.Replication;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// Builds export, spawn, component-export, and interaction bunches for player-placed ziplines.
/// Uses a dedicated dynamic GUID range separate from map ziplines and launched ziplines.
/// </summary>
public sealed class PlacedZiplineBunches
{
    private const ulong FirstExportGuid = 0x3E2801;
    private const ulong FirstGuid = 0x42000000;
    private const ulong GuidStride = 8;
    private const ulong InteractionOffset = 2;
    private const ulong SceneRootOffset = 4;
    private const ulong PromptOffset = 6;

    private readonly ReplicationContext _replication;

    /// <summary>Creates a placed-zipline bunch builder.</summary>
    /// <param name="replication">Replication context.</param>
    public PlacedZiplineBunches(ReplicationContext replication)
    {
        ArgumentNullException.ThrowIfNull(replication);
        _replication = replication;
        ArchetypeGuid = FirstExportGuid + 2;
    }

    /// <summary>Exported archetype GUID shared by all player-placed zipline actors.</summary>
    public ulong ArchetypeGuid { get; }

    /// <summary>The dynamic actor GUID for a placed zipline index.</summary>
    /// <param name="index">Index in <see cref="WorldPlacedZiplines.All"/>.</param>
    /// <returns>The actor GUID.</returns>
    public static ulong Guid(int index) => FirstGuid + (GuidStride * (ulong)index);

    /// <summary>The attach interaction component GUID for a placed zipline index.</summary>
    /// <param name="index">Index in <see cref="WorldPlacedZiplines.All"/>.</param>
    /// <returns>The interaction component GUID.</returns>
    public static ulong AttachInteraction(int index) => Guid(index) + InteractionOffset;

    /// <summary>Maps an actor or attach-interaction GUID back to its placed zipline index.</summary>
    /// <param name="guid">The GUID named by a client.</param>
    /// <param name="interaction">True to match attach-interaction GUIDs; false to match actor GUIDs.</param>
    /// <returns>The placed zipline index, or null when the GUID does not belong to placed ziplines.</returns>
    public static int? IndexOf(ulong guid, bool interaction)
    {
        ulong first = interaction ? FirstGuid + InteractionOffset : FirstGuid;
        if (guid < first)
        {
            return null;
        }

        ulong offset = guid - first;
        if (offset % GuidStride != 0)
        {
            return null;
        }

        ulong index = offset / GuidStride;
        return index <= int.MaxValue ? (int)index : null;
    }

    /// <summary>Exports the placed zipline package and archetype GUIDs for a client.</summary>
    /// <returns>The export bunch.</returns>
    public ChannelBunch ExportBunch()
    {
        const string Package = ZiplineClasses.LauncherLinePackage;
        string name = Package[(Package.LastIndexOf('/') + 1)..];
        ObjectExports exports = new([
            new StaticObjectExport(FirstExportGuid, 0, Package, 0, false),
            new StaticObjectExport(ArchetypeGuid, FirstExportGuid, $"Default__{name}_C", 0, false),
        ]);
        return Bunches.Exports(exports, [ArchetypeGuid]);
    }

    /// <summary>Opens a channel and spawns a placed zipline actor at its start anchor.</summary>
    /// <param name="zipline">The placed zipline.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <returns>The spawn bunch.</returns>
    public ChannelBunch OpenBunch(RaidPlacedZipline zipline, int channel, int sequence)
    {
        ArgumentNullException.ThrowIfNull(zipline);
        ActorContentBlock content = _replication.Encode(ZiplineClasses.LineReplicationClass, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
        });
        ActorSpawn spawn = new(Guid(zipline.Index), ArchetypeGuid, 0, zipline.Start)
        {
            Rotation = zipline.Rotation,
        };
        return new ActorInitialization(spawn, null, [content]).ToBunch(channel, sequence, [ArchetypeGuid]);
    }

    /// <summary>Exports the placed zipline's actor and subobject GUIDs.</summary>
    /// <param name="index">Index in <see cref="WorldPlacedZiplines.All"/>.</param>
    /// <returns>The component export bunch.</returns>
    public static ChannelBunch ComponentExportBunch(int index)
    {
        ulong line = Guid(index);
        ObjectExports exports = new([
            new DynamicActorExport(line),
            new StableSubobjectExport(line + InteractionOffset, line, ZiplineClasses.AttachInteraction, 0),
            new StableSubobjectExport(line + SceneRootOffset, line, ZiplineClasses.DefaultSceneRoot, 0),
            new StableSubobjectExport(line + PromptOffset, line, ZiplineClasses.InteractionProxyObject, 0),
        ]);
        return Bunches.Exports(exports, [line + InteractionOffset, line + SceneRootOffset, line + PromptOffset]);
    }

    /// <summary>Replicates the placed zipline's attach interaction as idle.</summary>
    /// <param name="index">Index in <see cref="WorldPlacedZiplines.All"/>.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The interaction content bunch.</returns>
    public ChannelBunch InteractionBunch(int index, int channel)
    {
        ulong line = Guid(index);
        return Bunches.Actor(channel, new StableSubobjectContent(
            AttachInteraction(index),
            ZiplineCatalog.Interaction(_replication, line + SceneRootOffset, line + PromptOffset, CurrentInteractionState.Idle)).Write);
    }
}
