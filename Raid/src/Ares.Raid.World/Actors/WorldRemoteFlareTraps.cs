using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>What a remote flare trap does now.</summary>
public enum RemoteFlareTrapPhase
{
    /// <summary>Placed in the world and waiting for remote use, disarm, or lethal damage.</summary>
    Standing,

    /// <summary>Triggered; waiting for <c>OnDetonationStart</c> delay before spawning its effect and ending.</summary>
    Detonating,

    /// <summary>Disarmed; taking lethal damage removes it without detonating.</summary>
    Disarmed,

    /// <summary>Finished detonation (<c>OnEffectSpawn</c> / <c>OnDetonationEnd</c>).</summary>
    Detonated,

    /// <summary>Removed without detonating.</summary>
    Removed,
}

/// <summary>A remote flare trap placed in a raid.</summary>
/// <param name="Index">Its index among the raid's remote flare traps.</param>
/// <param name="Trap">Its extracted deployable trap definition.</param>
/// <param name="Owner">Who placed it, as they were then.</param>
/// <param name="Location">Where it stands, in world centimetres.</param>
/// <param name="Rotation">How it is oriented.</param>
/// <param name="PlacedAt">Raid world time it was placed.</param>
/// <param name="Health">Remaining health before it triggers or breaks.</param>
public sealed record RaidRemoteFlareTrap(
    int Index,
    DeployableTrapDefinition Trap,
    RoundShooter Owner,
    Vector3D Location,
    Rotator Rotation,
    double PlacedAt,
    double Health)
{
    /// <summary>What it does now.</summary>
    public RemoteFlareTrapPhase Phase { get; init; }

    /// <summary>Raid world time its current phase began.</summary>
    public double Since { get; init; } = PlacedAt;

    /// <summary>Whether it is still standing in the world (standing or disarmed).</summary>
    public bool Stands => Phase is RemoteFlareTrapPhase.Standing or RemoteFlareTrapPhase.Disarmed;

    /// <summary>Whether it has ended (detonated or removed).</summary>
    public bool Gone => Phase is RemoteFlareTrapPhase.Detonated or RemoteFlareTrapPhase.Removed;

    /// <summary>The delay declared by <c>OnDetonationStart</c>, in seconds (0 when absent).</summary>
    public double DetonationDelay => WorldRemoteFlareTraps.TriggerDelay(Trap, WorldRemoteFlareTraps.OnDetonationStart);
}

/// <summary>
/// Server-side lifecycle for remote flare traps (<c>DA_Item_Deployable_RemoteFlareTrap</c>) driven purely by the
/// extracted <see cref="DeployableTrapDefinition"/> metadata (no guessed flare duration, radius, or visual constants).
/// Used on the game loop only.
/// </summary>
/// <param name="friends">Whether a raider is on the same side as a trap's owner (owner or squadmate).</param>
/// <param name="detonate">Called when a detonating trap completes its <c>OnDetonationStart</c> delay.</param>
public sealed class WorldRemoteFlareTraps(Func<long, long, bool> friends, Action<RaidRemoteFlareTrap> detonate)
{
    /// <summary>Trigger step name for remote activation.</summary>
    public const string RemoteUse = "WORLDITEM_RemoteUse";

    /// <summary>Trigger step name for detonation start and its delay.</summary>
    public const string OnDetonationStart = "OnDetonationStart";

    /// <summary>Trigger step name for flare effect spawn.</summary>
    public const string OnEffectSpawn = "OnEffectSpawn";

    /// <summary>Trigger step name for detonation end.</summary>
    public const string OnDetonationEnd = "OnDetonationEnd";

    /// <summary>Trigger step name for lethal damage.</summary>
    public const string OnDead = "OnDead";

    /// <summary>Trigger step name for disarming.</summary>
    public const string OnDisarmed = "OnDisarmed";

    private readonly List<RaidRemoteFlareTrap> _traps = [];
    private readonly List<int> _live = [];

    /// <summary>Every remote flare trap in the raid by index, including detonated and removed ones.</summary>
    public IReadOnlyList<RaidRemoteFlareTrap> All => _traps;

    /// <summary>Indices of traps that are not gone, oldest first.</summary>
    public IReadOnlyList<int> Live => _live;

    /// <summary>
    /// Whether an extracted <see cref="DeployableTrapDefinition"/> is a remote flare trap with positive
    /// <c>MaxHealth</c> and <c>WORLDITEM_RemoteUse</c>, <c>OnDetonationStart</c>, and <c>OnDetonationEnd</c> triggers.
    /// </summary>
    /// <param name="definition">The trap definition.</param>
    public static bool IsRemoteFlareTrap(DeployableTrapDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.MaxHealth is > 0
            && HasTrigger(definition, RemoteUse)
            && HasTrigger(definition, OnDetonationStart)
            && HasTrigger(definition, OnDetonationEnd);
    }

