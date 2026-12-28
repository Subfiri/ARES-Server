using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Raid.World.Enemies;

/// <summary>A living player as the ARC population sees them.</summary>
/// <param name="Location">Where they are, in world centimetres.</param>
/// <param name="Velocity">How they move, in centimetres per second.</param>
public readonly record struct ArcSpawnObserver(Vector3D Location, Vector3D Velocity);

/// <summary>What fills a map with ARCs.</summary>
/// <param name="Settings">How raids do it.</param>
/// <param name="Spawners">The map's ARC spawners.</param>
/// <param name="Nodes">The activity tree that picks a raid's spawners.</param>
/// <param name="Tables">The enemy tables, by name.</param>
/// <param name="Costs">What each ARC takes of the spawn budget, by its class path; one without a cost does not spawn on its own.</param>
/// <param name="Paths">The map's spline paths.</param>
/// <param name="Profiles">The profile of each ARC; one that is not here or cannot move does not spawn on its own.</param>
public sealed record ArcPopulationData(ArcPopulationSettings Settings, IReadOnlyList<ArcSpawner> Spawners, IReadOnlyList<ArcSpawnNode> Nodes,
    IReadOnlyDictionary<string, EnemyTable> Tables, IReadOnlyDictionary<string, int> Costs, IReadOnlyList<SplinePathPlacement> Paths,
    IReadOnlyDictionary<ArcClass, ArcProfile> Profiles)
{
    /// <summary>How an ARC moves, flying or not.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>Its movement, or null for one that does not move on this map.</returns>
    public IArcMovement? MovementOf(ArcClass arc) => Profiles.GetValueOrDefault(arc)?.Movement;

    /// <summary>The same with a larger or smaller spawn budget.</summary>
    /// <param name="factor">Factor on the budget and on what it grows by (<see cref="RoundConfiguration.ArcBudgetFactor"/>).</param>
    /// <returns>The data.</returns>
    public ArcPopulationData WithBudget(double factor) => this with
    {
        Settings = Settings with
        {
            Budget = Settings.Budget with
            {
                Max = (int)Math.Round(Settings.Budget.Max * factor),
                AfterLateJoins = (int)Math.Round(Settings.Budget.AfterLateJoins * factor),
            },
        },
    };
}

/// <summary>
/// Fills a raid's map with ARCs and brings killed ones back. At the raid's start it picks the raid's spawners
/// (<see cref="ArcSpawnSelection"/>) and draws each one's group and route once; ARCs the server does not have are left
/// out. A spawner's spawn point moves along its route. When a player comes near it, but not too near, its group spawns
/// there at once, on one route, or arrives as a respawned group does. Some spawners wait for a raid event first: late
/// joins closing, a while after that, or the last minutes of the raid.
/// <para>
/// While a player stays near, dead ARCs come back as the spawner's profile says: the whole group some time after its last
/// death, one member some time after its own, or a newly drawn group in place. A whole group drops in, in plain sight but
/// not too near a player (<see cref="WorldArcs.Arrivals"/>); a member that comes back alone appears where no player sees
/// it. Where there is no such place the spawner tries again later. Once all players are gone from a spawner
/// nothing more spawns there, but its living ARCs stay.
/// </para>
/// <para>
/// Each living ARC takes its cost of the raid's spawn budget, those the operator placed too, and so does each one about to
/// spawn. When little is left groups come at half their size; an ARC that does not fit waits, and none is removed for
/// another. Despawned ARCs count as having died there and then, and the respawns of every spawner in use start over, so a
/// map the operator cleared stays clear for as long as its respawns take.
/// </para>
/// It belongs to one raid, is used from the thread that advances its ARCs, and is deterministic for its seed.
/// </summary>
public sealed partial class ArcPopulation
{
    /// <summary>Name of the log line of each ARC that comes from a spawner.</summary>
    public const string SpawnedEventName = "raid_arc_spawned";

    // Raid events that spawners wait for. A spawner that waits for any other never opens.
    private const string LateJoinsClosed = "BackfillDisabled";
    private const string DelayedWave = "BackfillDisabledWithDelay";
    private const string Climax = "SessionClimax";

    // Seconds a spawner rests after it became active, and after a respawn that found no place.
    private const double ActivationRestSeconds = 2;
    private const double FailedRespawnSeconds = 2;

