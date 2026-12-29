using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>What a placed barricade does now.</summary>
public enum BarricadePhase
{
    /// <summary>It stands where it was put up.</summary>
    Standing,

    /// <summary>It has no health left and is about to fall apart.</summary>
    Breaking,

    /// <summary>It fell apart.</summary>
    Broken,

    /// <summary>It was taken away to make room for a newer one.</summary>
    Removed,
}

/// <summary>A barricade placed in the raid.</summary>
/// <param name="Index">Its index among the raid's barricades.</param>
/// <param name="Barricade">What it is.</param>
/// <param name="Owner">Who put it up, as they were then.</param>
/// <param name="Location">Where it stands, in world centimetres.</param>
/// <param name="Rotation">How it stands.</param>
/// <param name="PlacedAt">Raid world time it was put up.</param>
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

    /// <summary>Its placed bodies in the raid's collision; empty once it is gone.</summary>
    public IReadOnlyList<int> Bodies { get; init; } = [];

    /// <summary>Whether it can be hurt.</summary>
    public bool Stands => Phase == BarricadePhase.Standing;

    /// <summary>Whether it is gone.</summary>
    public bool Gone => Phase is BarricadePhase.Broken or BarricadePhase.Removed;
}

/// <summary>The barricades raiders put up in a raid. Each is in the way of everything while it stands. Used on the game loop only.</summary>
/// <param name="collision">The raid's collision, or null for a raid without any.</param>
/// <param name="most">Most of them that stand at once; one more takes the oldest away.</param>
/// <param name="friends">Whether a raider is on the side of a barricade's owner: the owner or their squad.</param>
public sealed class WorldBarricades(CollisionWorld? collision, int most, Func<long, long, bool> friends)
{
    private readonly List<RaidBarricade> _barricades = [];
    private readonly List<int> _live = [];

    /// <summary>Every barricade of the raid by index, including those that are gone.</summary>
    public IReadOnlyList<RaidBarricade> All => _barricades;

    /// <summary>Those that are not gone, oldest first.</summary>
    public IEnumerable<RaidBarricade> Live => _live.Select(index => _barricades[index]);

    /// <summary>A raider put a barricade up.</summary>
    /// <param name="owner">The raider.</param>
    /// <param name="definition">What kind of barricade it is.</param>
    /// <param name="place">Where it stands and how it faces.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>The placed barricade.</returns>
    public RaidBarricade Place(RoundShooter owner, BarricadeDefinition definition, DeployPlacement place, double world)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(definition);
        if (_live.Count >= most && _live.Count > 0)
        {
            End(_live[0], BarricadePhase.Removed, world);
        }

        RaidBarricade barricade = new(_barricades.Count, definition, owner, place.Location, place.Rotation, world, definition.Health)
        {
            Bodies = collision?.Raise(definition.ActorPackage, place.Location, place.Rotation) ?? [],
        };
        _barricades.Add(barricade);
        _live.Add(barricade.Index);
        return barricade;
    }

    /// <summary>Hurts a barricade.</summary>
    /// <param name="index">Its index.</param>
    /// <param name="damage">The damage.</param>
    /// <param name="shooter">The raider who did it; null for another cause.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether it took the damage.</returns>
    public bool Hurt(int index, double damage, RoundShooter? shooter, double world)
    {
        if (index < 0 || index >= _barricades.Count || !(damage > 0) || _barricades[index] is not { Stands: true } barricade
            || (!barricade.Barricade.FriendlyFire && shooter is not null && friends(barricade.Owner.Id, shooter.Id)))
        {
            return false;
        }

        double left = Math.Max(0, barricade.Health - damage);
        _barricades[index] = left > 0 ? barricade with { Health = left } : barricade with { Health = 0, Phase = BarricadePhase.Breaking, Since = world };
        return true;
    }

    /// <summary>Lets those fall apart that broke long enough ago.</summary>
    /// <param name="world">Raid world time.</param>
    public void Advance(double world)
    {
        foreach (RaidBarricade barricade in (RaidBarricade[])[.. Live.Where(barricade => barricade.Phase == BarricadePhase.Breaking && world - barricade.Since >= barricade.Barricade.BreakDelay)])
        {
            End(barricade.Index, BarricadePhase.Broken, world);
        }
    }

    private void End(int index, BarricadePhase phase, double world)
    {
        RaidBarricade barricade = _barricades[index];
        collision?.Remove(barricade.Bodies);
        _barricades[index] = barricade with { Phase = phase, Since = world, Bodies = [] };
        _ = _live.Remove(index);
    }
}
