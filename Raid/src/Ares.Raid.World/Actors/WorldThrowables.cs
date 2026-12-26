using Ares.Common.Game.Players;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>What triggers a thrown item to detonate.</summary>
public enum ThrowableTrigger
{
    /// <summary>Counts its fuse from when it was thrown.</summary>
    Fuse,

    /// <summary>Detonates on first surface contact (or at <see cref="ThrowableSpec.FuseSeconds"/> if it never hits).</summary>
    Impact,

    /// <summary>Attaches on first surface contact and counts <see cref="ThrowableSpec.DetonationDelaySeconds"/> from impact.</summary>
    Sticky,

    /// <summary>Attaches on first surface contact, arms itself, and waits for manual detonation.</summary>
    Remote,
}

/// <summary>What a thrown item does now.</summary>
public enum ThrowablePhase
{
    /// <summary>It flies or bounces through the level.</summary>
    Flying,

    /// <summary>It stopped bouncing against a surface and waits for its fuse or lifetime.</summary>
    Resting,

    /// <summary>It attached to a surface and waits for its post-impact delay, a manual trigger, or its lifetime.</summary>
    Attached,

    /// <summary>It detonated.</summary>
    Detonated,

    /// <summary>It is gone without detonating: expired or evicted for a newer throw.</summary>
    Removed,
}

/// <summary>Parameters of a throwable's flight, trigger mode, blast, and detonation.</summary>
/// <param name="TechnicalName">The item's technical name (e.g. <c>DA_Item_HEGrenade</c>).</param>
/// <param name="AssetId">The item's asset id.</param>
/// <param name="Trigger">How the throwable detonates.</param>
/// <param name="FuseSeconds">Seconds after throw until it detonates (or safety fuse for impact/sticky); null if none.</param>
/// <param name="DetonationDelaySeconds">Seconds after impact/attach until a <see cref="ThrowableTrigger.Sticky"/> item detonates.</param>
/// <param name="BlastRadius">Blast radius in centimetres (0 if it has no blast).</param>
/// <param name="Damage">Blast damage (0 if it deals no direct damage).</param>
/// <param name="Radius">Sphere collision radius in centimetres; null uses <c>throwables.json</c>.</param>
/// <param name="Bounciness">Share of normal speed reflected on bounce (0..1); null uses <c>throwables.json</c>.</param>
/// <param name="Friction">Tangential friction applied on bounce; null uses <c>throwables.json</c>.</param>
/// <param name="MaxLifetimeSeconds">Optional seconds after throw before a non-detonating item is removed.</param>
public sealed record ThrowableSpec(
    string TechnicalName,
    long AssetId,
    ThrowableTrigger Trigger,
    double? FuseSeconds,
    double? DetonationDelaySeconds = null,
    double BlastRadius = 0,
    double Damage = 0,
    double? Radius = null,
    double? Bounciness = null,
    double? Friction = null,
    double? MaxLifetimeSeconds = null)
{
    /// <summary>Builds a <see cref="ThrowableSpec"/> from an extracted <see cref="ThrowableDefinition"/>.</summary>
    /// <param name="definition">The extracted throwable definition.</param>
    /// <param name="trigger">Optional explicit trigger mode; defaults to <see cref="ThrowableTrigger.Remote"/> when <see cref="ThrowableDefinition.RemoteTrigger"/> is true, otherwise <see cref="ThrowableTrigger.Fuse"/>.</param>
    /// <returns>The throwable spec populated from the extracted definition.</returns>
    public static ThrowableSpec FromDefinition(ThrowableDefinition definition, ThrowableTrigger? trigger = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ThrowableTrigger mode = trigger ?? (definition.RemoteTrigger ? ThrowableTrigger.Remote : ThrowableTrigger.Fuse);
        return new ThrowableSpec(
            definition.TechnicalName,
            definition.AssetId,
            mode,
            mode == ThrowableTrigger.Remote ? null : definition.FuseSeconds,
            BlastRadius: definition.Blast?.Area.Radius ?? 0,
            Damage: definition.Blast?.Damage?.Amount ?? 0);
    }
}

