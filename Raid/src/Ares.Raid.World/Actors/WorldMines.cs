using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>What a mine does now.</summary>
public enum MinePhase
{
    /// <summary>It stands where it was put down; after a while it watches for who comes near.</summary>
    Standing,

    /// <summary>Somebody set it off: it jumps in a moment.</summary>
    Triggered,

    /// <summary>It jumped and flies.</summary>
    Flying,

    /// <summary>Somebody disarmed it: it is gone, and its item lies in its place.</summary>
    Disarmed,

    /// <summary>It burst.</summary>
    Burst,

    /// <summary>It was taken away for a newer one.</summary>
    Removed,
}

/// <summary>Sequential rocket volley schedule for a remote deployable trap such as the Firework Box.</summary>
/// <param name="RocketsToFire">Total number of rockets to launch once triggered.</param>
/// <param name="FirstRocketDelay">Seconds after triggering before the first rocket launches.</param>
/// <param name="DelayBetweenRockets">Seconds between consecutive rockets.</param>
/// <param name="ExplosiveRockets">How many rockets in the volley are explosive (remainder are visual).</param>
public sealed record TrapVolley(int RocketsToFire, double FirstRocketDelay, double DelayBetweenRockets, int ExplosiveRockets = 0);

/// <summary>A mine in the raid.</summary>
/// <param name="Index">Its index among the raid's mines.</param>
/// <param name="Mine">What it is.</param>
/// <param name="Owner">Who put it down, as they were then.</param>
/// <param name="Location">Where it is, in world centimetres.</param>
/// <param name="Rotation">How it stands.</param>
/// <param name="PlacedAt">Raid world time it was put down.</param>
/// <param name="Health">Damage it still takes before it goes off.</param>
public sealed record RaidMine(int Index, JumpMineDefinition Mine, RoundShooter Owner, Vector3D Location, Rotator Rotation, double PlacedAt, double Health) : IPutDown
{
    /// <summary>What it does now.</summary>
    public MinePhase Phase { get; init; }

    /// <summary>Unique identifier of this placed mine so its damage and kills count together.</summary>
    public long ItemUseId { get; init; } = ItemUseIds.Next();

    /// <summary>Raid world time its phase began.</summary>
    public double Since { get; init; } = PlacedAt;

    /// <summary>Its velocity, in centimetres per second.</summary>
    public Vector3D Velocity { get; init; }

    /// <summary>How long it has flown, in seconds.</summary>
    public double Flown { get; init; }

    /// <inheritdoc />
    public TakeBackHold? Hold { get; init; }

    /// <inheritdoc />
    public BunkerInteraction? TakingBack => WorldMines.Disarming;

    /// <inheritdoc />
    public Vector3D Prompt => new(0, 0, JumpMines.InteractionHeight);

    /// <inheritdoc />
    public CurrentInteractionState Interaction => Phase != MinePhase.Standing ? CurrentInteractionState.Disabled
        : Hold is not null ? CurrentInteractionState.Ongoing
        : CurrentInteractionState.Idle;

    /// <inheritdoc />
    public bool Gone => Phase is MinePhase.Disarmed or MinePhase.Burst or MinePhase.Removed;

    /// <summary>The stationary deployable trap definition when this entry is a health-triggered trap rather than a jump mine.</summary>
    public DeployableTrapDefinition? Trap { get; init; }

    /// <summary>Whether this entry is a stationary health-triggered deployable trap (does not proximity-trigger or jump).</summary>
    public bool IsStationary => Trap is not null;

    /// <summary>Whether this entry is a periodic emitter trap (arms after <c>ArmingTime</c> and pulses every <c>EffectApplicationInterval</c>).</summary>
    public bool IsEmitter => Trap is { ArmingTime: >= 0, EffectApplicationInterval: > 0 };

    /// <summary>Raid world time of the next emitter trap pulse; null for non-emitter devices.</summary>
    public double? NextPulseAt { get; init; }
    /// <summary>Optional sequential rocket volley schedule for remote/volley traps.</summary>
    public TrapVolley? Volley { get; init; }

    /// <summary>Number of rockets already launched by this trap's volley.</summary>
    public int RocketsFired { get; init; }

