using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>Lifecycle phase of a placed <c>DA_Item_RemoteTrap_FireworkBox</c> trap.</summary>
public enum FireworkBoxPhase
{
    /// <summary>Placed in the world and waiting to be triggered remotely or broken.</summary>
    Standing,

    /// <summary>Triggered and firing its sequential rocket bursts.</summary>
    Firing,

    /// <summary>All scheduled bursts have fired.</summary>
    Completed,

    /// <summary>Destroyed before finishing its bursts.</summary>
    Destroyed,
}

/// <summary>
/// Extracted cadence, decoy sound ping reach, and burn hazard parameters for a Firework Box trap
/// (corresponding to <c>AFireworkBoxWorldItem</c> and <see cref="DeployableTrapDefinition.Blast"/>).
/// </summary>
/// <param name="RocketsToFire">Total number of bursts/rockets fired once triggered (<c>RocketsToFire</c>).</param>
/// <param name="FirstRocketDelay">Seconds after trigger before the first burst fires (<c>FirstRocketDelay</c>).</param>
/// <param name="DelayBetweenRockets">Seconds between consecutive bursts (<c>DelayBetweenRockets</c>).</param>
/// <param name="SoundPingRadius">Radius in centimetres over which each burst emits a decoy sound ping.</param>
/// <param name="BurnRadius">Burn hazard radius in centimetres around the burst.</param>
/// <param name="BurnDamage">Damage applied per burst inside <paramref name="BurnRadius"/>.</param>
public sealed record FireworkBoxCadence(
    int RocketsToFire,
    double FirstRocketDelay,
    double DelayBetweenRockets,
    double SoundPingRadius,
    double BurnRadius,
    double BurnDamage)
{
    /// <summary>
    /// Builds a <see cref="FireworkBoxCadence"/> using the trap definition's extracted <see cref="DeployableTrapDefinition.Blast"/>
    /// for burn radius and damage when not explicitly overridden.
    /// </summary>
    public static FireworkBoxCadence FromTrap(
        DeployableTrapDefinition trap,
        int rocketsToFire,
        double firstRocketDelay,
        double delayBetweenRockets,
        double soundPingRadius,
        double? burnRadius = null,
        double? burnDamage = null)
    {
        ArgumentNullException.ThrowIfNull(trap);
        return new FireworkBoxCadence(
            rocketsToFire,
            firstRocketDelay,
            delayBetweenRockets,
            soundPingRadius,
            burnRadius ?? trap.Blast?.Area.Radius ?? 0,
            burnDamage ?? trap.Blast?.Damage?.Amount ?? 0);
    }
}

/// <summary>One rocket burst emitted by a <see cref="FireworkBoxTrap"/>.</summary>
/// <param name="BoxIndex">Index of the trap in <see cref="FireworkBoxTraps.All"/>.</param>
/// <param name="BurstNumber">1-based sequence number of this burst.</param>
/// <param name="TotalBursts">Total bursts configured for the trap.</param>
/// <param name="Location">World location of the burst in centimetres.</param>
/// <param name="At">Raid world time at which the burst was scheduled to fire.</param>
/// <param name="SoundPingRadius">Decoy sound ping reach in centimetres.</param>
/// <param name="BurnRadius">Burn hazard radius in centimetres.</param>
/// <param name="BurnDamage">Damage inside the burn hazard radius.</param>
/// <param name="IsFinal">Whether this is the last burst of the sequence.</param>
public sealed record FireworkBurstEvent(
    int BoxIndex,
    int BurstNumber,
    int TotalBursts,
    Vector3D Location,
    double At,
    double SoundPingRadius,
    double BurnRadius,
    double BurnDamage,
    bool IsFinal);

