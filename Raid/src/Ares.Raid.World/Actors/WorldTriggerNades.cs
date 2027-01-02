using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>
/// Verified extracted defaults for Trigger 'Nade (<c>DA_Item_StickyRemoteGrenade</c> / <c>BP_WItem_StickyRemoteGrenade</c>).
/// </summary>
public static class TriggerNadeDefaults
{
    /// <summary>Item data asset technical name.</summary>
    public const string TechnicalName = "DA_Item_StickyRemoteGrenade";

    /// <summary>Thrown world item blueprint class path.</summary>
    public const string ThrowActorClass = "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/StickyRemoteGrenade/BP_WItem_StickyRemoteGrenade.BP_WItem_StickyRemoteGrenade_C";

    /// <summary>Target type class name used by the blast area.</summary>
    private const string TargetTypeClass = "GETT_StickyRemoteGrenade_C";

    /// <summary>Tag added by <c>OnDetonationStart</c> and blocking <c>OnDead</c>.</summary>
    public const string ExhaustedTag = "WorldItem.Status.Exhausted";

    /// <summary>Tag added by <c>OnDisasrmed_Server</c> and blocking detonation.</summary>
    public const string DisarmedTag = "WorldItem.Status.Disarmed";

    /// <summary>Tag required by <c>OnDead</c>.</summary>
    public const string DeadTag = "WorldItem.Status.Dead";

    /// <summary>Delay in seconds from <c>WORLDITEM_RemoteUse</c> to <c>OnDetonationEnd</c>.</summary>
    public const double DetonationDelaySeconds = 1.5;

    /// <summary>Maximum health from <c>HealthWorldItemComponent.MaxHealth</c>.</summary>
    public const double MaxHealth = 5.0;

    /// <summary>Whether friendly fire can damage the grenade (<c>HealthWorldItemComponent.bFriendlyFire</c>).</summary>
    public const bool FriendlyFire = true;

    /// <summary>Disarm interaction hold duration in seconds (<c>StandardInteractionComponent.HoldDuration</c>).</summary>
    public const double DisarmHoldDurationSeconds = 2.0;

    /// <summary>Whether the blast damages its instigator (<c>DamageWorldItemComponent.bServer_CanDamageInstigator</c>).</summary>
    private const bool CanDamageInstigator = true;

    /// <summary>Blast radius in centimetres.</summary>
    private const double BlastRadius = 750.0;

    /// <summary>Explosive damage amount.</summary>
    private const double ExplosiveDamage = 90.0;

    /// <summary>Radial force magnitude from <c>RadialForceWorldItemComponent.ForceMagnitude</c> (<c>3</c>).</summary>
    private const ForceMagnitude ForceClass = ForceMagnitude.Heavy;

    /// <summary>Radial force radius class from <c>RadialForceWorldItemComponent.RadiusMagnitude</c> (<c>2</c>).</summary>
    private const ForceMagnitude RadiusClass = ForceMagnitude.Medium;

    /// <summary>Blast definition matching the extracted Trigger 'Nade defaults.</summary>
    public static JumpMineBlast Blast { get; } = new(
        new BlastArea(TargetTypeClass, BlastRadius, [], true),
        CanDamageInstigator,
        [],
        new ArcAttackDamage(ArcDamageType.Explosive, ExplosiveDamage));

    /// <summary>Radial push definition matching the extracted Trigger 'Nade defaults.</summary>
    public static JumpMinePush Push { get; } = new(ForceClass, RadiusClass, true);

    /// <summary>Whether a throwable definition represents Trigger 'Nade.</summary>
    /// <param name="definition">Throwable definition to check.</param>
    /// <returns>True when it is a remote-triggered <c>DA_Item_StickyRemoteGrenade</c> / <c>BP_WItem_StickyRemoteGrenade</c>.</returns>
    public static bool IsTriggerNade(ThrowableDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.RemoteTrigger
            && (string.Equals(definition.TechnicalName, TechnicalName, StringComparison.Ordinal)
                || string.Equals(definition.ThrowActorClass, ThrowActorClass, StringComparison.Ordinal));
    }
}

/// <summary>Lifecycle phase of a live Trigger 'Nade world item.</summary>
public enum TriggerNadePhase
{
    /// <summary>Armed in the world and waiting for remote detonation, disarm, or damage.</summary>
    Armed,

    /// <summary><c>WORLDITEM_RemoteUse</c> fired; counting down the delay.</summary>
    Detonating,

    /// <summary>Disarmed via <c>OnDisasrmed_Server</c>; detonation is blocked.</summary>
    Disarmed,

    /// <summary><c>OnDetonationEnd</c> ran and destroyed the item.</summary>
    Detonated,

    /// <summary>Health reached zero after being disarmed; destroyed without detonating.</summary>
    DestroyedWithoutBlast,
}

