using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A cloud of gas in the raid.</summary>
/// <param name="Number">Its number in the raid, from 0.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Location">Its middle, in world centimetres.</param>
/// <param name="SpreadAt">Raid world time it spread.</param>
public sealed record RaidGasCloud(int Number, GasCloudDefinition Kind, Vector3D Location, double SpreadAt)
{
    /// <summary>Raid world time it is gone.</summary>
    public double EndsAt => SpreadAt + Kind.Seconds;

    /// <summary>How often it had its effect.</summary>
    internal int Doses { get; init; }
}

/// <summary>
/// The clouds of gas in a raid. A cloud has its effect on whoever is in it as it spreads and then at every interval, but not
/// again as it goes. Used on the game loop only.
/// </summary>
/// <param name="dose">Has a cloud take effect on those who are in it now.</param>
public sealed class WorldGasClouds(Action<RaidGasCloud> dose)
{
    // What a rounded sum of intervals may miss a dose by.
    private const double Tolerance = 1e-6;

    private readonly List<RaidGasCloud> _live = [];
    private int _spread;

    /// <summary>The clouds that are not gone, oldest first.</summary>
    public IReadOnlyList<RaidGasCloud> Live => _live;

    /// <summary>A cloud spreads.</summary>
    /// <param name="kind">What it is.</param>
    /// <param name="location">Its middle, in world centimetres.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>The cloud.</returns>
    public RaidGasCloud Spread(GasCloudDefinition kind, Vector3D location, double world)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (!double.IsFinite(kind.Seconds) || kind.Seconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind.Seconds, "Gas cloud duration must be finite and positive.");
        }

        if (!double.IsFinite(kind.DoseInterval) || kind.DoseInterval <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind.DoseInterval, "Gas cloud dose interval must be finite and positive.");
        }

        if (!double.IsFinite(world))
        {
            throw new ArgumentOutOfRangeException(nameof(world), world, "World time must be finite.");
        }

        RaidGasCloud cloud = new(_spread++, kind, location, world);
        _live.Add(cloud);
        return cloud;
    }

    /// <summary>Removes all live gas clouds during world teardown without applying further doses.</summary>
    public void Clear() => _live.Clear();

    /// <summary>Lets the clouds have their effect up to a time, and takes away those that are over.</summary>
    /// <param name="world">Raid world time.</param>
    public void Advance(double world)
    {
        for (int index = 0; index < _live.Count; index++)
        {
            RaidGasCloud cloud = _live[index];
            // Advances that skipped several doses give one: those in the cloud are where they are now.
            int due = Math.Min((int)Math.Floor(((world - cloud.SpreadAt) / cloud.Kind.DoseInterval) + Tolerance) + 1,
                (int)Math.Ceiling((cloud.Kind.Seconds / cloud.Kind.DoseInterval) - Tolerance));
            if (world >= cloud.EndsAt || due <= cloud.Doses)
            {
                continue;
            }

            _live[index] = cloud with { Doses = due };
            dose(cloud);
        }

        _live.RemoveAll(cloud => world >= cloud.EndsAt);
    }
}