    private readonly ArcPopulationSettings _settings;
    private readonly IReadOnlyDictionary<string, int> _costs;
    private readonly WorldArcs _arcs;
    private readonly CollisionWorld? _collision;
    private readonly Func<Vector3D, Vector3D, bool> _sees;

    // The spawners in use, looked at in turn, and those that wait for an event, by its name.
    private readonly List<ArcSpawnerState> _open = [];
    private readonly Dictionary<string, List<ArcSpawnerState>> _waiting = new(StringComparer.Ordinal);
    private int _turn;
    private bool _lateJoinsClosed;

    private readonly List<LivingArc> _living = [];
    private readonly List<QueuedArc> _queue = [];
    private int _known;
    private double _spawnedAt = double.NegativeInfinity;
    private double? _advancedAt;

    /// <summary>Picks a raid's spawners and draws their groups.</summary>
    /// <param name="data">What fills the map.</param>
    /// <param name="round">The raid's content query.</param>
    /// <param name="seed">Seed of everything it draws.</param>
    /// <param name="arcs">The raid's ARCs.</param>
    /// <param name="collision">The raid's collision, or null.</param>
    /// <param name="sees">Whether a place (first) is seen by a player at a location (second, as in <see cref="ArcSpawnObserver.Location"/>), whatever the distance.</param>
    public ArcPopulation(ArcPopulationData data, GameplayTagQuery round, int seed, WorldArcs arcs, CollisionWorld? collision, Func<Vector3D, Vector3D, bool> sees)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(round);
        _settings = data.Settings;
        _costs = data.Costs;
        _arcs = arcs ?? throw new ArgumentNullException(nameof(arcs));
        _collision = collision;
        _sees = sees ?? throw new ArgumentNullException(nameof(sees));
        if (!_settings.Enabled)
        {
            return;
        }

        Dictionary<string, ArcKind> kinds = new(StringComparer.Ordinal);
        foreach (ArcClass arc in Arcs.All)
        {
            if (data.MovementOf(arc) is { } movement && data.Costs.TryGetValue(arc.Class.Class, out int cost))
            {
                kinds[arc.EnemyType] = new ArcKind(arc, movement, cost);
            }
        }

        Dictionary<string, SplinePathPlacement> paths = new(StringComparer.Ordinal);
        foreach (SplinePathPlacement path in data.Paths)
        {
            _ = paths.TryAdd(path.Name, path);
        }

