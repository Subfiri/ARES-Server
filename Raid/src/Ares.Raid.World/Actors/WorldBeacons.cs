using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>An Emperor Beacon that calls a drop. Everything it does follows from when it was set down.</summary>
/// <param name="Index">Its index among those of the raid.</param>
/// <param name="Beacon">What the game says about it.</param>
/// <param name="Owner">User id of the raider who set it down.</param>
/// <param name="Place">Where it stands.</param>
/// <param name="StandsAt">Server world time it was set down.</param>
public sealed record RaidBeacon(int Index, EmperorBeaconDefinition Beacon, long Owner, DeployPlacement Place, double StandsAt)
{
    /// <summary>Server world time the drop starts to come down.</summary>
    public double DropsAt => StandsAt + Beacon.DropSeconds;

    /// <summary>Server world time the drop is down. The beacon is gone from then on.</summary>
    public double LandsAt => DropsAt + Beacon.Drop.LandingSeconds;

    /// <summary>How the drop stands once it is down: upright, turned like the beacon.</summary>
    public Rotator DropRotation => new(0, Place.Rotation.Yaw, 0);

    /// <summary>Where raiders search the drop once it is down.</summary>
    public Vector3D SearchLocation
    {
        get
        {
            Vector3D offset = DropRotation.Rotate(Beacon.Drop.Container.Location);
            return new Vector3D(Place.Location.X + offset.X, Place.Location.Y + offset.Y, Place.Location.Z + offset.Z);
        }
    }

    /// <summary>What it does at a time before its drop is down.</summary>
    /// <param name="world">Server world time.</param>
    /// <returns>Its state.</returns>
    public EmperorBeaconState StateAt(double world) =>
        world >= DropsAt ? EmperorBeaconState.Used
        : world >= DropsAt - Beacon.DebrisLeadSeconds ? EmperorBeaconState.DropIncoming
        : EmperorBeaconState.Ready;
}

/// <summary>The Emperor Beacons raiders set down in one raid, shared by its connections.</summary>
public sealed class WorldBeacons
{
    private readonly List<RaidBeacon> _beacons = [];

    /// <summary>Every beacon of the raid by index, also those that are gone.</summary>
    public IReadOnlyList<RaidBeacon> All => _beacons;

    /// <summary>A raider set a beacon down.</summary>
    /// <param name="owner">User id of the raider.</param>
    /// <param name="placed">The beacon and its place.</param>
    /// <param name="world">Server world time.</param>
    /// <returns>The beacon.</returns>
    public RaidBeacon Place(long owner, PlacedBeacon placed, double world)
    {
        ArgumentNullException.ThrowIfNull(placed);
        if (!double.IsFinite(world))
        {
            throw new ArgumentOutOfRangeException(nameof(world), world, "World time must be finite.");
        }

        RaidBeacon beacon = new(_beacons.Count, placed.Beacon, owner, placed.Place, world);
        _beacons.Add(beacon);
        return beacon;
    }

    /// <summary>Where beacons stand at a time.</summary>
    /// <param name="world">Server world time.</param>
    /// <returns>The places.</returns>
    public IEnumerable<Vector3D> Standing(double world) => _beacons.Where(beacon => world < beacon.LandsAt).Select(beacon => beacon.Place.Location);
}
