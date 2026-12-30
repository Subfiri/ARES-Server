using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Players;

/// <summary>
/// The three actors that show clients a raid's Frigate (<see cref="RoundFrigate"/>): the round's own, which tells them when the
/// ship arrives and has them load its level on a map without it, the one that flies the ship down, and the ship.
/// </summary>
public sealed partial class WorldState
{
    /// <summary>The actor that brings the Frigate, with its channel; null in a round without it.</summary>
    public (int Channel, ulong Guid)? FrigateManager { get; private set; }

    /// <summary>The actor that flies the Frigate down, with its channel; null in a round without it.</summary>
    public (int Channel, ulong Guid)? FrigateDescent { get; private set; }

    /// <summary>The channel of the Frigate, an actor of its level; null in a round without it.</summary>
    public int? FrigateShipChannel { get; private set; }

    /// <summary>
    /// What <see cref="FrigateManager"/> tells a client first: where the ship will stay, the times of its arrival and, on a
    /// map that does not place the ship, the level to load right there. A client hides the ship until its arrival. One that
    /// joins after the landing has to learn of it here, or it would keep the ship's parts hidden.
    /// </summary>
    /// <param name="frigate">The Frigate; the raid has started.</param>
    /// <param name="landed">Whether the ship has come down.</param>
    /// <returns>The actor's content.</returns>
    public ActorContentBlock FrigateArrivalContent(RoundFrigate frigate, bool landed)
    {
        ArgumentNullException.ThrowIfNull(frigate);
        Rotator heading = new(0, frigate.Pose.Yaw, 0);
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.ServerFrigateEntryTime] = (float)Entry(frigate),
            [PropertyNames.ServerFrigateSpawnDuration] = (float)frigate.DescentSeconds,
            [$"{PropertyNames.EntryLandingTransform}.{PropertyNames.Rotation}"] = ArcHoverMath.FromRotator(heading),
            [$"{PropertyNames.EntryLandingTransform}.{PropertyNames.Translation}"] = frigate.Pose.Location,
            [$"{PropertyNames.EntryLandingTransform}.{PropertyNames.Scale3D}"] = new Vector3D(1, 1, 1),
            [PropertyNames.HasEntryLandingTransform] = true,
        };
        if (!frigate.Placed)
        {
            values[$"{PropertyNames.LevelStreamingData}.{PropertyNames.LevelStreamLocation}"] = frigate.Pose.Location;
            values[$"{PropertyNames.LevelStreamingData}.{PropertyNames.LevelStreamRotation}"] = heading;
            values[$"{PropertyNames.LevelStreamingData}.{PropertyNames.LevelName}"] = frigate.Level;
            values[$"{PropertyNames.LevelStreamingData}.{PropertyNames.AssetPath}"] = frigate.LevelFile;
        }

        if (frigate.Devices is { } devices)
        {
            // Both have all their entries from the start: a client that has the ship by then ignores what comes to be in them later.
            values[PropertyNames.FrigateActorStates] = States(devices);
            values[PropertyNames.FrigateDoorStates] = DoorStates(devices);
        }

        if (landed)
        {
            values[PropertyNames.HasFinishedEntryServer] = true;
        }

        return Replication.Encode(ClassPaths.FrigateRoundManager, values);
    }

    /// <summary>What <see cref="FrigateManager"/> tells the clients when the state of something aboard changes: the client shows the change by itself.</summary>
    /// <param name="devices">What is aboard.</param>
    /// <returns>The actor's content.</returns>
    public ActorContentBlock FrigateStatesContent(FrigateDeviceStates devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        return Replication.Encode(ClassPaths.FrigateRoundManager, new Dictionary<string, object?> { [PropertyNames.FrigateActorStates] = States(devices) });
    }

    /// <summary>What it tells them when the state of a door aboard changes.</summary>
    /// <param name="devices">What is aboard.</param>
    /// <returns>The actor's content.</returns>
    public ActorContentBlock FrigateDoorStatesContent(FrigateDeviceStates devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        return Replication.Encode(ClassPaths.FrigateRoundManager, new Dictionary<string, object?> { [PropertyNames.FrigateDoorStates] = DoorStates(devices) });
    }

    /// <summary>What <see cref="FrigateManager"/> tells the clients once the ship has come down.</summary>
    /// <returns>The actor's content.</returns>
    public ActorContentBlock FrigateLandedContent() =>
        Replication.Encode(ClassPaths.FrigateRoundManager, new Dictionary<string, object?> { [PropertyNames.HasFinishedEntryServer] = true });

    /// <summary>
    /// Opens the channel of the ship on a client that has its level, and tells it the place the ship stays over: the client
    /// puts the ship there once it has come down, wherever the ship was before.
    /// </summary>
    /// <param name="frigate">The Frigate.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch FrigateShipOpen(RoundFrigate frigate, int sequence)
    {
        ArgumentNullException.ThrowIfNull(frigate);
        int channel = FrigateShipChannel ?? throw new InvalidOperationException("The round brings no Frigate");
        ulong pose = _imports.FrigatePoses[frigate.Pose];
        ActorContentBlock content = Replication.Encode(ClassPaths.Frigate, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.CurrentPose] = pose,
        }, new Dictionary<ulong, string> { [pose] = ClassPaths.FrigatePose });
        return new StaticActorInitialization(new StaticActorReference(_imports.FrigateShip), [content]).ToBunch(channel, sequence);
    }

    /// <summary>
    /// <see cref="FrigateDescent"/> as it opens on a client that has the ship's level: it stands where the ship will stay,
    /// and each client works out from the times where on its way down the ship is.
    /// </summary>
    /// <param name="frigate">The Frigate; the raid has started.</param>
    /// <returns>The world actor.</returns>
    public SpawnedWorldActor FrigateDescentActor(RoundFrigate frigate)
    {
        ArgumentNullException.ThrowIfNull(frigate);
        (int channel, ulong guid) = FrigateDescent ?? throw new InvalidOperationException("The round brings no Frigate");
        double entry = Entry(frigate);
        Rotator heading = new(0, frigate.Pose.Yaw, 0);
        ActorContentBlock content = Replication.Encode(ClassPaths.MultiStageSpawnOrchestrator, new Dictionary<string, object?>
        {
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [$"{PropertyNames.OrchestrationInfo}.{PropertyNames.ActorOrchestratedAround}"] = _imports.FrigateShip,
            [$"{PropertyNames.OrchestrationInfo}.{PropertyNames.StartTime}"] = entry,
            [$"{PropertyNames.OrchestrationInfo}.{PropertyNames.CompleteTime}"] = entry + frigate.DescentSeconds,
            [$"{PropertyNames.OrchestrationInfo}.{PropertyNames.FinalSpawnRotation}"] = heading,
            [$"{PropertyNames.OrchestrationInfo}.{PropertyNames.IsSpawning}"] = true,
            [$"{PropertyNames.OrchestrationInfo}.{PropertyNames.OwnsActor}"] = true,
        }, new Dictionary<ulong, string> { [_imports.FrigateShip] = ClassPaths.Actor });
        return new SpawnedWorldActor(channel, guid, _imports.FrigateDescent, [_imports.FrigateShip], [content])
        {
            Location = frigate.Pose.Location,
            Rotation = heading,
        };
    }

    private static object?[] States(FrigateDeviceStates devices) => [.. devices.States.Select(object? (state) => (ulong)state)];

    private static object?[] DoorStates(FrigateDeviceStates devices) => [.. devices.DoorStates.Select(object? (state) => state)];

    private static double Entry(RoundFrigate frigate) => frigate.EntersAt ?? throw new InvalidOperationException("The raid has not started");
}
