using System.Collections.Immutable;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>What a trap does now.</summary>
public enum TrapPhase
{
    /// <summary>It stands where it was put down and does what it is for.</summary>
    Standing,

    /// <summary>Its owner used the remote: it fires.</summary>
    Triggered,

    /// <summary>It ran out of health and breaks in a moment.</summary>
    Broken,

    /// <summary>Somebody disarmed it, and it folds.</summary>
    Folding,

    /// <summary>It went off and is gone in a moment.</summary>
    Spent,

    /// <summary>It is gone.</summary>
    Gone,
}

/// <summary>What a trap does to the raid around it.</summary>
public enum TrapEffect
{
    /// <summary>ARCs hear it.</summary>
    Noise,

    /// <summary>It fires a flare.</summary>
    Flare,

    /// <summary>It gives a shock at a place.</summary>
    Shock,

    /// <summary>It goes off, with all it does then.</summary>
    Burst,

    /// <summary>The wave of its explosion throws raiders over.</summary>
    Wave,

    /// <summary>It was taken back: its item lies in its place.</summary>
    TakenBack,
}

/// <summary>Something clients that have a trap are told once.</summary>
/// <param name="Function">The multicast call.</param>
/// <param name="Values">Its parameters.</param>
public sealed record TrapCall(string Function, IReadOnlyDictionary<string, object?> Values);

/// <summary>A trap, a flag or a box in the raid.</summary>
/// <param name="Index">Its index among the raid's traps.</param>
/// <param name="Kind">What it does.</param>
/// <param name="Trap">What it is; for remains, what they are left of.</param>
/// <param name="Owner">Who put it down, as they were then.</param>
/// <param name="Location">Where it is, in world centimetres.</param>
/// <param name="Rotation">How it stands.</param>
/// <param name="PlacedAt">Raid world time it was put down.</param>
/// <param name="Health">Damage it still takes; null for one that nothing breaks.</param>
public sealed record RaidTrap(int Index, TrapKind Kind, DeployableTrapDefinition Trap, RoundShooter Owner, Vector3D Location, Rotator Rotation, double PlacedAt, double? Health) : IPutDown
{
    /// <summary>What it does now.</summary>
    public TrapPhase Phase { get; init; }

    /// <summary>Unique identifier of this placed trap so its damage and kills count together.</summary>
    public long ItemUseId { get; init; } = ItemUseIds.Next();

    /// <summary>Whether it is a Noisemaker that rings.</summary>
    public bool Rings { get; init; }

    /// <summary>How long the laser of a grenade trap is, in centimetres; null while it is not on.</summary>
    public double? Laser { get; init; }

    /// <summary>What clients that had it when it happened were told, oldest first.</summary>
    public ImmutableList<TrapCall> Calls { get; init; } = [];

    /// <summary>The raider who disarmed it; null for nobody.</summary>
    public long? DisarmedBy { get; init; }

    /// <summary>Whether it was destroyed rather than taken back, for clients to show that.</summary>
    public bool Destroyed { get; init; }

    /// <summary>Raid world time of the next thing it does in its phase.</summary>
    internal double Due { get; init; }

    /// <summary>Raid world time a Noisemaker last noticed somebody.</summary>
    internal double NoticedAt { get; init; }

    /// <summary>Raid world time a Noisemaker that rings is heard by ARCs again.</summary>
    internal double HeardAt { get; init; }

    /// <summary>Whether somebody was near the laser of a grenade trap when it was measured last.</summary>
    internal bool Crowded { get; init; }

    /// <summary>How many rockets a box still launches.</summary>
    internal int Rockets { get; init; }

    /// <inheritdoc />
    public bool Gone => Phase == TrapPhase.Gone;

    /// <summary>Class path of its actor.</summary>
    public string ActorClass => Kind == TrapKind.Remains && DeployedTraps.KindOf(Trap.ActorClass) is { } from ? DeployedTraps.Remains[from] : Trap.ActorClass;