/// <summary>State of a placed Firework Box trap in the raid.</summary>
/// <param name="Index">Index among all Firework Box traps in the raid.</param>
/// <param name="Trap">Extracted deployable trap definition.</param>
/// <param name="Cadence">Extracted burst cadence, decoy sound ping, and burn hazard parameters.</param>
/// <param name="Owner">User id of the raider who placed the trap.</param>
/// <param name="Location">World location in centimetres.</param>
/// <param name="Rotation">World rotation.</param>
/// <param name="PlacedAt">Raid world time the trap was placed.</param>
/// <param name="Health">Remaining health before destruction.</param>
public sealed record FireworkBoxTrap(
    int Index,
    DeployableTrapDefinition Trap,
    FireworkBoxCadence Cadence,
    long Owner,
    Vector3D Location,
    Rotator Rotation,
    double PlacedAt,
    double Health)
{
    /// <summary>Current lifecycle phase.</summary>
    public FireworkBoxPhase Phase { get; init; }

    /// <summary>Raid world time when the trap was triggered; null while still standing.</summary>
    public double? TriggeredAt { get; init; }

    /// <summary>Number of bursts already fired.</summary>
    public int BurstsFired { get; init; }

    /// <summary>Whether the trap is no longer active.</summary>
    public bool Gone => Phase is FireworkBoxPhase.Completed or FireworkBoxPhase.Destroyed;

    /// <summary>Raid world time when the next burst is due, or null if not firing.</summary>
    public double? NextBurstAt =>
        Phase == FireworkBoxPhase.Firing && TriggeredAt is { } triggered && BurstsFired < Cadence.RocketsToFire
            ? triggered + Cadence.FirstRocketDelay + (BurstsFired * Cadence.DelayBetweenRockets)
            : null;
}

/// <summary>
/// Simulates placed Firework Box traps: remote or damage-driven triggering, sequential multi-burst cadence,
/// decoy sound ping callbacks, and burn hazard radius checks. Used on the game loop only.
/// </summary>
/// <param name="onBurst">Invoked on each fired burst (sound ping + burn hazard evaluation).</param>
public sealed class FireworkBoxTraps(Action<FireworkBurstEvent>? onBurst = null)
{
    private readonly List<FireworkBoxTrap> _traps = [];
    private readonly List<int> _live = [];

    /// <summary>All traps placed during the raid, indexed by <see cref="FireworkBoxTrap.Index"/>.</summary>
    public IReadOnlyList<FireworkBoxTrap> All => _traps;

    /// <summary>Indices of traps that are still standing or actively firing.</summary>
    public IReadOnlyList<int> Live => _live;

    /// <summary>Places a new Firework Box trap in the world.</summary>
    public FireworkBoxTrap Place(
        DeployableTrapDefinition trap,
        FireworkBoxCadence cadence,
        long owner,
        Vector3D location,
        Rotator rotation,
        double world)
    {
        ArgumentNullException.ThrowIfNull(trap);
        ArgumentNullException.ThrowIfNull(cadence);
        if (cadence.RocketsToFire <= 0)
        {
            throw new ArgumentException("Firework Box must fire at least one rocket.", nameof(cadence));
        }

        if (!double.IsFinite(cadence.FirstRocketDelay) || cadence.FirstRocketDelay < 0)
        {
            throw new ArgumentException("FirstRocketDelay must be finite and non-negative.", nameof(cadence));
        }

        if (!double.IsFinite(cadence.DelayBetweenRockets) || cadence.DelayBetweenRockets < 0)
        {
            throw new ArgumentException("DelayBetweenRockets must be finite and non-negative.", nameof(cadence));
        }

        if (!double.IsFinite(cadence.SoundPingRadius) || cadence.SoundPingRadius < 0
            || !double.IsFinite(cadence.BurnRadius) || cadence.BurnRadius < 0
            || !double.IsFinite(cadence.BurnDamage) || cadence.BurnDamage < 0)
        {
            throw new ArgumentException("Radii and burn damage must be finite and non-negative.", nameof(cadence));
        }

        if (!double.IsFinite(world))
        {
            throw new ArgumentOutOfRangeException(nameof(world), world, "World time must be finite.");
        }

        double maxHealth = trap.MaxHealth is { } h && double.IsFinite(h) && h > 0 ? h : 1;
        FireworkBoxTrap box = new(_traps.Count, trap, cadence, owner, location, rotation, world, maxHealth);
        _traps.Add(box);
        _live.Add(box.Index);
        return box;
    }