    /// <summary>Whether this stationary trap is actively launching a rocket volley.</summary>
    public bool IsFiring => Volley is not null && Phase == MinePhase.Triggered;

    /// <summary>The item's technical name.</summary>
    public string TechnicalName => Trap?.TechnicalName ?? Mine.TechnicalName;

    /// <summary>The actor class path spawned in the world.</summary>
    public string ActorClass => Trap?.ActorClass ?? Mine.ActorClass;

    /// <summary>Whether the owner's squad can damage this device.</summary>
    public bool FriendlyFire => Trap is not null ? (Trap.FriendlyFire ?? false) : Mine.Trigger.FriendlyFire;

    /// <summary>What the device does when it bursts.</summary>
    public JumpMineBurst BurstEffect => Trap is not null ? new JumpMineBurst(Trap.Blast, Trap.Push, Trap.Leaves) : Mine.Burst;
}

/// <summary>Somebody a mine may notice: a raider or an ARC.</summary>
/// <param name="Player">User id of the raider; null for an ARC.</param>
/// <param name="Centre">The middle of the body, in world centimetres.</param>
/// <param name="Radius">Radius of the upright capsule around it.</param>
/// <param name="HalfHeight">Half the capsule's height.</param>
/// <param name="Speed">How fast it moves, in cm/s.</param>
public readonly record struct MineVisitor(long? Player, Vector3D Centre, double Radius, double HalfHeight, double Speed);