    /// <inheritdoc />
    public BunkerInteraction? TakingBack => Kind == TrapKind.Remains ? null : Trap.Disarm?.Interaction;

    /// <inheritdoc />
    public Vector3D Prompt => Trap.Disarm?.Prompt ?? default;

    /// <inheritdoc />
    /// <remarks>Whatever happens to the trap ends the hold.</remarks>
    public TakeBackHold? Hold
    {
        get => Phase == TrapPhase.Standing ? field : null;
        init;
    }

    /// <inheritdoc />
    public CurrentInteractionState Interaction => (Phase, Hold, TakingBack) switch
    {
        (TrapPhase.Folding, _, _) => CurrentInteractionState.SuccessDisabled,
        (not TrapPhase.Standing, _, _) or (_, _, null) => CurrentInteractionState.Disabled,
        (_, null, _) => CurrentInteractionState.Idle,
        _ => CurrentInteractionState.Ongoing,
    };
}

/// <summary>The raid around the traps.</summary>
public interface ITrapSurroundings
{
    /// <summary>The raiders and ARCs that are not dead and of whom something is near a place.</summary>
    /// <param name="place">The place, in world centimetres.</param>
    /// <param name="reach">How near, in centimetres.</param>
    /// <param name="arcs">Whether ARCs matter.</param>
    /// <returns>The nearest part of each.</returns>
    IReadOnlyList<MineVisitor> Near(Vector3D place, double reach, bool arcs);

    /// <summary>Whether a raider is on the side of a trap's owner: the owner or their squad.</summary>
    /// <param name="owner">User id of the owner.</param>
    /// <param name="other">User id of the raider.</param>
    /// <returns>Whether they are.</returns>
    bool AreFriends(long owner, long other);

    /// <summary>Whether nothing stands between two points.</summary>
    /// <param name="from">One point.</param>
    /// <param name="to">The other.</param>
    /// <returns>Whether that is so.</returns>
    bool Sees(Vector3D from, Vector3D to);

    /// <summary>How far a laser goes until something is in its way: the world, a door, a raider or an ARC.</summary>
    /// <param name="from">Where it starts.</param>
    /// <param name="way">Its direction, of length one.</param>
    /// <param name="longest">The longest it can be, in centimetres.</param>
    /// <returns>Its length.</returns>
    double LaserLength(Vector3D from, Vector3D way, double longest);

    /// <summary>A trap does something to the raid.</summary>
    /// <param name="trap">The trap.</param>
    /// <param name="effect">What it does.</param>
    /// <param name="place">Where, in world centimetres.</param>
    /// <param name="world">Raid world time.</param>
    void Take(RaidTrap trap, TrapEffect effect, Vector3D place, double world);
}

/// <summary>
/// The traps, flags and boxes raiders put down in a raid, other than mines. What each kind does is told by <see cref="TrapKind"/>.
/// Used on the game loop only.
/// </summary>
/// <param name="most">Most of them in a raid at once: one more takes the oldest away.</param>
/// <param name="raid">The raid around them.</param>
/// <param name="random">What the pauses of fireworks and their looks are drawn from.</param>
public sealed class WorldTraps(int most, ITrapSurroundings raid, Random random)
{
    // The largest number the place of a shock is told in, on each axis.
    private const double ShockSteps = 127;

    private readonly List<RaidTrap> _traps = [];
    private readonly List<int> _live = [];

    /// <summary>Whether a trap does what the game's does, so that raiders can put it down; the others stay in their stack.</summary>
    /// <param name="trap">The trap.</param>
    /// <param name="grenade">The grenade in it; null for none the raid knows.</param>
    /// <returns>Whether it does: a grenade trap once its grenade can be thrown too.</returns>
    public static bool IsSupported(DeployableTrapDefinition trap, ThrowableDefinition? grenade)
    {
        ArgumentNullException.ThrowIfNull(trap);
        return DeployedTraps.KindOf(trap.ActorClass) is { } kind && (kind != TrapKind.Grenade || (grenade is not null && WorldGrenades.IsSupported(grenade)));
    }

