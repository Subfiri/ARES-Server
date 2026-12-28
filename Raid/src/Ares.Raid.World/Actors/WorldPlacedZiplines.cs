using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>Lifecycle state of a player-placed zipline in the raid.</summary>
public enum PlacedZiplinePhase : byte
{
    /// <summary>The zipline is deployed and rideable.</summary>
    Standing,

    /// <summary>The zipline has been removed or evicted.</summary>
    Removed,
}

/// <summary>A player-placed zipline deployed during a raid.</summary>
/// <param name="Index">Index in <see cref="WorldPlacedZiplines.All"/>.</param>
/// <param name="Owner">The raider who deployed the zipline.</param>
/// <param name="Start">World position of the start anchor, in centimetres.</param>
/// <param name="End">World position of the end anchor, in centimetres.</param>
/// <param name="Rotation">World rotation facing from <paramref name="Start"/> towards <paramref name="End"/>.</param>
/// <param name="PlacedAt">Raid world time when the zipline was deployed, in seconds.</param>
public sealed record RaidPlacedZipline(
    int Index,
    RoundShooter Owner,
    Vector3D Start,
    Vector3D End,
    Rotator Rotation,
    double PlacedAt)
{
    /// <summary>Current lifecycle state.</summary>
    public PlacedZiplinePhase Phase { get; internal set; } = PlacedZiplinePhase.Standing;

    /// <summary>Whether the zipline is no longer live in the world.</summary>
    public bool Gone => Phase == PlacedZiplinePhase.Removed;

    /// <summary>Builds the rideable line between <see cref="Start"/> and <see cref="End"/>.</summary>
    /// <returns>The rideable zipline geometry.</returns>
    public ZiplineLine ToRideLine() => ZiplineLine.Between(Start, End, default, [], ZiplineClasses.LaunchedThresholdHome);
}

/// <summary>
/// The player-placed ziplines currently deployed in a raid. Validates span and player placement range against
/// <see cref="DeployableZiplineDefaults"/> and caps live ziplines by removing the oldest when full.
/// </summary>
public sealed class WorldPlacedZiplines
{
    private readonly int _maxCount;
    private readonly List<RaidPlacedZipline> _all = [];
    private readonly List<int> _live = [];

    /// <summary>Creates an empty collection of placed ziplines.</summary>
    /// <param name="maxCount">Maximum number of simultaneously standing ziplines.</param>
    public WorldPlacedZiplines(int maxCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCount);
        _maxCount = maxCount;
    }

    /// <summary>Every zipline placed during the raid, including removed entries.</summary>
    public IReadOnlyList<RaidPlacedZipline> All => _all;

    /// <summary>Indexes of all currently standing ziplines.</summary>
    public IReadOnlyList<int> Live => _live;

    /// <summary>Maximum number of simultaneously standing ziplines.</summary>
    public int MaxCount => _maxCount;

    /// <summary>Checks whether both anchor points are within player deploy range and form a valid span.</summary>
    /// <param name="playerLocation">World position of the deploying player, in centimetres.</param>
    /// <param name="start">Start anchor world position, in centimetres.</param>
    /// <param name="end">End anchor world position, in centimetres.</param>
    /// <returns>True when both anchors are within <see cref="DeployableZiplineDefaults.DeployRange"/> and the span is valid.</returns>
    public static bool CanPlace(Vector3D playerLocation, Vector3D start, Vector3D end)
    {
        if (!IsValidSpan(start, end))
        {
            return false;
        }

        double maxRange = DeployableZiplineDefaults.DeployRange;
        return Distance(playerLocation, start) <= maxRange && Distance(playerLocation, end) <= maxRange;
    }

    /// <summary>Checks whether the distance between two anchors lies within the verified game-file limits.</summary>
    /// <param name="start">Start anchor world position, in centimetres.</param>
    /// <param name="end">End anchor world position, in centimetres.</param>
    /// <returns>True when the span is between <see cref="DeployableZiplineDefaults.MinLength"/> and <see cref="DeployableZiplineDefaults.MaxLength"/> inclusive.</returns>
    public static bool IsValidSpan(Vector3D start, Vector3D end)
    {
        double length = Distance(start, end);
        return length >= DeployableZiplineDefaults.MinLength && length <= DeployableZiplineDefaults.MaxLength;
    }

    /// <summary>Places a new zipline if the span is valid, evicting the oldest standing zipline if at capacity.</summary>
    /// <param name="owner">The raider placing the zipline.</param>
    /// <param name="start">Start anchor world position, in centimetres.</param>
    /// <param name="end">End anchor world position, in centimetres.</param>
    /// <param name="now">Current raid world time, in seconds.</param>
    /// <param name="placed">The newly created zipline, or null if the span is invalid.</param>
    /// <returns>True when placed; false when the span fails <see cref="IsValidSpan"/>.</returns>
    public bool TryPlace(RoundShooter owner, Vector3D start, Vector3D end, double now, out RaidPlacedZipline? placed)
    {
        if (!IsValidSpan(start, end))
        {
            placed = null;
            return false;
        }

        if (_live.Count >= _maxCount)
        {
            Remove(_live[0]);
        }

        Rotator rotation = Facing(start, end);
        RaidPlacedZipline zipline = new(_all.Count, owner, start, end, rotation, now);
        _all.Add(zipline);
        _live.Add(zipline.Index);
        placed = zipline;
        return true;
    }

    /// <summary>Marks a standing zipline as removed so clients close its channel.</summary>
    /// <param name="index">Index in <see cref="All"/>.</param>
    /// <returns>True when the zipline transitioned from standing to removed.</returns>
    public bool Remove(int index)
    {
        if (index < 0 || index >= _all.Count)
        {
            return false;
        }

        RaidPlacedZipline zipline = _all[index];
        if (zipline.Phase == PlacedZiplinePhase.Removed)
        {
            return false;
        }

        zipline.Phase = PlacedZiplinePhase.Removed;
        _live.Remove(index);
        return true;
    }

    private static double Distance(Vector3D a, Vector3D b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double dz = b.Z - a.Z;
        return Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
    }

    private static Rotator Facing(Vector3D start, Vector3D end)
    {
        double dx = end.X - start.X;
        double dy = end.Y - start.Y;
        double dz = end.Z - start.Z;
        double horizontal = Math.Sqrt((dx * dx) + (dy * dy));
        double yaw = Math.Atan2(dy, dx) * (180.0 / Math.PI);
        double pitch = Math.Atan2(dz, horizontal) * (180.0 / Math.PI);
        return new Rotator(pitch, yaw, 0);
    }
}
