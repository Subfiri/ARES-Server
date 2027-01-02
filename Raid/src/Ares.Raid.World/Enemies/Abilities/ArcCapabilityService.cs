using Ares.Structs.Game.Enemies;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// An ARC's capability service (<see cref="CapabilityService"/>) as clients see it: named with the ARC's other components
/// while its channel opens (<see cref="WorldArcs.ComponentExportBunch"/>), so that no call has to wait for the name, then a
/// reliable bunch per moment of fire carrying its calls, one content block per call, in order.
/// </summary>
public static class ArcCapabilityService
{
    // The service takes the id between the actor and its first attribute set, which nothing else sends.
    private const ulong GuidOffset = 2;

    /// <summary>The service's id.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The id.</returns>
    public static ulong Guid(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return arc.Guid + GuidOffset;
    }

    /// <summary>The service's name inside the ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The export record.</returns>
    public static StableSubobjectExport Export(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return new StableSubobjectExport(Guid(arc), arc.Guid, CapabilityService.ComponentName, CapabilityService.ExportChecksum);
    }

    /// <summary>A call on the service.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="message">The capability message (an event, states, an activation or a target location).</param>
    /// <returns>The service's content.</returns>
    public static StableSubobjectContent CallContent(WorldArc arc, ArcFireMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return new StableSubobjectContent(Guid(arc), CapabilityService.Block(Call(message)));
    }

    /// <summary>Whether a message is a call on the capability service (the shots go as bullet effects instead).</summary>
    /// <param name="message">The message.</param>
    /// <returns>True for events, states, activations, target locations and what a barrage tells of its places.</returns>
    public static bool IsCall(ArcFireMessage message) =>
        message is ArcCapabilityEventMessage or ArcCapabilityStatesMessage or ArcActivationMessage or ArcCustomActivationMessage or ArcTargetLocationMessage
            or ArcEffectCentreMessage or ArcTargetEventMessage or ArcWarningsOverMessage;

    private static ActorFieldPayload Call(ArcFireMessage message) => message switch
    {
        ArcCapabilityEventMessage capabilityEvent => CapabilityService.Events([capabilityEvent.Event]),
        ArcCapabilityStatesMessage states => CapabilityService.States(states.States),
        ArcActivationMessage activation => CapabilityService.Activation(activation.Activation),
        ArcCustomActivationMessage activation => CapabilityService.CustomActivation(activation.CapabilityId),
        ArcTargetLocationMessage place => CapabilityService.TargetLocation(place.CapabilityId, place.Location),
        ArcEffectCentreMessage centre => CapabilityService.EffectCentre(centre.CapabilityId, centre.Location),
        ArcTargetEventMessage told => CapabilityService.TargetEvent(told.CapabilityId, told.Type, told.Target, told.Location),
        ArcWarningsOverMessage over => CapabilityService.WarningsOver(over.CapabilityId),
        _ => throw new ArgumentException("Not a capability service call", nameof(message)),
    };
}