    /// <summary>Triggers a specific standing trap to begin firing its burst sequence.</summary>
    public bool Trigger(int index, double world)
    {
        if (index < 0 || index >= _traps.Count)
        {
            return false;
        }

        FireworkBoxTrap box = _traps[index];
        if (box.Phase != FireworkBoxPhase.Standing)
        {
            return false;
        }

        _traps[index] = box with { Phase = FireworkBoxPhase.Firing, TriggeredAt = world };
        return true;
    }

    /// <summary>Remotely triggers every standing trap owned by <paramref name="owner"/>.</summary>
    public int TriggerRemote(long owner, double world)
    {
        int count = 0;
        foreach (int index in _live.ToArray())
        {
            FireworkBoxTrap box = _traps[index];
            if (box.Owner != owner || box.Phase != FireworkBoxPhase.Standing)
            {
                continue;
            }

            _traps[index] = box with { Phase = FireworkBoxPhase.Firing, TriggeredAt = world };
            count++;
        }

        return count;
    }

    /// <summary>Applies damage to a trap; destroys it if health drops to zero or below.</summary>
    public bool Hit(int index, double damage)
    {
        if (index < 0 || index >= _traps.Count || !double.IsFinite(damage) || damage <= 0)
        {
            return false;
        }

        FireworkBoxTrap box = _traps[index];
        if (box.Gone)
        {
            return false;
        }

        double remaining = box.Health - damage;
        if (remaining > 0)
        {
            _traps[index] = box with { Health = remaining };
            return false;
        }

        _traps[index] = box with { Health = 0, Phase = FireworkBoxPhase.Destroyed };
        _live.Remove(index);
        return true;
    }

    /// <summary>Advances all firing traps up to <paramref name="world"/>, emitting due bursts at the extracted cadence.</summary>
    public void Advance(double world)
    {
        foreach (int index in _live.ToArray())
        {
            FireworkBoxTrap box = _traps[index];
            if (box.Phase != FireworkBoxPhase.Firing || box.TriggeredAt is not { } triggered)
            {
                continue;
            }

            int fired = box.BurstsFired;
            while (fired < box.Cadence.RocketsToFire)
            {
                double due = triggered + box.Cadence.FirstRocketDelay + (fired * box.Cadence.DelayBetweenRockets);
                if (world < due)
                {
                    break;
                }

                fired++;
                bool isFinal = fired >= box.Cadence.RocketsToFire;
                _traps[index] = box with
                {
                    BurstsFired = fired,
                    Phase = isFinal ? FireworkBoxPhase.Completed : FireworkBoxPhase.Firing,
                };
                box = _traps[index];

                if (isFinal)
                {
                    _live.Remove(index);
                }

                onBurst?.Invoke(new FireworkBurstEvent(
                    index,
                    fired,
                    box.Cadence.RocketsToFire,
                    box.Location,
                    due,
                    box.Cadence.SoundPingRadius,
                    box.Cadence.BurnRadius,
                    box.Cadence.BurnDamage,
                    isFinal));
            }
        }
    }

    /// <summary>Returns whether a world point lies within a burst's burn hazard radius.</summary>
    public static bool IsInBurnRadius(FireworkBurstEvent burst, Vector3D point)
    {
        ArgumentNullException.ThrowIfNull(burst);
        double dx = point.X - burst.Location.X;
        double dy = point.Y - burst.Location.Y;
        double dz = point.Z - burst.Location.Z;
        return (dx * dx) + (dy * dy) + (dz * dz) <= burst.BurnRadius * burst.BurnRadius;
    }
}
