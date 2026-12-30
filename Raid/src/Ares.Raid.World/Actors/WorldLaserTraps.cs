using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>What a laser tripwire trap does now.</summary>
public enum LaserTrapPhase
{
    /// <summary>Placed in the world and not yet armed.</summary>
    Placed,

    /// <summary>Armed and waiting to be triggered or disarmed.</summary>
    Armed,

    /// <summary>Disarmed; taking lethal damage removes it without spawning its throwable.</summary>
    Disarmed,

    /// <summary>Triggered; waits for <c>OnDestroy_Server</c> delay before spawning its throwable.</summary>
    Triggered,

    /// <summary>Finished and spawned its throwable world item.</summary>
    Spent,

    /// <summary>Removed without spawning its throwable world item.</summary>
    Removed,
}

/// <summary>A laser tripwire trap placed in a raid.</summary>
/// <param name="Index">Its index among the raid's laser traps.</param>
/// <param name="Trap">Its extracted deployable trap definition.</param>
/// <param name="Owner">Who placed it, as they were then.</param>
/// <param name="Location">Where it stands, in world centimetres.</param>
/// <param name="Rotation">How it is oriented.</param>
/// <param name="PlacedAt">Raid world time it was placed.</param>
/// <param name="Health">Remaining health before it triggers or breaks.</param>
public sealed record RaidLaserTrap(
    int Index,
    DeployableTrapDefinition Trap,
    RoundShooter Owner,
    Vector3D Location,
    Rotator Rotation,
    double PlacedAt,
    double Health)
{
    /// <summary>What it does now.</summary>
    public LaserTrapPhase Phase { get; init; }

    /// <summary>Raid world time its current phase began.</summary>
    public double Since { get; init; } = PlacedAt;

    /// <summary>Whether it is still standing in the world (placed, armed, or disarmed).</summary>
    public bool Stands => Phase is LaserTrapPhase.Placed or LaserTrapPhase.Armed or LaserTrapPhase.Disarmed;

    /// <summary>The delay declared by <c>OnDestroy_Server</c>, in seconds (0 when absent).</summary>
    public double DestroyDelay => WorldLaserTraps.TriggerDelay(Trap, WorldLaserTraps.OnDestroyServer);
}