    /// <summary>Whether a definition declares a trigger step with the given <c>OptionalName</c>.</summary>
    /// <param name="definition">The trap definition.</param>
    /// <param name="optionalName">The trigger step's <c>OptionalName</c>.</param>
    public static bool HasTrigger(DeployableTrapDefinition definition, string optionalName)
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

    /// <summary>Places a remote flare trap in the world in the <see cref="RemoteFlareTrapPhase.Standing"/> phase.</summary>
    /// <param name="definition">The extracted trap definition.</param>
    /// <param name="owner">The raider placing it.</param>
    /// <param name="location">World location in centimetres.</param>
    /// <param name="rotation">World rotation.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>The placed trap.</returns>
    public RaidRemoteFlareTrap Place(DeployableTrapDefinition definition, RoundShooter owner, Vector3D location, Rotator rotation, double world)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(owner);
        if (!IsRemoteFlareTrap(definition))
        {
            throw new ArgumentException($"Trap '{definition.TechnicalName}' is not a supported remote flare trap.", nameof(definition));
        }

        RaidRemoteFlareTrap trap = new(_traps.Count, definition, owner, location, rotation, world, definition.MaxHealth!.Value);
        _traps.Add(trap);
        _live.Add(trap.Index);
        return trap;
    }

    /// <summary>Triggers a standing trap remotely (<c>WORLDITEM_RemoteUse</c>).</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="by">User id of the raider triggering it.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the trap began detonating.</returns>
    public bool RemoteTrigger(int index, long by, double world)
    {
        RaidRemoteFlareTrap trap = _traps[index];
        if (trap.Phase != RemoteFlareTrapPhase.Standing || by != trap.Owner.Id || !HasTrigger(trap.Trap, RemoteUse))
        {
            return false;
        }

        _traps[index] = trap with { Phase = RemoteFlareTrapPhase.Detonating, Since = world };
        return true;
    }

    /// <summary>Disarms a standing trap (<c>OnDisarmed</c>).</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the trap was disarmed.</returns>
    public bool Disarm(int index, double world)
    {
        RaidRemoteFlareTrap trap = _traps[index];
        if (trap.Phase != RemoteFlareTrapPhase.Standing || !HasTrigger(trap.Trap, OnDisarmed))
        {
            return false;
        }

        _traps[index] = trap with { Phase = RemoteFlareTrapPhase.Disarmed, Since = world };
        return true;
    }

    /// <summary>Applies damage to a standing or disarmed trap, honoring <c>FriendlyFire</c>.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="damage">Damage amount.</param>
    /// <param name="by">User id of the attacker.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the trap took the damage.</returns>
    public bool Hit(int index, double damage, long by, double world)
    {
        RaidRemoteFlareTrap trap = _traps[index];
        bool friendlyFire = trap.Trap.FriendlyFire ?? false;
        if (!trap.Stands || damage <= 0 || (!friendlyFire && by != trap.Owner.Id && friends(trap.Owner.Id, by)))
        {
            return false;
        }

        RaidRemoteFlareTrap hurt = trap with { Health = Math.Max(0, trap.Health - damage) };
        _traps[index] = hurt;
        if (hurt.Health > 0)
        {
            return true;
        }

        if (hurt.Phase == RemoteFlareTrapPhase.Standing && HasTrigger(hurt.Trap, OnDead))
        {
            _traps[index] = hurt with { Phase = RemoteFlareTrapPhase.Detonating, Since = world };
        }
        else
        {
            End(hurt, RemoteFlareTrapPhase.Removed, world);
        }

        return true;
    }

    /// <summary>Advances detonating traps and fires <c>detonate</c> once <c>OnDetonationStart</c> delay elapses.</summary>
    /// <param name="world">Raid world time.</param>
    public void Advance(double world)
    {
        if (_live.Count == 0)
        {
            return;
        }

        foreach (int index in _live.ToArray())
        {
            RaidRemoteFlareTrap trap = _traps[index];
            if (trap.Phase == RemoteFlareTrapPhase.Detonating && world >= trap.Since + trap.DetonationDelay)
            {
                End(trap, RemoteFlareTrapPhase.Detonated, world);
                detonate(_traps[index]);
            }
        }
    }

    private void End(RaidRemoteFlareTrap trap, RemoteFlareTrapPhase phase, double world)
    {
        _traps[trap.Index] = trap with { Phase = phase, Since = world };
        _live.Remove(trap.Index);
    }
}
