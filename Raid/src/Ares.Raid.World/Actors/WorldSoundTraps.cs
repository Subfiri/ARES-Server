using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>What a sound trap does now.</summary>
public enum SoundTrapPhase
{
    /// <summary>Placed in the world and watching its <c>WatchRadius</c> sphere.</summary>
    Idle,

    /// <summary>A visitor is inside <c>WatchRadius</c>; emits periodic alarm pulses every <c>PeriodicEffectsInterval</c> seconds.</summary>
    Alarmed,

    /// <summary>Removed or destroyed in the raid.</summary>
    Removed,
}

/// <summary>A sound trap placed in a raid.</summary>
/// <param name="Index">Its index among the raid's sound traps.</param>
/// <param name="Trap">Its extracted deployable trap definition.</param>
/// <param name="Owner">Who placed it, as they were then.</param>
/// <param name="Location">Where it stands, in world centimetres.</param>
/// <param name="Rotation">How it is oriented.</param>
/// <param name="PlacedAt">Raid world time it was placed.</param>
/// <param name="PeriodicEffectsInterval">Seconds between alarm pulses while alarmed (<c>BP_WItem_Deployable_SoundTrap_C.PeriodicEffectsInterval</c>).</param>
/// <param name="IgnoreSameTeam">Whether the owner's squad is ignored (<c>bIgnoreSameTeam</c>).</param>
/// <param name="Health">Remaining health before destruction (<c>ActorHealthComponent.MaxHealth</c>).</param>
public sealed record RaidSoundTrap(
    int Index,
    DeployableTrapDefinition Trap,
    RoundShooter Owner,
    Vector3D Location,
    Rotator Rotation,
    double PlacedAt,
    double PeriodicEffectsInterval,
    bool IgnoreSameTeam,
    double Health)
{
    /// <summary>What it does now.</summary>
    public SoundTrapPhase Phase { get; init; }

    /// <summary>Raid world time its current phase began.</summary>
    public double Since { get; init; } = PlacedAt;

    /// <summary>Raid world time of the next periodic alarm pulse while alarmed; null when not alarmed.</summary>
    public double? NextPulseAt { get; init; }

    /// <summary>Whether it has been removed.</summary>
    public bool Gone => Phase == SoundTrapPhase.Removed;

    /// <summary>Detection sphere radius in centimetres (<c>WatchRadius</c>).</summary>
    public double WatchRadius => Trap.WatchRadius ?? 0;
}