/// <summary>
/// Server-side lifecycle for laser tripwire grenade traps (<c>DA_Item_LaserTrap_*</c>) driven purely by the
/// extracted <see cref="DeployableTrapDefinition"/> metadata (no guessed arm delays or beam dimensions).
/// Used on the game loop only.
/// </summary>
/// <param name="friends">Whether a raider is on the same side as a trap's owner (owner or squadmate).</param>
/// <param name="spawn">Called when a triggered trap completes its <c>OnDestroy_Server</c> delay to spawn <c>Leaves</c>.</param>
/// <param name="clearBeam">
/// Optional line-of-sight predicate returning whether the laser beam from a trap's origin to a target point is
/// unobstructed (e.g. not occluded by a deployable barricade, moving door, or world geometry).
/// </param>
public sealed class WorldLaserTraps(
    Func<long, long, bool> friends,
    Action<RaidLaserTrap> spawn,
    Func<Vector3D, Vector3D, bool>? clearBeam = null)
{
    /// <summary>Trigger step name for arming the trap.</summary>
    public const string OnArmedServer = "OnArmed_Server";

    /// <summary>Trigger step name for tripwire activation.</summary>
    public const string OnTriggeredServer = "OnTriggered_Server";

    /// <summary>Trigger step name for delayed destruction and payload spawn.</summary>
    public const string OnDestroyServer = "OnDestroy_Server";

    /// <summary>Trigger step name for lethal damage while armed.</summary>
    public const string OnHealthDepletedArmed = "OnHealthDepleted_Server_Armed";

    /// <summary>Trigger step name for lethal damage while disarmed.</summary>
    public const string OnHealthDepletedDisarmed = "OnHealthDepleted_Server_Disarmed";

    /// <summary>Trigger step name for manual activation.</summary>
    public const string OnManualTriggerServer = "OnManualTrigger_Server";

    /// <summary>Trigger step name for disarming.</summary>
    public const string OnDisarmed = "OnDisarmed";

    private readonly List<RaidLaserTrap> _traps = [];
    private readonly List<int> _live = [];

    /// <summary>Every laser trap in the raid by index, including spent and removed ones.</summary>
    public IReadOnlyList<RaidLaserTrap> All => _traps;

    /// <summary>Indices of traps that are not gone, oldest first.</summary>
    public IReadOnlyList<int> Live => _live;

    /// <summary>
    /// Whether an extracted <see cref="DeployableTrapDefinition"/> is a laser tripwire trap that spawns a throwable
    /// (<c>Leaves</c>), has positive <c>MaxHealth</c>, and declares <c>OnArmed_Server</c> and <c>OnTriggered_Server</c>.
    /// </summary>
    /// <param name="definition">The trap definition.</param>
    public static bool IsLaserTrap(DeployableTrapDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return !string.IsNullOrEmpty(definition.Leaves)
            && definition.MaxHealth is > 0
            && HasTrigger(definition, OnArmedServer)
            && HasTrigger(definition, OnTriggeredServer);
    }

    /// <summary>Whether a definition declares a trigger step with the given <c>OptionalName</c>.</summary>
    /// <param name="definition">The trap definition.</param>
    /// <param name="optionalName">The trigger step's <c>OptionalName</c>.</param>
    private static bool HasTrigger(DeployableTrapDefinition definition, string optionalName)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.ServerTriggers.Any(step => step.OptionalName == optionalName);
    }

    /// <summary>The <c>WithDelay</c> declared for a trigger step, or 0 when missing or null.</summary>
    /// <param name="definition">The trap definition.</param>
    /// <param name="optionalName">The trigger step's <c>OptionalName</c>.</param>
    public static double TriggerDelay(DeployableTrapDefinition definition, string optionalName)
    {
        ArgumentNullException.ThrowIfNull(definition);
        DeployableTrapTriggerStep? step = definition.ServerTriggers.FirstOrDefault(entry => entry.OptionalName == optionalName);
        return step?.WithDelay ?? 0;
    }

    /// <summary>Places a laser trap in the world in the <see cref="LaserTrapPhase.Placed"/> phase.</summary>
    /// <param name="definition">The extracted trap definition.</param>
    /// <param name="owner">The raider placing it.</param>
    /// <param name="location">World location in centimetres.</param>
    /// <param name="rotation">World rotation.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>The placed trap.</returns>
    public RaidLaserTrap Place(DeployableTrapDefinition definition, RoundShooter owner, Vector3D location, Rotator rotation, double world)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(owner);
        if (!IsLaserTrap(definition))
        {
            throw new ArgumentException($"Trap '{definition.TechnicalName}' is not a supported laser trap.", nameof(definition));
        }

        RaidLaserTrap trap = new(_traps.Count, definition, owner, location, rotation, world, definition.MaxHealth!.Value);
        _traps.Add(trap);
        _live.Add(trap.Index);
        return trap;
    }

    /// <summary>Arms a placed trap (<c>OnArmed_Server</c>).</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the trap transitioned from <see cref="LaserTrapPhase.Placed"/> to <see cref="LaserTrapPhase.Armed"/>.</returns>
    public bool Arm(int index, double world)
    {
        RaidLaserTrap trap = _traps[index];
        if (trap.Phase != LaserTrapPhase.Placed)
        {
            return false;
        }

        _traps[index] = trap with { Phase = LaserTrapPhase.Armed, Since = world };
        return true;
    }

    /// <summary>Disarms an armed trap (<c>OnDisarmed</c>).</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the trap was disarmed.</returns>
    public bool Disarm(int index, double world)
    {
        RaidLaserTrap trap = _traps[index];
        if (trap.Phase != LaserTrapPhase.Armed || !HasTrigger(trap.Trap, OnDisarmed))
        {
            return false;
        }

        _traps[index] = trap with { Phase = LaserTrapPhase.Disarmed, Since = world };
        return true;
    }

    /// <summary>Triggers an armed trap (<c>OnTriggered_Server</c>).</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the trap triggered.</returns>
    public bool Trigger(int index, double world)
    {
        RaidLaserTrap trap = _traps[index];
        if (trap.Phase != LaserTrapPhase.Armed)
        {
            return false;
        }

        _traps[index] = trap with { Phase = LaserTrapPhase.Triggered, Since = world };
        return true;
    }

    /// <summary>Whether the beam between a trap and <paramref name="target"/> is unobstructed by barricades, moving doors, or walls.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="target">Candidate crossing point in world centimetres.</param>
    /// <returns>True when clear or when no occlusion check is configured; false when occluded.</returns>
    public bool IsBeamClear(int index, Vector3D target) =>
        clearBeam is null || clearBeam(_traps[index].Location, target);

    /// <summary>Triggers an armed trap only if its beam to <paramref name="target"/> is unobstructed.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="target">Candidate crossing point in world centimetres.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the trap triggered; false when not armed or when occluded.</returns>
    public bool TriggerIfClear(int index, Vector3D target, double world) =>
        _traps[index].Phase == LaserTrapPhase.Armed && IsBeamClear(index, target) && Trigger(index, world);

    /// <summary>Manually triggers an armed trap if it declares <c>OnManualTrigger_Server</c>.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the trap triggered.</returns>
    public bool ManualTrigger(int index, double world)
    {
        RaidLaserTrap trap = _traps[index];
        if (trap.Phase != LaserTrapPhase.Armed || !HasTrigger(trap.Trap, OnManualTriggerServer))
        {
            return false;
        }

        _traps[index] = trap with { Phase = LaserTrapPhase.Triggered, Since = world };
        return true;
    }

    /// <summary>Applies damage to a standing trap, honoring <c>FriendlyFire</c>.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="damage">Damage amount.</param>
    /// <param name="by">User id of the attacker.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the trap took the damage.</returns>
    public bool Hit(int index, double damage, long by, double world)
    {
        RaidLaserTrap trap = _traps[index];
        bool friendlyFire = trap.Trap.FriendlyFire ?? false;
        if (!trap.Stands || !double.IsFinite(damage) || damage <= 0 || (!friendlyFire && by != trap.Owner.Id && friends(trap.Owner.Id, by)))
        {
            return false;
        }

        RaidLaserTrap hurt = trap with { Health = Math.Max(0, trap.Health - damage) };
        _traps[index] = hurt;
        if (hurt.Health > 0)
        {
            return true;
        }

        if (hurt.Phase == LaserTrapPhase.Armed && HasTrigger(hurt.Trap, OnHealthDepletedArmed))
        {
            _traps[index] = hurt with { Phase = LaserTrapPhase.Triggered, Since = world };
        }
        else if (hurt.Phase == LaserTrapPhase.Disarmed || !HasTrigger(hurt.Trap, OnHealthDepletedArmed))
        {
            End(hurt, LaserTrapPhase.Removed, world);
        }

        return true;
    }

    /// <summary>Advances triggered traps and spawns their <c>Leaves</c> once <c>OnDestroy_Server</c> delay elapses.</summary>
    /// <param name="world">Raid world time.</param>
    public void Advance(double world)
    {
        if (_live.Count == 0)
        {
            return;
        }

        foreach (int index in _live.ToArray())
        {
            RaidLaserTrap trap = _traps[index];
            if (trap.Phase != LaserTrapPhase.Triggered || world < trap.Since + trap.DestroyDelay)
            {
                continue;
            }

            End(trap, LaserTrapPhase.Spent, world);
            spawn(_traps[index]);
        }
    }

    private void End(RaidLaserTrap trap, LaserTrapPhase phase, double world)
    {
        _traps[trap.Index] = trap with { Phase = phase, Since = world };
        _live.Remove(trap.Index);
    }
}