/// <summary>
/// The mines raiders put down in a raid. A mine watches the sphere around it once it is armed. Whoever moves fast enough in
/// it, is no friend of its owner and is not behind a wall sets it off: a moment later it jumps away from the surface it stands
/// on, and bursts when its fuse ends or it hits something. Damage sets off a mine as well, armed or not. Used on the game loop
/// only.
/// </summary>
/// <param name="collision">The raid's collision; without, mines hit nothing in their flight.</param>
/// <param name="rules">The operator's rules.</param>
/// <param name="visitors">The raiders and ARCs in the raid that are not dead.</param>
/// <param name="friends">Whether a raider is on the side of a mine's owner: the owner or their squad.</param>
/// <param name="sees">Whether nothing stands between two points.</param>
/// <param name="burst">Applies what a mine does when it bursts.</param>
public sealed class WorldMines(CollisionWorld? collision, MineRules rules, Func<IReadOnlyList<MineVisitor>> visitors, Func<long, long, bool> friends,
    Func<Vector3D, Vector3D, bool> sees, Action<RaidMine> burst)
{
    // A mine jumps and bursts this far off the surface, so that the surface does not stop or shield it, in centimetres.
    private const double Clearance = 5;

    // The straight stretches of a flight, in seconds.
    private const double StepSeconds = 1.0 / 60;

    private readonly List<RaidMine> _mines = [];
    private readonly List<int> _live = [];

    /// <summary>Every mine of the raid by index, also those that are gone.</summary>
    public IReadOnlyList<RaidMine> All => _mines;

    /// <summary>Indices of the mines that are not gone, oldest first.</summary>
    public IReadOnlyList<int> Live => _live;

    /// <summary>A raider put a mine down.</summary>
    /// <param name="owner">The raider.</param>
    /// <param name="placed">The mine and its place.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>The mine.</returns>
    public RaidMine Place(RoundShooter owner, PlacedMine placed, double world)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(placed);
        // One that was set off runs its course, so the raid may have more than that for a moment.
        if (_live.Count >= rules.Most && OldestStanding() is { } oldest)
        {
            End(oldest, MinePhase.Removed, world);
        }

        RaidMine mine = new(_mines.Count, placed.Mine, owner, placed.Place.Location, placed.Place.Rotation, world, placed.Mine.Trigger.Health);
        _mines.Add(mine);
        _live.Add(mine.Index);
        return mine;
    }

    /// <summary>A raider put a stationary health-triggered deployable trap down.</summary>
    /// <param name="owner">The raider.</param>
    /// <param name="placed">The trap and its place.</param>
    /// <param name="world">Raid world time.</param>
    /// <param name="volley">Optional sequential rocket volley schedule (for remote traps such as the Firework Box).</param>
    /// <returns>The placed trap entry.</returns>
    public RaidMine PlaceTrap(RoundShooter owner, PlacedTrap placed, double world, TrapVolley? volley = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(placed);
        if (placed.Trap.MaxHealth is not { } maxHealth || !double.IsFinite(maxHealth) || maxHealth <= 0)
        {
            throw new ArgumentException($"Deployable trap {placed.Trap.TechnicalName} has no positive finite MaxHealth ({placed.Trap.MaxHealth}).", nameof(placed));
        }

        if (volley is { RocketsToFire: <= 0 })
        {
            throw new ArgumentException("Volley must fire at least one rocket.", nameof(volley));
        }

        if (_live.Count >= rules.Most && OldestStanding() is { } oldest)
        {
            End(oldest, MinePhase.Removed, world);
        }

        RaidMine trap = new(_mines.Count, null!, owner, placed.Place.Location, placed.Place.Rotation, world, placed.Trap.MaxHealth.Value)
        {
            Trap = placed.Trap,
            NextPulseAt = placed.Trap is { ArmingTime: { } arming, EffectApplicationInterval: > 0 } ? world + arming : null,
            Volley = volley,
        };
        _mines.Add(trap);
        _live.Add(trap.Index);
        return trap;
    }

    /// <summary>Lets the owner remotely trigger all of their standing stationary deployable traps.</summary>
    /// <param name="owner">User id of the trap owner.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>How many standing traps were triggered.</returns>
    public int TriggerRemote(long owner, double world)
    {
        int count = 0;
        foreach (int index in _live.ToArray())
        {
            RaidMine mine = _mines[index];
            if (!mine.IsStationary || mine.Phase != MinePhase.Standing || mine.Owner.Id != owner)
            {
                continue;
            }

            if (mine.Volley is not null)
            {
                Trigger(mine, world);
            }
            else
            {
                Burst(mine with { Location = Off(mine.Location, Up(mine)) }, world);
            }

            count++;
        }

        return count;
    }

    /// <summary>Lets the mines watch, jump, fly, fire volleys and burst up to a time.</summary>
    /// <param name="world">Raid world time.</param>
    public void Advance(double world)
    {
        if (_live.Count == 0)
        {
            return;
        }

        IReadOnlyList<MineVisitor> near = _live.Any(index => Looks(_mines[index], world)) ? visitors() : [];
        foreach (int index in _live.ToArray())
        {
            Pulse(_mines[index], world);
            if (_mines[index].IsFiring)
            {
                FireVolley(_mines[index], world);
                continue;
            }

            Watch(_mines[index], near, world);
            Jump(_mines[index], world);
            Fly(_mines[index], near, world);
        }
    }

    private void Pulse(RaidMine mine, double world)
    {
        if (mine.Phase != MinePhase.Standing || mine.Trap is not { EffectApplicationInterval: > 0 and var interval } trap || mine.NextPulseAt is not { } next)
        {
            return;
        }

        double selfDamage = trap.SelfDamagePerZap is > 0 ? trap.SelfDamagePerZap.Value : 0;
        while (mine.Phase == MinePhase.Standing && world >= next)
        {
            burst(mine);
            double remaining = selfDamage > 0 ? Math.Max(0, mine.Health - selfDamage) : mine.Health;
            next += interval;
            mine = mine with { Health = remaining, NextPulseAt = next };
            _mines[mine.Index] = mine;
            if (selfDamage <= 0 || remaining > 0)
            {
                continue;
            }

            End(mine, MinePhase.Removed, world);
            return;
        }
    }

    /// <summary>Somebody hit a mine. One that is out of health goes off.</summary>
    /// <param name="index">Index of the mine.</param>
    /// <param name="damage">The damage.</param>
    /// <param name="by">User id of the raider.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the mine took it.</returns>
    public bool Hit(int index, double damage, long by, double world)
    {
        RaidMine mine = _mines[index];
        if (mine.Phase != MinePhase.Standing || !double.IsFinite(damage) || damage <= 0 || (!mine.FriendlyFire && by != mine.Owner.Id && friends(mine.Owner.Id, by)))
        {
            return false;
        }

        RaidMine hurt = mine with { Health = Math.Max(0, mine.Health - damage) };
        _mines[index] = hurt;
        if (hurt.Health > 0)
        {
            return true;
        }

        if (hurt is { IsStationary: true, Volley: null })
        {
            Burst(hurt with { Location = Off(hurt.Location, Up(hurt)) }, world);
        }
        else
        {
            Trigger(hurt, world);
        }

        return true;
    }

    /// <summary>How a mine is disarmed.</summary>
    internal static BunkerInteraction Disarming { get; } = new(StandardInteractionType.Hold, JumpMineTrigger.DisarmDuration, 0, null);

    /// <summary>A raider starts to disarm a mine. One at a time can.</summary>
    /// <param name="index">Index of the mine.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Raid world time of the press.</param>
    /// <returns>Whether they are at it now.</returns>
    public bool Hold(int index, long player, double world)
    {
        if (_mines[index] is not { Interaction: CurrentInteractionState.Idle } mine)
        {
            return false;
        }

        _mines[index] = mine with { Hold = new TakeBackHold(player, world) };
        return true;
    }

    /// <summary>A raider lets go of the mine they were disarming: it stands as before, and anybody can start again.</summary>
    /// <param name="player">User id of the raider.</param>
    public void Release(long player)
    {
        foreach (int index in _live.Where(index => _mines[index].Hold?.Player == player))
        {
            _mines[index] = _mines[index] with { Hold = null };
        }
    }

    /// <summary>Somebody disarms a mine, which is then gone.</summary>
    /// <param name="index">Index of the mine.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether they disarmed it; false for one that went off, was disarmed before, or cannot be disarmed.</returns>
    public bool Disarm(int index, double world)
    {
        RaidMine mine = _mines[index];
        if (mine.Phase != MinePhase.Standing || (mine.IsStationary && !mine.IsEmitter))
        {
            return false;
        }

        End(mine, MinePhase.Disarmed, world);
        return true;
    }

    /// <summary>Takes away those that stand in an area.</summary>
    /// <param name="within">Whether a place is in it.</param>
    /// <param name="world">Raid world time.</param>
    public void Clear(Func<Vector3D, bool> within, double world)
    {
        foreach (RaidMine mine in (RaidMine[])[.. _live.Select(index => _mines[index]).Where(mine => within(mine.Location))])
        {
            End(mine, MinePhase.Removed, world);
        }
    }

    // Whether it matters to a mine who is near it: it watches, or flies, maybe from this tick on.
    private static bool Looks(RaidMine mine, double world) => !mine.IsStationary && (Armed(mine, world) || mine.Phase is MinePhase.Triggered or MinePhase.Flying);

    private static bool Armed(RaidMine mine, double world) => mine is { IsStationary: false, Phase: MinePhase.Standing } && world >= mine.PlacedAt + mine.Mine.Trigger.ArmDelay;

    private void Watch(RaidMine mine, IReadOnlyList<MineVisitor> near, double world)
    {
        if (Armed(mine, world) && near.Any(visitor => Notices(mine, visitor)))
        {
            Trigger(mine, world);
        }
    }

    private bool Notices(RaidMine mine, MineVisitor visitor) =>
        visitor.Speed >= mine.Mine.Trigger.Speed
        && Distance(mine.Location, visitor) <= mine.Mine.Trigger.Radius
        && (visitor.Player is not { } player || !friends(mine.Owner.Id, player))
        && sees(Off(mine.Location, Up(mine)), visitor.Centre);

    private void Trigger(RaidMine mine, double world) => _mines[mine.Index] = mine with { Phase = MinePhase.Triggered, Since = world, Hold = null };

    // Launches rockets of a triggered stationary trap one after the other until the volley completes.
    private void FireVolley(RaidMine mine, double world)
    {
        if (mine.Volley is not { } volley)
        {
            return;
        }

        int fired = mine.RocketsFired;
        while (fired < volley.RocketsToFire)
        {
            double due = mine.Since + volley.FirstRocketDelay + (fired * volley.DelayBetweenRockets);
            if (world < due)
            {
                break;
            }

            fired++;
            RaidMine shot = mine with
            {
                RocketsFired = fired,
                Location = Off(mine.Location, Up(mine)),
            };
            if (fired >= volley.RocketsToFire)
            {
                Burst(shot, due);
                return;
            }

            _mines[mine.Index] = mine with { RocketsFired = fired };
            mine = _mines[mine.Index];
            burst(shot with { Phase = MinePhase.Burst, Since = due });
        }
    }

    private void Jump(RaidMine mine, double world)
    {
        if (mine.IsStationary)
        {
            return;
        }

        double at = mine.Since + mine.Mine.Trigger.JumpDelay;
        if (mine.Phase == MinePhase.Triggered && world >= at)
        {
            _mines[mine.Index] = mine with
            {
                Phase = MinePhase.Flying,
                Since = at,
                Location = Off(mine.Location, Up(mine)),
                Velocity = (Up(mine) * mine.Mine.Trigger.JumpSpeed).ToVector3D(),
            };
        }
    }

    // A mine flies as a body its surroundings slow down, until its fuse ends or something is in its way.
    private void Fly(RaidMine mine, IReadOnlyList<MineVisitor> near, double world)
    {
        if (mine.Phase != MinePhase.Flying)
        {
            return;
        }

        double fuse = mine.Mine.Trigger.Fuse;
        double until = Math.Min(world - mine.Since, fuse);
        while (mine.Flown < until)
        {
            double step = Math.Min(StepSeconds, until - mine.Flown);
            Double3 velocity = (Double3.From(mine.Velocity) + new Double3(0, 0, ArcHoverTuning.GravityZ * step)) * Math.Max(0, 1 - (rules.JumpSlowing * step));
            Vector3D to = (Double3.From(mine.Location) + (velocity * step)).ToVector3D();
            if (InTheWay(mine.Location, to, near) is { } point)
            {
                mine = mine with { Location = point, Velocity = velocity.ToVector3D() };
                Burst(mine, mine.Since + mine.Flown);
                return;
            }

            mine = mine with { Location = to, Velocity = velocity.ToVector3D(), Flown = mine.Flown + step };
        }

        _mines[mine.Index] = mine;
        if (mine.Flown >= fuse)
        {
            Burst(mine, mine.Since + fuse);
        }
    }

    // Where a stretch of a flight ends early: at the first body, or just off the first surface.
    private Vector3D? InTheWay(Vector3D from, Vector3D to, IReadOnlyList<MineVisitor> near)
    {
        double nearest = double.PositiveInfinity;
        Vector3D? end = null;
        Double3 path = Double3.From(to) - Double3.From(from);
        if (path.LengthSquared() > 0 && collision?.Raycast(from, path.ToVector3(), path.Length(), ArcWeaponDefaults.BulletTraceChannel, CollisionComplexity.Complex) is { } wall)
        {
            nearest = wall.Distance;
            end = Off(wall.Point, Double3.From(wall.Normal));
        }

        foreach (MineVisitor visitor in near)
        {
            if (ArcGunnery.CapsuleEntry(from, to, visitor.Centre, visitor.Radius, visitor.HalfHeight) is not { } entry || ArcRoutes.Distance(from, entry.Point) >= nearest)
            {
                continue;
            }

            nearest = ArcRoutes.Distance(from, entry.Point);
            end = entry.Point;
        }

        return end;
    }

    private void Burst(RaidMine mine, double world)
    {
        End(mine, MinePhase.Burst, world);
        burst(_mines[mine.Index]);
    }

    private void End(RaidMine mine, MinePhase phase, double world)
    {
        _mines[mine.Index] = mine with { Phase = phase, Since = world, Hold = null };
        _live.Remove(mine.Index);
    }

    private RaidMine? OldestStanding() => _live.Select(index => _mines[index]).FirstOrDefault(mine => mine.Phase == MinePhase.Standing);

    private static Double3 Up(RaidMine mine) => Double3.From(mine.Rotation.Rotate(new Vector3D(0, 0, 1)));

    // The point just off a surface.
    private static Vector3D Off(Vector3D point, Double3 normal) => (Double3.From(point) + (normal * Clearance)).ToVector3D();

    // Distance from a point to somebody's capsule, 0 inside it.
    internal static double Distance(Vector3D from, MineVisitor visitor)
    {
        double half = Math.Max(visitor.HalfHeight - visitor.Radius, 0);
        Vector3D nearest = visitor.Centre with { Z = Math.Clamp(from.Z, visitor.Centre.Z - half, visitor.Centre.Z + half) };
        return Math.Max(ArcRoutes.Distance(from, nearest) - visitor.Radius, 0);
    }
}