/// <summary>A throwable item thrown into a raid.</summary>
/// <param name="Index">Its index among the raid's throwables.</param>
/// <param name="Spec">Its flight and fuse parameters.</param>
/// <param name="Owner">Who threw it, as they were then.</param>
/// <param name="Location">Where it is, in world centimetres.</param>
/// <param name="Velocity">Its velocity, in centimetres per second.</param>
/// <param name="ThrownAt">Raid world time it was thrown.</param>
public sealed record RaidThrowable(int Index, ThrowableSpec Spec, RoundShooter Owner, Vector3D Location, Vector3D Velocity, double ThrownAt)
{
    /// <summary>What it does now.</summary>
    public ThrowablePhase Phase { get; init; } = ThrowablePhase.Flying;

    /// <summary>Raid world time its phase began.</summary>
    public double Since { get; init; } = ThrownAt;

    /// <summary>Whether it has hit at least one surface.</summary>
    public bool Impacted { get; init; }

    /// <summary>Raid world time of its first surface contact, if it has hit one.</summary>
    public double? ImpactedAt { get; init; }

    /// <summary>Whether it attached to the surface it hit.</summary>
    public bool Attached { get; init; }

    /// <summary>Whether a <see cref="ThrowableTrigger.Remote"/> item is armed and waiting for the player to trigger it.</summary>
    public bool Armed { get; init; }

    /// <summary>Whether it is gone.</summary>
    public bool Gone => Phase is ThrowablePhase.Detonated or ThrowablePhase.Removed;
}

/// <summary>
/// Tracks thrown items (grenades and other throwables) through fixed-step ballistic flight, bouncing, fuse countdown,
/// impact detonation, sticky attachment with post-impact delay, remote arming and manual detonation, and lifetime expiry.
/// Used on the game loop only.
/// </summary>
/// <param name="collision">The raid's collision; without, throwables hit nothing in flight.</param>
/// <param name="rules">Fallback physics and live limit loaded from <c>throwables.json</c>.</param>
/// <param name="detonated">Called once when a throwable detonates.</param>
public sealed class WorldThrowables(CollisionWorld? collision, ThrowableRules rules, Action<RaidThrowable> detonated)
{
    private const double RestSpeed = 25;

    private readonly ThrowableRules _rules = rules ?? throw new ArgumentNullException(nameof(rules));
    private readonly Action<RaidThrowable> _detonated = detonated ?? throw new ArgumentNullException(nameof(detonated));
    private readonly List<RaidThrowable> _items = [];
    private readonly List<int> _live = [];
    private readonly Dictionary<int, Entry> _entries = [];

    /// <summary>Every throwable of the raid by index, including those that are gone.</summary>
    public IReadOnlyList<RaidThrowable> All => _items;

    /// <summary>Indices of throwables that are not gone, oldest first.</summary>
    public IReadOnlyList<int> Live => _live;

    /// <summary>Throws a new item into the raid.</summary>
    /// <param name="owner">The raider who threw it.</param>
    /// <param name="spec">Its flight and fuse parameters.</param>
    /// <param name="location">Starting position, in world centimetres.</param>
    /// <param name="velocity">Initial velocity, in centimetres per second.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>The created throwable.</returns>
    public RaidThrowable Throw(RoundShooter owner, ThrowableSpec spec, Vector3D location, Vector3D velocity, double world)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(spec);
        if (_live.Count >= _rules.MaxLive)
        {
            End(_live[0], ThrowablePhase.Removed, world);
        }

