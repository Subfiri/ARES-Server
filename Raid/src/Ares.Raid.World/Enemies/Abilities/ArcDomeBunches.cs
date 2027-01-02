using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>The dome of an ARC (<see cref="ArcDome"/>) as clients see it: a component on the ARC's channel, named while that opens.</summary>
public static class ArcDomeBunches
{
    /// <summary>The component's name inside the ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The export record.</returns>
    public static StableSubobjectExport Export(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return new StableSubobjectExport(arc.Dome, arc.Guid, ArcDome.ComponentName, ArcDome.ExportChecksum);
    }

    /// <summary>What a client that sees the ARC for the first time is told of its dome.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="view">The dome.</param>
    /// <param name="seconds">For how long it is up each time.</param>
    /// <returns>The component's content.</returns>
    public static StableSubobjectContent Opening(ReplicationContext replication, WorldArc arc, ArcShieldView view, double seconds)
    {
        Dictionary<string, object?> values = Values(view, seconds);
        values[ArcDome.Replicates] = true;
        return Content(replication, arc, values);
    }

    /// <summary>Tells a client that the dome went up or down.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="channel">The ARC's channel.</param>
    /// <param name="view">The dome.</param>
    /// <param name="seconds">For how long it is up each time.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch ViewBunch(ReplicationContext replication, WorldArc arc, int channel, ArcShieldView view, double seconds)
    {
        StableSubobjectContent content = Content(replication, arc, Values(view, seconds));
        return Bunches.Actor(channel, content.Write);
    }

    /// <summary>The call that shows where the dome stopped a shot.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="place">Where, in world centimetres.</param>
    /// <returns>The component's content.</returns>
    public static StableSubobjectContent Deflection(ReplicationContext replication, WorldArc arc, Vector3D place)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(arc);
        return new StableSubobjectContent(arc.Dome, replication.Calls().Call(ArcDome.ComponentClass, ArcDome.Deflected, ArcDome.DeflectedAt(place), RpcDirection.Multicast));
    }

    private static Dictionary<string, object?> Values(ArcShieldView view, double seconds)
    {
        Dictionary<string, object?> values = new() { [ArcDome.IsUp] = view.Up, [ArcDome.Hits] = view.Hits };
        if (view.Up)
        {
            values[ArcDome.Duration] = seconds;
        }

        if (view.Broke is { } broke)
        {
            values[ArcDome.Broke] = broke;
        }

        return values;
    }

    private static StableSubobjectContent Content(ReplicationContext replication, WorldArc arc, Dictionary<string, object?> values)
    {
        ArgumentNullException.ThrowIfNull(replication);
        ArgumentNullException.ThrowIfNull(arc);
        return new StableSubobjectContent(arc.Dome, replication.Encode(ArcDome.ComponentClass, values));
    }
}