        Dictionary<string, ArcSpawner> spawners = data.Spawners.ToDictionary(spawner => spawner.Id, StringComparer.Ordinal);
        Random random = new(seed);
        foreach (ArcSpawnPick pick in ArcSpawnSelection.Pick(data.Nodes, round, random))
        {
            // Drawn for every pick, so that what one spawner can spawn does not change what the others draw.
            int own = random.Next();
            if (!spawners.TryGetValue(pick.Spawner, out ArcSpawner? spawner) || _settings.Profiles.GetValueOrDefault(spawner.Class) is not { } profile
                || !data.Tables.TryGetValue(spawner.EnemyTable, out EnemyTable? table))
            {
                continue;
            }

            ArcSpawnerState state = new(spawner, profile, table, kinds, _settings.KeepEscorts, paths, own);
            if (state.Members.Count == 0)
            {
                continue;
            }

            PickedSpawners++;
            Waiting(pick.ActivationEvent).Add(state);
            foreach (ArcGroupMember member in state.Members)
            {
                arcs.Prepare(spawner, state.Route, member.Kind.Movement, collision);
            }
        }
    }

    /// <summary>Living ARCs of the raid, those the operator placed too.</summary>
    public int LivingArcs => _living.Count;

    /// <summary>ARCs on their way: they have their place and spawn as soon as their turn comes.</summary>
    public int QueuedArcs => _queue.Count;

    /// <summary>What the living and queued ARCs take of the spawn budget.</summary>
    public int BudgetUsed { get; private set; }

    /// <summary>The raid's spawn budget now.</summary>
    public int Budget => _settings.Budget.Max + (_lateJoinsClosed ? _settings.Budget.AfterLateJoins : 0);

    /// <summary>Spawners the raid picked that have something to spawn.</summary>
    public int PickedSpawners { get; }

    /// <summary>The picked spawners that wait for no raid event any more.</summary>
    public int OpenSpawners => _open.Count;

    /// <summary>The open spawners a player is near.</summary>
    public int ActiveSpawners { get; private set; }

    /// <summary>
    /// Moves on to a time on the raid clock: takes note of the ARCs that died, opens the spawners whose raid event has
    /// come, looks at the next few spawners and spawns the ARCs whose turn it is. A raid event happens once, as soon as
    /// the raid's timer has passed its time; moving the timer back does not undo it. Nothing spawns any more once the
    /// raid's time is over.
    /// </summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="elapsed">Seconds since the raid's timer started, or null while it has not: late joins do not close until then.</param>
    /// <param name="secondsLeft">Seconds until the raid ends, or null when it has no known end: its last wave then never comes.</param>
    /// <param name="observers">The living players.</param>
    public void Advance(double now, double? elapsed, double? secondsLeft, IReadOnlyList<ArcSpawnObserver> observers)
    {
        ArgumentNullException.ThrowIfNull(observers);
        if (!_settings.Enabled)
        {
            return;
        }

        Track(now);
        Open(elapsed, secondsLeft);
        double since = _advancedAt ?? now;
        _advancedAt = now;
        if (secondsLeft <= 0 || _arcs.All.Count >= WorldArcs.MaxArcs)
        {
            return;
        }

        for (int looks = Math.Min(_settings.Activation.SpawnersPerTick, _open.Count); looks > 0; looks--)
        {
            _turn = (_turn + 1) % _open.Count;
            Look(_open[_turn], now, observers);
        }

        DropQueued(now);
        SpawnQueued(now, since);
    }

    // The list the spawners of an event wait in; those without one are open.
    private List<ArcSpawnerState> Waiting(string? activation)
    {
        if (activation is null)
        {
            return _open;
        }

        if (_waiting.TryGetValue(activation, out List<ArcSpawnerState>? waiting))
        {
            return waiting;
        }

        waiting = [];
        _waiting[activation] = waiting;
        return waiting;
    }

    // Opens the spawners whose event has come. They leave the waiting ones, so each event happens once.
    private void Open(double? elapsed, double? secondsLeft)
    {
        ArcSpawnPhases phases = _settings.Phases;
        if (elapsed >= phases.LateJoinsCloseSeconds)
        {
            _lateJoinsClosed = true;
            Open(LateJoinsClosed);
        }

        if (elapsed >= phases.LateJoinsCloseSeconds + phases.DelayedWaveSeconds)
        {
            Open(DelayedWave);
        }

        if (secondsLeft <= phases.ClimaxSecondsBeforeEnd)
        {
            Open(Climax);
        }
    }

    private void Open(string activation)
    {
        if (_waiting.Remove(activation, out List<ArcSpawnerState>? spawners))
        {
            _open.AddRange(spawners);
        }
    }

    // Counts the ARCs that are new in the raid, and takes those that died or were despawned off the budget and out of their
    // group.
    private void Track(double now)
    {
        IReadOnlyList<WorldArc> all = _arcs.All;
        for (; _known < all.Count; _known++)
        {
            Count(all[_known], null);
        }

        // Despawning takes away the arrivals that have yet to land, too.
        bool despawned = _queue.Exists(queued => queued.Arrival is { } arrival && arrival.LandsAt > now && !_arcs.Arrivals.Contains(arrival));
        for (int index = _living.Count - 1; index >= 0; index--)
        {
            LivingArc living = _living[index];
            WorldArc arc = all[living.Index];
            if (!arc.Destroyed && !_arcs.IsWreck(arc))
            {
                continue;
            }

            despawned |= arc is { Destroyed: true, Left: false };
            BudgetUsed -= living.Cost;
            _living.RemoveAt(index);
            if (living.Member is not { } member)
            {
                continue;
            }

            member.LeaveOut(now);
            member.DiedAt = _arcs.Pose(arc).Location;
        }

        if (despawned)
        {
            StartOver(now);
        }
    }

    private void Count(WorldArc arc, ArcGroupMember? member)
    {
        int cost = _costs.GetValueOrDefault(arc.Class.Class.Class);
        _living.Add(new LivingArc(arc.Index, arc.Class, cost, member));
        BudgetUsed += cost;
    }

    // After ARCs were despawned: nothing queued comes any more, the respawns of every spawner in use count from now, and one
    // whose first group waits for room waits as long as a respawn takes.
    private void StartOver(double now)
    {
        foreach (ArcSpawnerState spawner in _open)
        {
            if (spawner.Active)
            {
                Cancel(spawner, now);
                foreach (ArcGroupMember member in spawner.Members)
                {
                    if (member.State == ArcMemberState.Out)
                    {
                        member.LeaveOut(now);
                    }
                }
            }
            else if (spawner.Refused)
            {
                ArcSpawnerProfile profile = spawner.Profile;
                spawner.Wait(now + (profile.AirStrike?.Seconds ?? profile.Sneak?.Seconds ?? profile.RestockSeconds ?? _settings.Budget.RetrySeconds));
            }
        }
    }

    // Starts the arrival of the queued ARCs that drop in and are due.
    private void DropQueued(double now)
    {
        for (int index = 0; index < _queue.Count; index++)
        {
            QueuedArc queued = _queue[index];
            if (queued is not { Drops: true, Arrival: null } || queued.Due > now)
            {
                continue;
            }

            WorldArrival arrival = _arcs.Announce(queued.Member.Kind.Class, queued.Start.Location, now, _settings.Arrival.Seconds);
            _queue[index] = queued with { Arrival = arrival, Due = arrival.LandsAt };
        }
    }

    // Spawns the queued ARCs whose time has come, no faster than the settings allow; the time since the last advance is made
    // up for, a longer pause is not.
    private void SpawnQueued(double now, double since)
    {
        double interval = 1 / _settings.Budget.SpawnsPerSecond;
        for (int index = 0; index < _queue.Count;)
        {
            double at = Math.Max(_spawnedAt + interval, since);
            if (at > now)
            {
                return;
            }

            QueuedArc queued = _queue[index];
            if (queued.Due > now)
            {
                index++;
                continue;
            }

            _spawnedAt = at;
            _queue.RemoveAt(index);
            Spawn(queued, now);
        }
    }

    private void Spawn(QueuedArc queued, double now)
    {
        (ArcSpawnerState spawner, ArcGroupMember member, ArcRouteStart start, _, _, _) = queued;
        ArcKind kind = member.Kind;
        BudgetUsed -= kind.Cost;
        if (_arcs.Spawn(kind.Class, spawner.Spawner, spawner.Route, start, kind.Movement, _collision, spawner.Random.Next()) is not { } arc)
        {
            member.LeaveOut(now);
            return;
        }

        // One that never lived before is new, also when it was left out of its group's arrival.
        string back = member is { DiedAt: not null, OutSince: { } died } ? string.Create(CultureInfo.InvariantCulture, $"back after {now - died:0.0} s") : "new";
        (member.State, member.OutSince, member.DiedAt) = (ArcMemberState.Living, null, null);
        Count(arc, member);
        _known = arc.Index + 1;
        _arcs.DamageEvents.Add(new ArcDamageLogEntry(SpawnedEventName, string.Create(CultureInfo.InvariantCulture,
            $"arc #{arc.Index} {kind.Class.Name} {back} at {now:0.0} s from {spawner.Spawner.Class}, budget {BudgetUsed} of {Budget}")));
    }

    // Takes a spawner's ARCs out of the queue. Unless none of its group has come yet, those that never came respawn like the
    // others.
    private void Cancel(ArcSpawnerState spawner, double now)
    {
        for (int index = _queue.Count - 1; index >= 0; index--)
        {
            if (_queue[index].Spawner != spawner)
            {
                continue;
            }

            if (_queue[index].Arrival is { } arrival)
            {
                _arcs.Withdraw(arrival);
            }

            _queue[index].Member.State = ArcMemberState.Out;
            BudgetUsed -= _queue[index].Member.Kind.Cost;
            _queue.RemoveAt(index);
        }

        if (spawner.Fresh)
        {
            return;
        }

        foreach (ArcGroupMember member in spawner.Members)
        {
            if (member is { State: ArcMemberState.Out, OutSince: null })
            {
                member.LeaveOut(now);
            }
        }
    }

    // A living ARC of the raid: its index, class and cost, and the group member it is (none for one the operator placed).
    private readonly record struct LivingArc(int Index, ArcClass Class, int Cost, ArcGroupMember? Member);

    // An ARC about to spawn: whose it is, where it starts and the raid clock from which it may. One that drops in first gets
    // its arrival once it is due, and is due again when that lands.
    private readonly record struct QueuedArc(ArcSpawnerState Spawner, ArcGroupMember Member, ArcRouteStart Start, double Due, bool Drops, WorldArrival? Arrival);
}