/// <summary>A live Trigger 'Nade (<c>BP_WItem_StickyRemoteGrenade</c>) tracked on the raid server.</summary>
public sealed class RaidTriggerNade(
    int index,
    RoundShooter owner,
    Vector3D location,
    Rotator rotation,
    double placedAt,
    JumpMineBlast? blast = null,
    JumpMinePush? push = null,
    string technicalName = TriggerNadeDefaults.TechnicalName,
    double detonationDelaySeconds = TriggerNadeDefaults.DetonationDelaySeconds,
    double maxHealth = TriggerNadeDefaults.MaxHealth,
    bool friendlyFire = TriggerNadeDefaults.FriendlyFire,
    double disarmHoldDurationSeconds = TriggerNadeDefaults.DisarmHoldDurationSeconds)
{
    private readonly HashSet<string> _tags = new(StringComparer.Ordinal);

    /// <summary>Index in <see cref="WorldTriggerNades.All"/>.</summary>
    public int Index { get; } = index;

    /// <summary>Unique identifier of this thrown Trigger 'Nade so its damage and kills count together.</summary>
    public long ItemUseId { get; } = ItemUseIds.Next();

    /// <summary>Raider who placed or threw it.</summary>
    public RoundShooter Owner { get; } = owner;

    /// <summary>World location in centimetres.</summary>
    public Vector3D Location { get; } = location;

    /// <summary>Orientation.</summary>
    public Rotator Rotation { get; } = rotation;

    /// <summary>Raid world time (seconds) when it entered the world.</summary>
    public double PlacedAt { get; } = placedAt;

    /// <summary>Item technical name used for damage and quest credit.</summary>
    public string TechnicalName { get; } = technicalName;

    /// <summary>Blast definition used on detonation.</summary>
    public JumpMineBlast Blast { get; } = blast ?? TriggerNadeDefaults.Blast;

    /// <summary>Radial push definition used on detonation, if present.</summary>
    public JumpMinePush? Push { get; } = push;

    /// <summary>Delay in seconds from <c>WORLDITEM_RemoteUse</c> to <c>OnDetonationEnd</c>.</summary>
    public double DetonationDelaySeconds { get; } = detonationDelaySeconds;

    /// <summary>Maximum health of the world item.</summary>
    public double MaxHealth { get; } = maxHealth;

    /// <summary>Whether friendly fire can damage the grenade.</summary>
    public bool FriendlyFire { get; } = friendlyFire;

    /// <summary>Disarm interaction hold duration in seconds.</summary>
    public double DisarmHoldDurationSeconds { get; } = disarmHoldDurationSeconds;

    /// <summary>Remaining health.</summary>
    public double Health { get; internal set; } = maxHealth;

    /// <summary>Current lifecycle phase.</summary>
    public TriggerNadePhase Phase { get; internal set; } = TriggerNadePhase.Armed;

    /// <summary>Raid world time (seconds) when <c>OnDetonationEnd</c> is due, or null.</summary>
    public double? DetonateAt { get; internal set; }

    /// <summary>Raid world time (seconds) when the item was destroyed, or null while present.</summary>
    public double? DestroyedAt { get; internal set; }

    /// <summary>Active status tags.</summary>
    public IReadOnlySet<string> Tags => _tags;

    /// <summary>Whether the item has been destroyed (<c>bDestroyItem = true</c>).</summary>
    public bool Destroyed => Phase is TriggerNadePhase.Detonated or TriggerNadePhase.DestroyedWithoutBlast;

    /// <summary>Whether the item is disarmed.</summary>
    public bool IsDisarmed => _tags.Contains(TriggerNadeDefaults.DisarmedTag);

    /// <summary>Whether the item is exhausted.</summary>
    public bool IsExhausted => _tags.Contains(TriggerNadeDefaults.ExhaustedTag);

    /// <summary>Whether the item is dead.</summary>
    public bool IsDead => _tags.Contains(TriggerNadeDefaults.DeadTag);

    internal void AddTag(string tag) => _tags.Add(tag);
}

/// <summary>
/// Server-side simulation of Trigger 'Nade (<c>DA_Item_StickyRemoteGrenade</c> / <c>BP_WItem_StickyRemoteGrenade</c>):
/// models the verified <c>WORLDITEM_RemoteUse</c> -> <c>OnDetonationStart</c> (delay, adds
/// <c>WorldItem.Status.Exhausted</c>) -> <c>OnDetonationEnd</c> (destroys item) chain, disarm hold, and health.
/// </summary>
public sealed class WorldTriggerNades(Action<RaidTriggerNade> onDetonate)
{
    private readonly Action<RaidTriggerNade> _onDetonate = onDetonate ?? throw new ArgumentNullException(nameof(onDetonate));
    private readonly List<RaidTriggerNade> _all = [];

