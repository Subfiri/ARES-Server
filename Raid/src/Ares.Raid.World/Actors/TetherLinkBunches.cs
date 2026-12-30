using Ares.Raid.World.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>
/// Builds replication bunches for <c>ATetherSystem.Tethers</c> (<see cref="ActorClass"/>) so clients
/// render, update, and tear down the <c>NS_RopeFromPoints</c> Niagara tether rope for active tether grenades.
/// </summary>
public sealed class TetherLinkBunches
{
    /// <summary>Replication class of the raid's global tether system actor.</summary>
    public const string ActorClass = "/Script/Angelscript.TetherSystem";

    /// <summary>Replicated property name of the <c>Tethers</c> array on <c>ATetherSystem</c>.</summary>
    public const string TethersProperty = "Tethers";

    /// <summary>Asset package path of the tether Niagara rope visual system.</summary>
    public const string VisualSystemPackage = "/Game/Pioneer/Effects/Prototype/NS_RopeFromPoints";

    /// <summary>Asset object name of the tether Niagara rope visual system.</summary>
    public const string VisualSystemName = "NS_RopeFromPoints";

    /// <summary>Asset package path of the tether sound set.</summary>
    public const string SoundsPackage = "/Game/Pioneer/Audio/Gadgets/Tether/TetherSounds";

    /// <summary>Asset object name of the tether sound set.</summary>
    public const string SoundsName = "TetherSounds";

    // Dedicated odd static export ids for tether assets (separate from GrenadeBunches 0x3E1801+ and PlacedZiplineBunches 0x3E2801+).
    private const ulong FirstExportGuid = 0x3E4801;
    private const ulong VisualSystemPackageId = FirstExportGuid;
    private const ulong VisualSystemId = FirstExportGuid + 2;
    private const ulong SoundsPackageId = FirstExportGuid + 4;
    private const ulong SoundsId = FirstExportGuid + 6;

    private readonly ReplicationContext _replication;
    private readonly ObjectExports _exports;

    /// <summary>Creates a bunch encoder for <c>ATetherSystem.Tethers</c>.</summary>
    /// <param name="replication">Replication context.</param>
    public TetherLinkBunches(ReplicationContext replication)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _exports = new ObjectExports(
        [
            new StaticObjectExport(VisualSystemPackageId, 0, VisualSystemPackage, 0, false),
            new StaticObjectExport(VisualSystemId, VisualSystemPackageId, VisualSystemName, 0, false),
            new StaticObjectExport(SoundsPackageId, 0, SoundsPackage, 0, false),
            new StaticObjectExport(SoundsId, SoundsPackageId, SoundsName, 0, false),
        ]);
    }

    /// <summary>Static export id of <c>NS_RopeFromPoints</c>.</summary>
    public static ulong VisualSystemObjectGuid => VisualSystemId;

    /// <summary>Static export id of <c>TetherSounds</c>.</summary>
    public static ulong SoundsObjectGuid => SoundsId;

    /// <summary>Exports the <c>NS_RopeFromPoints</c> Niagara system and <c>TetherSounds</c> assets to a client.</summary>
    /// <returns>The export bunch.</returns>
    public ChannelBunch ExportBunch() => Bunches.Exports(_exports, [VisualSystemId, SoundsId]);

    /// <summary>
    /// Encodes the full <c>ATetherSystem.Tethers</c> array delta for <paramref name="tethers"/>.
    /// Sending an empty list removes all active tether ropes on the client.
    /// </summary>
    /// <param name="channel">The <c>TetherSystem</c> global actor channel.</param>
    /// <param name="tethers">Active tethers to replicate.</param>
    /// <returns>The actor property bunch.</returns>
    public ChannelBunch TethersBunch(int channel, IReadOnlyList<ActiveTether> tethers)
    {
        ArgumentNullException.ThrowIfNull(tethers);

        object?[] elements = new object?[tethers.Count];
        for (int i = 0; i < tethers.Count; i++)
        {
            ActiveTether tether = tethers[i];
            elements[i] = new SparseElement(new Dictionary<string, object?>
            {
                ["LinkID"] = tether.LinkId,
                ["EndALocation"] = tether.Anchor,
                ["EndBLocation"] = tether.EndLocation,
                ["bEndAHasComponent"] = false,
                ["bEndBHasComponent"] = false,
                ["RestLength"] = tether.RestLength,
                ["BreakLength"] = tether.BreakLength,
                ["Springiness"] = tether.Springiness,
            });
        }

        return Bunches.Actor(channel, _replication.Encode(
            ActorClass,
            new Dictionary<string, object?> { [TethersProperty] = elements }));
    }
}