    /// <summary>Every trap of the raid by index, also those that are gone.</summary>
    public IReadOnlyList<RaidTrap> All => _traps;

    /// <summary>Indices of the traps that are not gone, oldest first.</summary>
    public IReadOnlyList<int> Live => _live;

    /// <summary>A raider put a trap down.</summary>
    /// <param name="owner">The raider.</param>
    /// <param name="trap">What it is.</param>
    /// <param name="kind">What it does.</param>
    /// <param name="location">Where it stands, in world centimetres.</param>
    /// <param name="rotation">How it stands.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>The trap.</returns>
    public RaidTrap Place(RoundShooter owner, DeployableTrapDefinition trap, TrapKind kind, Vector3D location, Rotator rotation, double world)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(trap);
        // One that was set off runs its course, so the raid may have more than that for a moment. Remains go first.
        if (_live.Count >= most)
        {
            RaidTrap[] standing = [.. _live.Select(index => _traps[index]).Where(old => old.Phase == TrapPhase.Standing)];
            if ((standing.FirstOrDefault(old => old.Kind == TrapKind.Remains) ?? standing.FirstOrDefault()) is { } oldest)
            {
                End(oldest);
            }
        }

        RaidTrap placed = new(_traps.Count, kind, trap, owner, location, rotation, world, kind == TrapKind.Remains ? null : trap.MaxHealth)
        {
            Due = world + kind switch
            {
                TrapKind.Noisemaker => 0,
                TrapKind.SurgeCoil => SurgeCoils.ArmDelay,
                TrapKind.Deadline => Deadlines.Fuse,
                TrapKind.Grenade => GrenadeTraps.ArmDelay,
                _ => double.PositiveInfinity,
            },
        };
        _traps.Add(placed);
        _live.Add(placed.Index);
        return placed;
    }

    /// <summary>Lets the traps do what they do up to a time.</summary>
    /// <param name="world">Raid world time.</param>
    public void Advance(double world)
    {
        // Most ticks nothing is due, which costs a look at each trap. What one does may end others.
        if (!_live.Exists(index => world >= _traps[index].Due))
        {
            return;
        }

        foreach (int index in _live.ToArray())
        {
            RaidTrap trap = _traps[index];
            if (world < trap.Due)
            {
                continue;
            }

            switch (trap.Phase)
            {
                case TrapPhase.Standing:
                    Stand(trap, world);
                    break;
                case TrapPhase.Triggered:
                    Fire(trap, world);
                    break;
                case TrapPhase.Broken:
                    Break(trap, world);
                    break;
                case TrapPhase.Folding:
                    TakeBack(trap, world);
                    break;
                case TrapPhase.Spent:
                    Vanish(trap, world);
                    break;
                case TrapPhase.Gone:
                default:
                    break;
            }
        }
    }

    /// <summary>Whether a raider has a trap of a kind of item that waits for its remote.</summary>
    /// <param name="owner">User id of the raider.</param>
    /// <param name="item">Technical name of the item.</param>
    /// <returns>Whether they have.</returns>
    public bool Waits(long owner, string item) => Waiting(owner, item).Any();

    /// <summary>A raider uses the remote of an item: every one of theirs that waits for it fires.</summary>
    /// <param name="owner">User id of the raider.</param>
    /// <param name="item">Technical name of the item.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>How many there were.</returns>
    public int Trigger(long owner, string item, double world)
    {
        RaidTrap[] waiting = [.. Waiting(owner, item)];
        foreach (RaidTrap trap in waiting)
        {
            _traps[trap.Index] = trap with
            {
                Phase = TrapPhase.Triggered,
                Due = world + (trap.Kind == TrapKind.Fireworks ? random.NextDouble() * FireworksBoxes.LongestStart : RemoteFlares.Delay),
                Rockets = FireworksBoxes.Rockets,
            };
        }

        return waiting.Length;
    }

    /// <summary>Somebody hit a trap.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="damage">The damage.</param>
    /// <param name="by">User id of the raider.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether the trap took it.</returns>
    public bool Hit(int index, double damage, long by, double world)
    {
        RaidTrap trap = _traps[index];
        if (trap.Health is not { } health || trap.Phase is not (TrapPhase.Standing or TrapPhase.Triggered) || damage <= 0
            || (trap.Trap.FriendlyFire == false && by != trap.Owner.Id && raid.AreFriends(trap.Owner.Id, by)))
        {
            return false;
        }

        Wear(trap with { Health = Math.Max(0, health - damage) }, world);
        return true;
    }

    /// <summary>A raider starts to disarm a trap. One at a time can.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Raid world time of the press.</param>
    /// <returns>Whether they are at it now.</returns>
    public bool Hold(int index, long player, double world)
    {
        if (_traps[index] is not { Interaction: CurrentInteractionState.Idle } trap)
        {
            return false;
        }

        _traps[index] = trap with { Hold = new TakeBackHold(player, world) };
        return true;
    }

    /// <summary>A raider lets go of the trap they were disarming: anybody can start again.</summary>
    /// <param name="player">User id of the raider.</param>
    public void Release(long player)
    {
        foreach (int index in _live.Where(index => _traps[index].Hold?.Player == player))
        {
            _traps[index] = _traps[index] with { Hold = null };
        }
    }

    /// <summary>Somebody disarms a trap, which is then gone or folds.</summary>
    /// <param name="index">Index of the trap.</param>
    /// <param name="by">User id of the raider.</param>
    /// <param name="world">Raid world time.</param>
    /// <returns>Whether they disarmed it; false for one that went off or was disarmed before.</returns>
    public bool Disarm(int index, long by, double world)
    {
        RaidTrap trap = _traps[index];
        if (trap.Phase != TrapPhase.Standing || trap.TakingBack is null)
        {
            return false;
        }

        RaidTrap folding = trap with { Phase = TrapPhase.Folding, DisarmedBy = by, Due = world + (trap.Kind == TrapKind.SurgeCoil ? SurgeCoils.FoldDelay : 0) };
        _traps[index] = folding;
        if (folding.Due <= world)
        {
            TakeBack(folding, world);
        }

        return true;
    }

    /// <summary>Takes away those that stand in an area.</summary>
    /// <param name="within">Whether a place is in it.</param>
    public void Clear(Func<Vector3D, bool> within)
    {
        foreach (RaidTrap trap in (RaidTrap[])[.. _live.Select(index => _traps[index]).Where(trap => within(trap.Location))])
        {
            End(trap);
        }
    }

    private IEnumerable<RaidTrap> Waiting(long owner, string item) => _live.Select(index => _traps[index])
        .Where(trap => trap is { Phase: TrapPhase.Standing, Kind: TrapKind.RemoteFlare or TrapKind.Fireworks } && trap.Owner.Id == owner
            && trap.Trap.TechnicalName.Equals(item, StringComparison.Ordinal));

    private void Stand(RaidTrap trap, double world)
    {
        switch (trap.Kind)
        {
            case TrapKind.Noisemaker:
                Listen(trap, world);
                break;
            case TrapKind.SurgeCoil:
                Shock(trap, world);
                break;
            case TrapKind.Deadline:
                Explode(trap, FunctionNames.MulticastUnderscoreDetonate, Above(trap, Deadlines.BlastHeight), trap.Due, Deadlines.GoneAfter);
                break;
            case TrapKind.Grenade:
                Watch(trap, world);
                break;
            case TrapKind.RemoteFlare or TrapKind.WhiteFlag or TrapKind.Fireworks or TrapKind.Remains:
            default:
                break;
        }
    }

    // A Noisemaker rings while a raider of another squad is near and in sight, and some seconds longer.
    private void Listen(RaidTrap trap, double world)
    {
        Vector3D eye = Above(trap, Noisemakers.EyeHeight);
        bool noticed = raid.Near(trap.Location, trap.Trap.WatchRadius ?? 0, arcs: false)
            .Any(visitor => visitor.Player is { } player && !raid.AreFriends(trap.Owner.Id, player) && raid.Sees(eye, visitor.Centre));
        bool rings = noticed || (trap.Rings && world < trap.NoticedAt + Noisemakers.RingsOn);
        bool heard = rings && (!trap.Rings || world >= trap.HeardAt);
        _traps[trap.Index] = trap with
        {
            Rings = rings,
            NoticedAt = noticed ? world : trap.NoticedAt,
            HeardAt = heard ? world + Noisemakers.NoiseInterval : trap.HeardAt,
            Due = world + Noisemakers.LookInterval,
        };
        if (heard)
        {
            raid.Take(trap, TrapEffect.Noise, trap.Location, world);
        }
    }

    // A Surge Coil gives the nearest body it reaches a shock, which wears the coil.
    private void Shock(RaidTrap trap, double world)
    {
        // Advances that skipped several shocks give one.
        RaidTrap next = trap with { Due = (trap.Due + SurgeCoils.Interval > world ? trap.Due : world) + SurgeCoils.Interval };
        _traps[trap.Index] = next;
        Vector3D from = Above(trap, SurgeCoils.ZapHeight);
        MineVisitor[] reached = [.. raid.Near(from, SurgeCoils.Reach, arcs: true).Where(visitor => raid.Sees(from, visitor.Centre))];
        if (reached.Length == 0)
        {
            return;
        }

        Vector3D place = reached.MinBy(visitor => ArcRoutes.Distance(from, visitor.Centre)).Centre;
        next = Said(next, FunctionNames.MulticastOnZap, new Dictionary<string, object?>
        {
            [PropertyNames.LocationX] = Told(place.X - trap.Location.X),
            [PropertyNames.LocationY] = Told(place.Y - trap.Location.Y),
            [PropertyNames.LocationZ] = Told(place.Z - trap.Location.Z),
        });
        raid.Take(next, TrapEffect.Shock, place, world);
        Wear(next with { Health = next.Health is { } health ? Math.Max(0, health - SurgeCoils.Wear) : null }, world);
        return;

        static sbyte Told(double offset) => (sbyte)Math.Clamp(Math.Round(offset / (SurgeCoils.Reach + SurgeCoils.PlaceMargin) * ShockSteps), -ShockSteps, ShockSteps);
    }

    // The laser of a grenade trap goes on, then any change of its length sets the trap off. Nobody near means nobody in it.
    private void Watch(RaidTrap trap, double world)
    {
        bool crowded = raid.Near(trap.Location, GrenadeTraps.Reach + GrenadeTraps.LaserHeight, arcs: true).Count > 0;
        if (trap is { Laser: not null, Crowded: false } && !crowded)
        {
            return;
        }

        // Once more after the last one left, who may have stood in it.
        trap = trap with { Crowded = crowded };
        _traps[trap.Index] = trap;
        Vector3D up = trap.Rotation.Rotate(new Vector3D(0, 0, 1));
        double length = raid.LaserLength(Above(trap, GrenadeTraps.LaserHeight), up, GrenadeTraps.Reach);
        if (trap.Laser is not { } before)
        {
            _ = Said(trap with { Laser = length }, FunctionNames.MulticastArming);
        }
        else if (Math.Abs(length - before) > GrenadeTraps.Tolerance)
        {
            Explode(trap, FunctionNames.MulticastDetonate, trap.Location, world, GrenadeTraps.GoneAfter);
        }
    }

    private void Fire(RaidTrap trap, double world)
    {
        if (trap.Kind != TrapKind.Fireworks)
        {
            raid.Take(trap, TrapEffect.Flare, trap.Location with { Z = trap.Location.Z + RemoteFlares.LauncherHeight }, world);
            LeaveRemains(trap, world);
            return;
        }

        if (trap.Rockets == 0)
        {
            LeaveRemains(trap, world);
            return;
        }

        // Each rocket is as loud as a Noisemaker.
        raid.Take(trap, TrapEffect.Noise, trap.Location, world);
        _ = Said(trap with { Rockets = trap.Rockets - 1, Due = trap.Due + FireworksBoxes.Interval }, FunctionNames.MulticastSpawnVisualRocket,
            new Dictionary<string, object?> { [PropertyNames.RandSeed] = (ushort)random.Next(ushort.MaxValue + 1) });
    }

    // Keeps the health of a trap, which breaks when nothing is left of it.
    private void Wear(RaidTrap trap, double world)
    {
        _traps[trap.Index] = trap;
        if (trap.Health is null or > 0)
        {
            return;
        }

        switch (trap.Kind)
        {
            case TrapKind.Noisemaker:
                End(Said(trap, FunctionNames.MulticastOnDead) with { Destroyed = true });
                break;
            case TrapKind.SurgeCoil:
                _traps[trap.Index] = trap with { Phase = TrapPhase.Broken, Due = world + SurgeCoils.BreakDelay };
                break;
            case TrapKind.Fireworks:
                _traps[trap.Index] = trap with { Phase = TrapPhase.Broken, Due = world + (random.NextDouble() * FireworksBoxes.LongestBreakDelay) };
                break;
            case TrapKind.Grenade when trap.Laser is not null:
                Explode(trap, FunctionNames.MulticastDetonate, trap.Location, world, GrenadeTraps.GoneAfter);
                break;
            case TrapKind.RemoteFlare or TrapKind.WhiteFlag or TrapKind.Deadline or TrapKind.Grenade or TrapKind.Remains:
            default:
                End(trap with { Destroyed = true });
                break;
        }
    }

    private void Break(RaidTrap trap, double world)
    {
        if (trap.Kind == TrapKind.Fireworks)
        {
            trap = Said(trap, FunctionNames.MulticastOnDestroyedByHealthDepleted);
            raid.Take(trap, TrapEffect.Burst, trap.Location, world);
        }
        else
        {
            trap = Said(trap, FunctionNames.MulticastOnEnd);
        }

        LeaveRemains(trap, world);
    }

    // A trap goes off by itself: clients show it, and it stays a moment for them to.
    private void Explode(RaidTrap trap, string call, Vector3D place, double world, double stays)
    {
        RaidTrap spent = Said(trap with { Phase = TrapPhase.Spent, Due = world + stays, Destroyed = true }, call);
        raid.Take(spent, TrapEffect.Burst, place, world);
    }

    private void Vanish(RaidTrap trap, double world)
    {
        if (trap.Kind == TrapKind.Deadline)
        {
            // From where the explosion was: the ground it stands on would shield everybody.
            raid.Take(trap, TrapEffect.Wave, Above(trap, Deadlines.BlastHeight), world);
        }

        End(trap);
    }

    private void TakeBack(RaidTrap trap, double world)
    {
        End(trap);
        raid.Take(trap, TrapEffect.TakenBack, trap.Location, world);
    }

    // Puts what is left of a trap in its place.
    private void LeaveRemains(RaidTrap trap, double world)
    {
        End(trap);
        _ = Place(trap.Owner, trap.Trap, TrapKind.Remains, trap.Location, trap.Rotation, world);
    }

    private RaidTrap Said(RaidTrap trap, string function, Dictionary<string, object?>? values = null)
    {
        RaidTrap told = trap with { Calls = trap.Calls.Add(new TrapCall(function, values ?? [])) };
        _traps[trap.Index] = told;
        return told;
    }

    private void End(RaidTrap trap)
    {
        _traps[trap.Index] = trap with { Phase = TrapPhase.Gone };
        _live.Remove(trap.Index);
    }

    // A place above a trap, along its up axis.
    private static Vector3D Above(RaidTrap trap, double height)
    {
        Vector3D up = trap.Rotation.Rotate(new Vector3D(0, 0, height));
        return new Vector3D(trap.Location.X + up.X, trap.Location.Y + up.Y, trap.Location.Z + up.Z);
    }
}