    /// <summary>Every Trigger 'Nade spawned in this raid.</summary>
    public IReadOnlyList<RaidTriggerNade> All => _all;

    /// <summary>Places a new armed Trigger 'Nade in the world from an extracted <see cref="ThrowableDefinition"/>.</summary>
    public RaidTriggerNade Place(RoundShooter owner, ThrowableDefinition definition, Vector3D location, Rotator rotation, double now)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(definition);
        RaidTriggerNade nade = new(
            _all.Count,
            owner,
            location,
            rotation,
            now,
            blast: definition.Blast,
            push: definition.Push,
            technicalName: definition.TechnicalName,
            detonationDelaySeconds: definition.FuseSeconds is > 0 ? definition.FuseSeconds.Value : TriggerNadeDefaults.DetonationDelaySeconds,
            maxHealth: definition.MaxHealth is > 0 ? definition.MaxHealth.Value : TriggerNadeDefaults.MaxHealth,
            friendlyFire: definition.FriendlyFire ?? TriggerNadeDefaults.FriendlyFire,
            disarmHoldDurationSeconds: definition.DisarmHoldDuration is > 0 ? definition.DisarmHoldDuration.Value : TriggerNadeDefaults.DisarmHoldDurationSeconds);
        _all.Add(nade);
        return nade;
    }

    /// <summary>Places a new armed Trigger 'Nade in the world.</summary>
    public RaidTriggerNade Place(RoundShooter owner, Vector3D location, Rotator rotation, double now, JumpMineBlast? blast = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        RaidTriggerNade nade = new(_all.Count, owner, location, rotation, now, blast);
        _all.Add(nade);
        return nade;
    }

    /// <summary>Fires <c>WORLDITEM_RemoteUse</c> on a single grenade.</summary>
    public bool RemoteUse(int index, double now)
    {
        RaidTriggerNade nade = _all[index];
        if (nade.Phase != TriggerNadePhase.Armed || nade.IsDisarmed || nade.IsExhausted)
        {
            return false;
        }

        nade.Phase = TriggerNadePhase.Detonating;
        nade.DetonateAt = now + nade.DetonationDelaySeconds;
        return true;
    }

    /// <summary>Fires <see cref="RemoteUse"/> for every armed grenade owned by <paramref name="ownerId"/>.</summary>
    public int RemoteUseAll(long ownerId, double now) =>
        Enumerable.Range(0, _all.Count).Count(i => _all[i].Owner.Id == ownerId && RemoteUse(i, now));

    /// <summary>Attempts to complete the disarm interaction.</summary>
    public bool Disarm(int index, double heldSeconds)
    {
        RaidTriggerNade nade = _all[index];
        if (nade.Destroyed || nade.IsDisarmed || nade.IsExhausted || !double.IsFinite(heldSeconds) || heldSeconds < nade.DisarmHoldDurationSeconds)
        {
            return false;
        }

        nade.AddTag(TriggerNadeDefaults.DisarmedTag);
        nade.Phase = TriggerNadePhase.Disarmed;
        nade.DetonateAt = null;
        return true;
    }

    /// <summary>Applies damage to a grenade.</summary>
    public bool Damage(int index, double amount, double now)
    {
        RaidTriggerNade nade = _all[index];
        if (nade.Destroyed || !double.IsFinite(amount) || amount <= 0)
        {
            return false;
        }

        nade.Health = Math.Max(0, nade.Health - amount);
        if (nade.Health > 0)
        {
            return false;
        }

        nade.AddTag(TriggerNadeDefaults.DeadTag);
        if (nade.IsExhausted)
        {
            return false;
        }

        if (nade.IsDisarmed)
        {
            nade.Phase = TriggerNadePhase.DestroyedWithoutBlast;
            nade.DestroyedAt = now;
            nade.DetonateAt = null;
            return true;
        }

        DetonateEnd(nade, now);
        return true;
    }

    /// <summary>Advances pending detonation delays to <paramref name="now"/>.</summary>
    public void Tick(double now)
    {
        foreach (RaidTriggerNade nade in _all)
        {
            if (nade.Phase != TriggerNadePhase.Detonating || nade.DetonateAt is not { } due || now < due)
            {
                continue;
            }

            if (nade.IsDisarmed)
            {
                nade.Phase = TriggerNadePhase.Disarmed;
                nade.DetonateAt = null;
                continue;
            }

            nade.AddTag(TriggerNadeDefaults.ExhaustedTag);
            DetonateEnd(nade, now);
        }
    }

    private void DetonateEnd(RaidTriggerNade nade, double now)
    {
        nade.Phase = TriggerNadePhase.Detonated;
        nade.DestroyedAt = now;
        nade.DetonateAt = null;
        _onDetonate(nade);
    }
}
