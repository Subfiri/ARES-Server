using Ares.Raid.World.Replication;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Enemies.Abilities.Hazards;

/// <summary>
/// What clients are sent about what ARCs throw that does harm later (<see cref="WorldArcHazard"/>). Pods and seekers are
/// bodies clients move by their physics; a mine lies still and has a component that says how much it feels; a seeker carries
/// the points of its trail, along which clients run the lightning by themselves from when it is lit.
/// </summary>
internal static class ArcHazardBunches
{
    /// <summary>Opens the channel of something: spawns it where it is.</summary>
    /// <param name="raid">The raid.</param>
    /// <param name="hazard">It.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="named">Whether the client has the ARC that threw it, so that it can be named.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch OpenBunch(RaidWorld raid, WorldArcHazard hazard, int channel, int sequence, bool named)
    {
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.ReplicatedMovement] = Movement(hazard),
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.MyRepCollisionEnabled] = ArcGrenades.CollisionEnabled,
        };
        if (hazard.Flies)
        {
            values[PropertyNames.MyRepCollisionProfile] = new NetworkName(ArcGrenades.CollisionProfile, 0);
            values[PropertyNames.MyRepSimulatePhysics] = true;
        }

        if (named)
        {
            values[PropertyNames.Instigator] = hazard.Arc.Guid;
        }

        if (hazard is ArcSeekerItem seeker)
        {
            AddTrail(raid, seeker, values);
        }

        ActorContentBlock actor = raid.State.Replication.Encode(hazard.ActorClass, values, new Dictionary<ulong, string> { [hazard.Arc.Guid] = Arcs.ActorClass });
        ActorSpawn spawn = new(hazard.Guid, raid.ArcProjectiles.Default(hazard.ActorPath), 0, hazard.Location, hazard.Rotation) { Velocity = hazard.Velocity == default ? null : hazard.Velocity };
        return new ActorInitialization(spawn, null, [actor]).ToBunch(channel, sequence, []);
    }

    /// <summary>Names a mine's component.</summary>
    /// <param name="mine">The mine.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch ComponentBunch(ArcMineItem mine) =>
        Bunches.Exports(new ObjectExports([new DynamicActorExport(mine.Guid), new StableSubobjectExport(mine.Component, mine.Guid, ArcWorldHazards.MineSensor, 0)]), [mine.Component]);

    /// <summary>How much a mine feels.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="mine">The mine.</param>
    /// <param name="state">How much.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch StateBunch(ReplicationContext replication, ArcMineItem mine, ArcMineState state, int channel) =>
        Bunches.Actor(channel, new StableSubobjectContent(mine.Component,
            replication.Encode(ArcWorldHazards.MineSensorClass, new Dictionary<string, object?> { [PropertyNames.MotionDetectionState] = (ulong)state })).Write);

    /// <summary>Where something is now, and the trail of a seeker.</summary>
    /// <param name="raid">The raid.</param>
    /// <param name="hazard">It.</param>
    /// <param name="trail">Whether the trail is sent too.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch MovementBunch(RaidWorld raid, WorldArcHazard hazard, bool trail, int channel)
    {
        Dictionary<string, object?> values = new() { [PropertyNames.ReplicatedMovement] = Movement(hazard) };
        if (trail && hazard is ArcSeekerItem seeker)
        {
            AddTrail(raid, seeker, values);
        }

        return Bunches.Actor(channel, raid.State.Replication.Encode(hazard.ActorClass, values));
    }

    /// <summary>Tells a client what ended something, for it to show that.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="hazard">It.</param>
    /// <param name="reason">What ended it.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch EndBunch(ReplicationContext replication, WorldArcHazard hazard, ulong reason, int channel) =>
        Bunches.Actor(channel, replication.Calls().Call(hazard.ActorClass, ArcGrenades.Destroy, new Dictionary<string, object?> { [PropertyNames.DestructionTriggerType] = reason }, RpcDirection.Multicast));

    private static void AddTrail(RaidWorld raid, ArcSeekerItem seeker, Dictionary<string, object?> values)
    {
        values[ArcWorldHazards.TrailPoints] = seeker.Trail.Select(static point => (object?)point).ToArray();
        values[ArcWorldHazards.IgnitionTime] = seeker.IgnitedAt is { } lit ? raid.WorldSeconds(lit) : ArcWorldHazards.NotIgnited;
    }

    private static RepMovement Movement(WorldArcHazard hazard) => new(hazard.Location, hazard.Rotation) { LinearVelocity = hazard.Velocity, RepPhysics = hazard.Flies };
}
