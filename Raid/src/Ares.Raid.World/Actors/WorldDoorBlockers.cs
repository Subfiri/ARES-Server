using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>What a deployed door blocker does now.</summary>
public enum DoorBlockerPhase
{
    /// <summary>Attached to its door and blocking it.</summary>
    Active,

    /// <summary>Removed or destroyed; its door is no longer blocked.</summary>
    Removed,
}

/// <summary>A door blocker deployed onto a door in a raid.</summary>
/// <param name="Index">Its index among the raid's door blockers.</param>
/// <param name="Definition">Its extracted door blocker definition.</param>
/// <param name="Owner">Who placed it, as they were then.</param>
/// <param name="Door">Identifier of the blocked door.</param>
/// <param name="Location">World location in centimetres.</param>
/// <param name="Rotation">World rotation.</param>
/// <param name="PlacedAt">Raid world time it was placed.</param>
/// <param name="Health">Remaining health before it breaks, or <see langword="null"/> when undecoded/unbounded.</param>
public sealed record RaidDoorBlocker(
    int Index,
    DoorBlockerDefinition Definition,
    RoundShooter Owner,
    int Door,
    Vector3D Location,
    Rotator Rotation,
    double PlacedAt,
    double? Health)
{
    /// <summary>What it does now.</summary>
    public DoorBlockerPhase Phase { get; init; }

    /// <summary>Raid world time its current phase began.</summary>
    public double Since { get; init; } = PlacedAt;

    /// <summary>Whether it is still actively blocking its door.</summary>
    public bool Active => Phase == DoorBlockerPhase.Active;
}

/// <summary>
/// Tracks deployed door blockers (<c>DA_Item_DoorBlocker</c>) in a raid: enforces one active blocker per door,
/// rejects duplicate placement without consuming the caller's item, supports explicit removal and optional
/// caller-supplied health damage without inventing unextracted duration, range, or health constants.
/// Used on the game loop only.
/// </summary>
public sealed class WorldDoorBlockers
{
    private readonly List<RaidDoorBlocker> _blockers = [];
    private readonly List<int> _live = [];
    private readonly Dictionary<int, int> _byDoor = [];

    /// <summary>Every door blocker in the raid by index, including removed ones.</summary>
    public IReadOnlyList<RaidDoorBlocker> All => _blockers;

    /// <summary>Indices of active door blockers, oldest first.</summary>
    public IReadOnlyList<int> Live => _live;

    /// <summary>Whether the given door currently has an active blocker.</summary>
    /// <param name="door">Identifier of the door.</param>
    public bool IsBlocked(int door) => _byDoor.ContainsKey(door);

    /// <summary>Returns the active blocker on the given door, or <see langword="null"/> if unblocked.</summary>
    /// <param name="door">Identifier of the door.</param>
    public RaidDoorBlocker? OnDoor(int door) =>
        _byDoor.TryGetValue(door, out int index) ? _blockers[index] : null;

    /// <summary>
    /// Places a door blocker onto a door if that door is not already blocked.
    /// </summary>
    /// <param name="definition">The extracted door blocker definition.</param>
    /// <param name="owner">The raider placing it.</param>
    /// <param name="door">Identifier of the target door.</param>
    /// <param name="location">World location in centimetres.</param>
    /// <param name="rotation">World rotation.</param>
    /// <param name="world">Raid world time.</param>
    /// <param name="maxHealth">Optional health before damage breaks it; <see langword="null"/> leaves it unbreakable by damage.</param>
    /// <returns>The placed blocker, or <see langword="null"/> when the door is already blocked.</returns>
    public RaidDoorBlocker? Place(
        DoorBlockerDefinition definition,
        RoundShooter owner,
        int door,
        Vector3D location,
        Rotator rotation,
        double world,
        double? maxHealth = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(owner);
        if (maxHealth is { } health && (!double.IsFinite(health) || health <= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(maxHealth), "Health must be finite and positive when specified.");
        }

        if (_byDoor.ContainsKey(door))
        {
            return null;
        }

        RaidDoorBlocker blocker = new(_blockers.Count, definition, owner, door, location, rotation, world, maxHealth);
        _blockers.Add(blocker);
        _live.Add(blocker.Index);
        _byDoor[door] = blocker.Index;
        return blocker;
    }

    /// <summary>
    /// Applies damage to an active blocker that has caller-supplied health; removes it and unblocks its door at 0.
    /// </summary>
    /// <param name="index">Index of the blocker.</param>
    /// <param name="damage">Damage amount.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the blocker took damage.</returns>
    public bool Hit(int index, double damage, double world)
    {
        RaidDoorBlocker blocker = _blockers[index];
        if (!blocker.Active || !double.IsFinite(damage) || damage <= 0 || blocker.Health is not { } current)
        {
            return false;
        }

        double remaining = Math.Max(0, current - damage);
        RaidDoorBlocker updated = blocker with { Health = remaining };
        _blockers[index] = updated;
        if (remaining == 0)
        {
            End(updated, world);
        }

        return true;
    }

    /// <summary>Removes an active blocker by index and unblocks its door.</summary>
    /// <param name="index">Index of the blocker.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether an active blocker was removed.</returns>
    public bool Remove(int index, double world)
    {
        RaidDoorBlocker blocker = _blockers[index];
        if (!blocker.Active)
        {
            return false;
        }

        End(blocker, world);
        return true;
    }

    /// <summary>Removes the active blocker on the given door, if any.</summary>
    /// <param name="door">Identifier of the door.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether an active blocker was removed.</returns>
    public bool RemoveAtDoor(int door, double world)
    {
        if (!_byDoor.TryGetValue(door, out int index))
        {
            return false;
        }

        End(_blockers[index], world);
        return true;
    }

    private void End(RaidDoorBlocker blocker, double world)
    {
        _blockers[blocker.Index] = blocker with { Phase = DoorBlockerPhase.Removed, Since = world };
        _live.Remove(blocker.Index);
        _byDoor.Remove(blocker.Door);
    }
}