/// <summary>
/// Server-side lifecycle for sound traps (<c>DA_Item_Deployable_SoundTrap</c>) driven strictly by real extracted
/// <see cref="DeployableTrapDefinition"/> and CDO constants from <c>BP_WItem_Deployable_SoundTrap_C</c> /
/// <c>BP_WItem_Deployable_SoundTrap_Base</c> (including <c>ActorHealthComponent.MaxHealth = 30</c> decoded via
/// <c>FEmbarkComponentSelection</c>). Used on the game loop only.
/// </summary>
/// <param name="visitors">Raiders and ARCs currently alive in the raid.</param>
/// <param name="friends">Whether a raider is on the same side as a trap's owner (owner or squadmate).</param>
/// <param name="alarm">Called when a sound trap triggers or emits a periodic alarm pulse.</param>
/// <param name="sees">Optional line-of-sight check between the trap and a visitor so walls block detection; null allows all.</param>
public sealed class WorldSoundTraps(
    Func<IReadOnlyList<MineVisitor>> visitors,
    Func<long, long, bool> friends,
    Action<RaidSoundTrap> alarm,
    Func<Vector3D, Vector3D, bool>? sees = null)
{
    /// <summary>Default <c>ActorHealthComponent.MaxHealth</c> from <c>BP_WItem_Deployable_SoundTrap_Base</c>.</summary>
    public const double DefaultMaxHealth = 30;

    /// <summary>Default <c>PeriodicEffectsInterval</c> from <c>BP_WItem_Deployable_SoundTrap_C</c>, in seconds.</summary>
    private const double DefaultPeriodicEffectsInterval = 1;

    /// <summary>Default <c>bIgnoreSameTeam</c> from <c>BP_WItem_Deployable_SoundTrap_C</c>.</summary>
    private const bool DefaultIgnoreSameTeam = true;

    /// <summary>Resolved <c>AlarmedNiagaraEffect</c> asset path from <c>BP_WItem_Deployable_SoundTrap</c> import -24.</summary>
    public const string AlarmedNiagaraEffect = "/Game/Pioneer/Effects/Systems/Gadgets/NS_SoundTrap_Alarmed.NS_SoundTrap_Alarmed";

    /// <summary>Resolved <c>DestructionDA</c> asset path from <c>BP_WItem_Deployable_SoundTrap_Base</c> import -25.</summary>
    public const string DestructionDataAsset = "/Game/Pioneer/Effects/DataAssets/Explosions/DA_Break_SoundTrap_Small.DA_Break_SoundTrap_Small";

    /// <summary>Resolved <c>DeploymentSound</c> asset path from <c>BP_WItem_Deployable_SoundTrap_Base</c> import -52.</summary>
    public const string DeploymentSound = "/Game/Pioneer/Audio/Gadgets/JumpMine/JumpMine_Deploy.JumpMine_Deploy";

    /// <summary>Resolved <c>AlarmedSound</c> asset path from <c>BP_WItem_Deployable_SoundTrap_Base</c> import -53.</summary>
    public const string AlarmedSound = "/Game/Pioneer/Audio/SoundTraps/SoundTrap_RaiderClock_Alarm.SoundTrap_RaiderClock_Alarm";

    /// <summary>Resolved <c>IdleSound</c> asset path from <c>BP_WItem_Deployable_SoundTrap_Base</c> import -54.</summary>
    public const string IdleSound = "/Game/Pioneer/Audio/SoundTraps/SoundTrap_RaiderClock_TickingLoop.SoundTrap_RaiderClock_TickingLoop";

    private readonly List<RaidSoundTrap> _traps = [];
    private readonly List<int> _live = [];

    /// <summary>Every sound trap in the raid by index, including removed ones.</summary>
    public IReadOnlyList<RaidSoundTrap> All => _traps;

    /// <summary>Indices of traps that are not removed, oldest first.</summary>
    public IReadOnlyList<int> Live => _live;

    /// <summary>
    /// Whether an extracted <see cref="DeployableTrapDefinition"/> is a sound trap with positive <c>WatchRadius</c>
    /// and no <c>Blast</c>, <c>Push</c>, or <c>Leaves</c>.
    /// </summary>
    /// <param name="definition">The trap definition.</param>
    public static bool IsSoundTrap(DeployableTrapDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition is { WatchRadius: > 0, Blast: null, Push: null }
            && string.IsNullOrEmpty(definition.Leaves);
    }

    /// <summary>Places a sound trap in the world in the <see cref="SoundTrapPhase.Idle"/> phase.</summary>
    /// <param name="definition">The extracted trap definition.</param>
    /// <param name="owner">The raider placing it.</param>
    /// <param name="location">World location in centimetres.</param>
    /// <param name="rotation">World rotation.</param>
    /// <param name="world">Raid world time.</param>
    /// <param name="periodicEffectsInterval">Interval between alarm pulses in seconds.</param>
    /// <param name="ignoreSameTeam">Whether to ignore the owner's squad.</param>
    /// <param name="maxHealth">Maximum health (<c>ActorHealthComponent.MaxHealth</c>).</param>
    /// <returns>The placed trap.</returns>
    public RaidSoundTrap Place(
        DeployableTrapDefinition definition,
        RoundShooter owner,
        Vector3D location,
        Rotator rotation,
        double world,
        double periodicEffectsInterval = DefaultPeriodicEffectsInterval,
        bool ignoreSameTeam = DefaultIgnoreSameTeam,
        double maxHealth = DefaultMaxHealth)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(owner);
        if (!IsSoundTrap(definition))
        {
            throw new ArgumentException($"Trap '{definition.TechnicalName}' is not a supported sound trap.", nameof(definition));
        }

        if (!double.IsFinite(periodicEffectsInterval) || periodicEffectsInterval <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(periodicEffectsInterval), periodicEffectsInterval, "Interval must be finite and positive.");
        }

        if (!double.IsFinite(maxHealth) || maxHealth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxHealth), maxHealth, "MaxHealth must be finite and positive.");
        }

        RaidSoundTrap trap = new(_traps.Count, definition, owner, location, rotation, world, periodicEffectsInterval, ignoreSameTeam, maxHealth);
        _traps.Add(trap);
        _live.Add(trap.Index);
        return trap;
    }

    /// <summary>Applies damage to an active sound trap, honoring <c>IgnoreSameTeam</c> and removing it at 0 HP.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="damage">Damage amount.</param>
    /// <param name="by">User id of the attacker.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the trap took the damage.</returns>
    public bool Hit(int index, double damage, long by, double world)
    {
        RaidSoundTrap trap = _traps[index];
        if (trap.Gone || !double.IsFinite(damage) || damage <= 0 || (trap.IgnoreSameTeam && by != trap.Owner.Id && friends(trap.Owner.Id, by)))
        {
            return false;
        }

        double remaining = Math.Max(0, trap.Health - damage);
        if (remaining <= 0)
        {
            _traps[index] = trap with { Health = 0, Phase = SoundTrapPhase.Removed, Since = world, NextPulseAt = null };
            _live.Remove(index);
        }
        else
        {
            _traps[index] = trap with { Health = remaining };
        }

        return true;
    }

    /// <summary>Removes a sound trap from the raid.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the trap was removed; false if already removed.</returns>
    public bool Remove(int index, double world)
    {
        RaidSoundTrap trap = _traps[index];
        if (trap.Gone)
        {
            return false;
        }

        _traps[index] = trap with { Phase = SoundTrapPhase.Removed, Since = world, NextPulseAt = null };
        _live.Remove(index);
        return true;
    }

    /// <summary>Checks visitors inside each live sound trap's <c>WatchRadius</c> and emits periodic alarm pulses.</summary>
    /// <param name="world">Raid world time.</param>
    public void Advance(double world)
    {
        if (_live.Count == 0)
        {
            return;
        }

        IReadOnlyList<MineVisitor> near = visitors();
        foreach (int index in _live.ToArray())
        {
            RaidSoundTrap trap = _traps[index];
            bool triggered = near.Any(visitor => Detects(trap, visitor));
            if (!triggered)
            {
                if (trap.Phase == SoundTrapPhase.Alarmed)
                {
                    _traps[index] = trap with { Phase = SoundTrapPhase.Idle, Since = world, NextPulseAt = null };
                }

                continue;
            }

            switch (trap.Phase)
            {
                case SoundTrapPhase.Idle:
                    trap = trap with { Phase = SoundTrapPhase.Alarmed, Since = world, NextPulseAt = world + trap.PeriodicEffectsInterval };
                    _traps[index] = trap;
                    alarm(trap);
                    break;
                case SoundTrapPhase.Alarmed when trap.NextPulseAt is { } next:
                    while (world >= next)
                    {
                        next += trap.PeriodicEffectsInterval;
                        trap = trap with { NextPulseAt = next };
                        _traps[index] = trap;
                        alarm(trap);
                    }

                    break;
            }
        }
    }

    private bool Detects(RaidSoundTrap trap, MineVisitor visitor) =>
        !(trap.IgnoreSameTeam && visitor.Player is { } player && friends(trap.Owner.Id, player))
        && Distance(trap.Location, visitor) <= trap.WatchRadius
        && (sees is null || sees(trap.Location, visitor.Centre));

    private static double Distance(Vector3D from, MineVisitor visitor)
    {
        double half = Math.Max(visitor.HalfHeight - visitor.Radius, 0);
        double clampedZ = Math.Clamp(from.Z, visitor.Centre.Z - half, visitor.Centre.Z + half);
        double dx = from.X - visitor.Centre.X;
        double dy = from.Y - visitor.Centre.Y;
        double dz = from.Z - clampedZ;
        return Math.Max(Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz)) - visitor.Radius, 0);
    }
}