        double radius = spec.Radius ?? _rules.Radius;
        int index = _items.Count;
        RaidThrowable item = new(index, spec, owner, location, velocity, world);
        _items.Add(item);
        _live.Add(index);
        _entries[index] = new Entry(new BouncingBall(location, velocity, radius, collision), world);
        return item;
    }

    /// <summary>Manually detonates a live throwable (for remote-detonated items).</summary>
    /// <param name="index">The throwable's index.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether it was live and detonated now.</returns>
    public bool Detonate(int index, double world)
    {
        if (index < 0 || index >= _items.Count || _items[index].Gone)
        {
            return false;
        }

        End(index, ThrowablePhase.Detonated, world);
        return true;
    }

    /// <summary>Advances every live throwable to <paramref name="world"/>.</summary>
    /// <param name="world">Raid world time.</param>
    public void Advance(double world)
    {
        for (int i = 0; i < _live.Count;)
        {
            int index = _live[i];
            AdvanceOne(index, world);
            if (_items[index].Gone)
            {
                continue;
            }

            i++;
        }
    }

    private void AdvanceOne(int index, double world)
    {
        RaidThrowable item = _items[index];
        ThrowableSpec spec = item.Spec;
        if (item.Phase == ThrowablePhase.Flying && _entries.TryGetValue(index, out Entry? entry))
        {
            double bounciness = spec.Bounciness ?? _rules.Bounciness;
            double friction = spec.Friction ?? _rules.Friction;
            double stepLimit = spec.FuseSeconds is { } fuse && spec.Trigger != ThrowableTrigger.Remote
                ? Math.Min(world, item.ThrownAt + fuse)
                : world;
            int steps = BouncingBall.Steps(Math.Max(0, stepLimit - entry.SteppedAt));
            bool impacted = item.Impacted;
            double? impactedAt = item.ImpactedAt;
            bool attached = item.Attached;
            bool armed = item.Armed;
            bool detonateNow = false;
            bool stopped = false;
            for (int step = 0; step < steps; step++)
            {
                entry.SteppedAt += BouncingBall.StepSeconds;
                stopped = entry.Ball.Step(normal =>
                {
                    if (!impacted)
                    {
                        impacted = true;
                        impactedAt = entry.SteppedAt;
                    }

                    switch (spec.Trigger)
                    {
                        case ThrowableTrigger.Impact:
                            detonateNow = true;
                            return null;
                        case ThrowableTrigger.Sticky:
                            attached = true;
                            return null;
                        case ThrowableTrigger.Remote:
                            attached = true;
                            armed = true;
                            return null;
                        default:
                            break;
                    }

                    Vector3D bounced = BouncingBall.Bounced(entry.Ball.Velocity, normal, bounciness, friction);
                    return ArcRoutes.Distance(bounced, default) < RestSpeed ? null : bounced;
                });

                if (detonateNow || stopped)
                {
                    break;
                }
            }

            ThrowablePhase nextPhase = stopped
                ? (attached ? ThrowablePhase.Attached : ThrowablePhase.Resting)
                : item.Phase;
            item = item with
            {
                Location = entry.Ball.Location,
                Velocity = stopped ? default : entry.Ball.Velocity,
                Impacted = impacted,
                ImpactedAt = impactedAt,
                Attached = attached,
                Armed = armed,
                Phase = nextPhase,
                Since = stopped ? entry.SteppedAt : item.Since,
            };
            _items[index] = item;

            if (detonateNow)
            {
                End(index, ThrowablePhase.Detonated, entry.SteppedAt);
                return;
            }
        }

        if (spec.Trigger == ThrowableTrigger.Sticky
            && item.ImpactedAt is { } stuckAt
            && spec.DetonationDelaySeconds is { } delay
            && world >= stuckAt + delay)
        {
            End(index, ThrowablePhase.Detonated, stuckAt + delay);
            return;
        }

        if (spec.Trigger != ThrowableTrigger.Remote
            && spec.FuseSeconds is { } fuseSeconds
            && world >= item.ThrownAt + fuseSeconds)
        {
            End(index, ThrowablePhase.Detonated, item.ThrownAt + fuseSeconds);
            return;
        }

        if (spec.MaxLifetimeSeconds is { } maxLife && world >= item.ThrownAt + maxLife)
        {
            End(index, ThrowablePhase.Removed, item.ThrownAt + maxLife);
        }
    }

    private void End(int index, ThrowablePhase phase, double world)
    {
        RaidThrowable ended = _items[index] with { Phase = phase, Since = world, Velocity = default };
        _items[index] = ended;
        _live.Remove(index);
        _entries.Remove(index);
        if (phase == ThrowablePhase.Detonated)
        {
            _detonated(ended);
        }
    }

    private sealed class Entry(BouncingBall ball, double steppedAt)
    {
        public BouncingBall Ball { get; } = ball;

        public double SteppedAt { get; set; } = steppedAt;
    }
}
