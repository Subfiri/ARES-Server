using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Actors;

/// <summary>What a thrown item does now.</summary>
public enum ThrowablePhase
{
    /// <summary>It flies or bounces through the level.</summary>
    Flying,

    /// <summary>It stopped against a surface and waits for its fuse, a manual trigger, or its lifetime.</summary>
    Resting,

    /// <summary>It detonated.</summary>
    Detonated,

    /// <summary>It is gone without detonating: expired or evicted for a newer throw.</summary>
    Removed,
}

/// <summary>Parameters of a throwable's flight, fuse, and detonation.</summary>
/// <param name="TechnicalName">The item's technical name (e.g. <c>DA_Item_HEGrenade</c>).</param>
/// <param name="AssetId">The item's asset id.</param>
/// <param name="FuseSeconds">Seconds after throw until it detonates; null if it has no timed fuse.</param>
/// <param name="DetonateOnImpact">Whether the first surface contact detonates it immediately.</param>
/// <param name="Radius">Sphere collision radius, in centimetres.</param>
/// <param name="Bounciness">Share of normal speed reflected on bounce (0..1).</param>
/// <param name="Friction">Tangential friction applied on bounce.</param>
/// <param name="MaxLifetimeSeconds">Optional seconds after throw before a non-detonating item is removed.</param>
public sealed record ThrowableSpec(
    string TechnicalName,
    long AssetId,
    double? FuseSeconds,
    bool DetonateOnImpact,
    double Radius = 10,
    double Bounciness = 0.4,
    double Friction = 0.3,
    double? MaxLifetimeSeconds = null);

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

    /// <summary>Whether it is gone.</summary>
    public bool Gone => Phase is ThrowablePhase.Detonated or ThrowablePhase.Removed;
}

/// <summary>
/// Tracks thrown items (grenades and other throwables) through fixed-step ballistic flight, bouncing, fuse countdown,
/// impact detonation, manual detonation, and lifetime expiry. Used on the game loop only.
/// </summary>
/// <param name="collision">The raid's collision; without, throwables hit nothing in flight.</param>
/// <param name="detonated">Called once when a throwable detonates.</param>
/// <param name="maxLive">Maximum number of live throwables before the oldest is evicted.</param>
public sealed class WorldThrowables(CollisionWorld? collision, Action<RaidThrowable> detonated, int maxLive = 64)
{
    private const double RestSpeed = 25;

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
        if (_live.Count >= maxLive)
        {
            End(_live[0], ThrowablePhase.Removed, world);
        }

        int index = _items.Count;
        RaidThrowable item = new(index, spec, owner, location, velocity, world);
        _items.Add(item);
        _live.Add(index);
        _entries[index] = new Entry(new BouncingBall(location, velocity, spec.Radius, collision), world);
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
        if (item.Phase == ThrowablePhase.Flying && _entries.TryGetValue(index, out Entry? entry))
        {
            ThrowableSpec spec = item.Spec;
            double stepLimit = spec.FuseSeconds is { } fuse ? Math.Min(world, item.ThrownAt + fuse) : world;
            int steps = BouncingBall.Steps(Math.Max(0, stepLimit - entry.SteppedAt));
            bool impacted = item.Impacted;
            bool detonateNow = false;
            bool rested = false;
            for (int step = 0; step < steps; step++)
            {
                entry.SteppedAt += BouncingBall.StepSeconds;
                rested = entry.Ball.Step(normal =>
                {
                    impacted = true;
                    if (spec.DetonateOnImpact)
                    {
                        detonateNow = true;
                        return null;
                    }

                    Vector3D bounced = BouncingBall.Bounced(entry.Ball.Velocity, normal, spec.Bounciness, spec.Friction);
                    return ArcRoutes.Distance(bounced, default) < RestSpeed ? null : bounced;
                });

                if (detonateNow || rested)
                {
                    break;
                }
            }

            item = item with
            {
                Location = entry.Ball.Location,
                Velocity = rested ? default : entry.Ball.Velocity,
                Impacted = impacted,
                Phase = rested ? ThrowablePhase.Resting : item.Phase,
                Since = rested ? entry.SteppedAt : item.Since,
            };
            _items[index] = item;

            if (detonateNow)
            {
                End(index, ThrowablePhase.Detonated, entry.SteppedAt);
                return;
            }
        }

        if (item.Spec.FuseSeconds is { } fuseSeconds && world >= item.ThrownAt + fuseSeconds)
        {
            End(index, ThrowablePhase.Detonated, item.ThrownAt + fuseSeconds);
            return;
        }

        if (item.Spec.MaxLifetimeSeconds is { } maxLife && world >= item.ThrownAt + maxLife)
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
