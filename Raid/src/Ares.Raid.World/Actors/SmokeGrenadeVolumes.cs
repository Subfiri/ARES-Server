using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Actors;

/// <summary>An active smoke cloud volume that blocks line of sight in a raid.</summary>
/// <param name="Number">Its number in the raid, from 0.</param>
/// <param name="Location">Its centre, in world centimetres.</param>
/// <param name="Radius">Its sight-blocking radius, in centimetres.</param>
/// <param name="SpreadAt">Raid world time it spread.</param>
/// <param name="Seconds">How long it blocks sight, in seconds.</param>
public sealed record SmokeGrenadeCloud(int Number, Vector3D Location, double Radius, double SpreadAt, double Seconds)
{
    /// <summary>Raid world time it dissipates.</summary>
    public double EndsAt => SpreadAt + Seconds;
}

/// <summary>
/// Tracks active smoke grenade clouds in a raid and publishes an immutable <see cref="SightVolume"/> snapshot so
/// <see cref="SightLines"/> queries for ARCs and raiders stay synchronized and lock-free.
/// Mutated on the game loop only.
/// </summary>
public sealed class SmokeGrenadeVolumes
{
    private readonly List<SmokeGrenadeCloud> _live = [];
    private volatile IReadOnlyList<SightVolume> _active = [];
    private int _spread;

    /// <summary>The smoke clouds that have not dissipated yet, oldest first.</summary>
    public IReadOnlyList<SmokeGrenadeCloud> Live => _live;

    /// <summary>Immutable snapshot of active sight-blocking smoke volumes for sight queries.</summary>
    public IReadOnlyList<SightVolume> Active => _active;

    /// <summary>Adds an active smoke cloud volume and updates the published sight snapshot.</summary>
    /// <param name="location">Its centre, in world centimetres.</param>
    /// <param name="radius">Its sight-blocking radius, in centimetres.</param>
    /// <param name="seconds">How long it blocks sight, in seconds.</param>
    /// <param name="world">Raid world time it spread.</param>
    /// <returns>The created cloud.</returns>
    public SmokeGrenadeCloud Spread(Vector3D location, double radius, double seconds, double world)
    {
        if (!double.IsFinite(radius) || radius <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(radius), radius, "Radius must be finite and positive.");
        }

        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Seconds must be finite and positive.");
        }

        if (!double.IsFinite(world))
        {
            throw new ArgumentOutOfRangeException(nameof(world), world, "World time must be finite.");
        }

        SmokeGrenadeCloud cloud = new(_spread++, location, radius, world, seconds);
        _live.Add(cloud);
        Publish();
        return cloud;
    }

    /// <summary>Removes smoke clouds that have dissipated by <paramref name="world"/> and updates the published snapshot.</summary>
    /// <param name="world">Raid world time.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        if (_live.RemoveAll(cloud => world >= cloud.EndsAt) > 0)
        {
            Publish();
        }
    }

    /// <summary>Whether the segment from <paramref name="from"/> to <paramref name="to"/> is blocked by any active smoke cloud.</summary>
    public bool Blocks(Vector3D from, Vector3D to)
    {
        IReadOnlyList<SightVolume> active = _active;
        for (int index = 0; index < active.Count; index++)
        {
            if (active[index].Blocks(from, to))
            {
                return true;
            }
        }

        return false;
    }

    private void Publish() => _active = _live.Count == 0 ? [] : [.. _live.Select(cloud => new SightVolume(cloud.Location, cloud.Radius))];
}
