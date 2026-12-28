using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>What a placed barricade does now.</summary>
public enum BarricadePhase
{
    /// <summary>It stands where it was put down.</summary>
    Standing,

    /// <summary>It ran out of health and broke.</summary>
    Broken,

    /// <summary>It was removed (for example, to make room for a newer one).</summary>
    Removed,
}

/// <summary>A barricade placed in the raid.</summary>
/// <param name="Index">Its index among the raid's barricades.</param>
/// <param name="Barricade">What it is.</param>
/// <param name="Owner">Who put it down, as they were then.</param>
/// <param name="Location">Where it stands, in world centimetres (center of its base).</param>
/// <param name="Rotation">How it stands.</param>
/// <param name="PlacedAt">Raid world time it was put down.</param>
/// <param name="Health">Damage it still takes before it breaks.</param>
public sealed record RaidBarricade(
    int Index,
    BarricadeDefinition Barricade,
    RoundShooter Owner,
    Vector3D Location,
    Rotator Rotation,
    double PlacedAt,
    double Health)
{
    /// <summary>What it does now.</summary>
    public BarricadePhase Phase { get; init; }

    /// <summary>Raid world time its phase began.</summary>
    public double Since { get; init; } = PlacedAt;

    /// <summary>Whether it still stands.</summary>
    public bool Stands => Phase == BarricadePhase.Standing;

    /// <summary>Whether it is gone.</summary>
    public bool Gone => Phase is BarricadePhase.Broken or BarricadePhase.Removed;

    /// <summary>Whether the barricade has reached its damaged mesh threshold.</summary>
    public bool Damaged => Stands && Barricade.Health > 0 && Health <= Barricade.Health * Barricade.DamagedHealthThreshold;
}

/// <summary>
/// The barricades raiders put down in a raid. Follows the same lifecycle pattern as <see cref="WorldMines"/>:
/// enforcing a cap by removing the oldest standing barricade, tracking health and damage with friendly-fire rules,
/// and checking whether a segment intersects any standing barricade whose physical box dimensions are known.
/// Used on the game loop only.
/// </summary>
/// <param name="maxCount">Most live barricades allowed in the raid at once; one more removes the oldest.</param>
/// <param name="friends">Whether a raider is on the side of a barricade's owner: the owner or their squad.</param>
public sealed class WorldBarricades(int maxCount, Func<long, long, bool> friends)
{
    private readonly List<RaidBarricade> _barricades = [];
    private readonly List<int> _live = [];

    /// <summary>Every barricade of the raid by index, including those that are gone.</summary>
    public IReadOnlyList<RaidBarricade> All => _barricades;

    /// <summary>Indices of the barricades that are still standing, oldest first.</summary>
    public IReadOnlyList<int> Live => _live;

    /// <summary>A raider put a barricade down.</summary>
    /// <param name="owner">The raider.</param>
    /// <param name="definition">What kind of barricade it is.</param>
    /// <param name="place">Where it stands and how it faces.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>The placed barricade.</returns>
    public RaidBarricade Place(RoundShooter owner, BarricadeDefinition definition, DeployPlacement place, double world)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(definition);
        if (_live.Count >= maxCount && _live.Count > 0)
        {
            End(_live[0], BarricadePhase.Removed, world);
        }

        RaidBarricade barricade = new(_barricades.Count, definition, owner, place.Location, place.Rotation, world, definition.Health);
        _barricades.Add(barricade);
        _live.Add(barricade.Index);
        return barricade;
    }

    /// <summary>Applies damage to a standing barricade.</summary>
    /// <param name="index">Barricade index.</param>
    /// <param name="damage">Damage amount.</param>
    /// <param name="shooter">Who hit it; null for unattributed damage.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>True if the damage was applied.</returns>
    public bool Hit(int index, double damage, RoundShooter? shooter, double world)
    {
        if (index < 0 || index >= _barricades.Count || damage <= 0)
        {
            return false;
        }

        RaidBarricade barricade = _barricades[index];
        if (!barricade.Stands)
        {
            return false;
        }

        if (!barricade.Barricade.FriendlyFire && shooter is not null && friends(barricade.Owner.Id, shooter.Id))
        {
            return false;
        }

        double remaining = barricade.Health - damage;
        if (remaining <= 0)
        {
            _barricades[index] = barricade with { Health = 0, Phase = BarricadePhase.Broken, Since = world };
            _live.Remove(index);
        }
        else
        {
            _barricades[index] = barricade with { Health = remaining };
        }

        return true;
    }

    /// <summary>Whether the line segment from <paramref name="from"/> to <paramref name="to"/> hits any standing barricade with decoded box bounds.</summary>
    /// <param name="from">Start point in world centimetres.</param>
    /// <param name="to">End point in world centimetres.</param>
    /// <returns>The index of the first standing barricade hit, or null if clear or no bounds are decoded.</returns>
    public int? BlocksLine(Vector3D from, Vector3D to) =>
        _live.Where(index => Intersects(_barricades[index], from, to))
            .Select(index => (int?)index)
            .FirstOrDefault();

    private static bool Intersects(RaidBarricade barricade, Vector3D from, Vector3D to)
    {
        if (barricade.Barricade.Thickness is not { } thickness || barricade.Barricade.Height is not { } height)
        {
            return false;
        }

        Double3 origin = Double3.From(barricade.Location);
        Vector3D localFrom = barricade.Rotation.Unrotate((Double3.From(from) - origin).ToVector3D());
        Vector3D localTo = barricade.Rotation.Unrotate((Double3.From(to) - origin).ToVector3D());

        double halfX = thickness * 0.5;
        double halfY = barricade.Barricade.Width * 0.5;

        double tMin = 0;
        double tMax = 1;
        return Clip(localFrom.X, localTo.X - localFrom.X, -halfX, halfX, ref tMin, ref tMax)
            && Clip(localFrom.Y, localTo.Y - localFrom.Y, -halfY, halfY, ref tMin, ref tMax)
            && Clip(localFrom.Z, localTo.Z - localFrom.Z, 0, height, ref tMin, ref tMax);
    }

    private static bool Clip(double start, double delta, double min, double max, ref double tMin, ref double tMax)
    {
        if (Math.Abs(delta) < 1e-9)
        {
            return start >= min && start <= max;
        }

        double inv = 1.0 / delta;
        double t1 = (min - start) * inv;
        double t2 = (max - start) * inv;
        if (t1 > t2)
        {
            (t1, t2) = (t2, t1);
        }

        tMin = Math.Max(tMin, t1);
        tMax = Math.Min(tMax, t2);
        return tMin <= tMax;
    }

    private void End(int index, BarricadePhase phase, double world)
    {
        _barricades[index] = _barricades[index] with { Phase = phase, Since = world };
        _live.Remove(index);
    }
}
