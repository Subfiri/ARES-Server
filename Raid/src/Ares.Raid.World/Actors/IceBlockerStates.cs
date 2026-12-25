using System.Collections.Frozen;

namespace Ares.Raid.World.Actors;

/// <summary>Lifecycle state of a Pendola Pass ice blocker wall.</summary>
public enum IceBlockerState
{
    /// <summary>Full health; blocks movement, ARCs, and bullets.</summary>
    Intact,

    /// <summary>Partially damaged or melted; still blocks until health reaches zero.</summary>
    Damaged,

    /// <summary>Destroyed by non-fire damage; no longer blocks.</summary>
    Broken,

    /// <summary>Cleared by fire damage or continuous melting; no longer blocks.</summary>
    Melted,
}

/// <summary>Kind of damage or heat applied to an ice blocker.</summary>
public enum IceBlockerDamageKind
{
    /// <summary>Bullets, melee, or other standard physical hits.</summary>
    Physical,

    /// <summary>Fire or thermal hits; scaled by <see cref="IceBlockerRules.FireDamageMultiplier"/> and clears as <see cref="IceBlockerState.Melted"/>.</summary>
    Fire,

    /// <summary>Explosives; breaks the wall as <see cref="IceBlockerState.Broken"/>.</summary>
    Explosive,
}

/// <summary>Metadata identifying one ice blocker wall on a map.</summary>
/// <param name="Id">Stable identifier for diagnostics and lookups.</param>
/// <param name="Cell">World Partition cell package holding the actor, if known.</param>
/// <param name="Actor">Actor name in the cell, if known.</param>
/// <param name="Placement">Optional index in <c>MapCollision.Placements</c>; <c>-1</c> when no collision body is linked.</param>
public sealed record IceBlockerPlacement(string Id, string Cell, string Actor, int Placement = -1);

/// <summary>Server-side tuning for ice blocker health and melting.</summary>
/// <remarks>
/// These values are server-side defaults because <c>IceBlockerActor</c> assets and tuning tables are not yet
/// extracted in <c>gamedata-fresh/maps/FrozenTrail_01_P</c>. Client replication property names, RPCs, and
/// actor export paths are likewise not yet known.
/// </remarks>
public sealed record IceBlockerRules
{
    /// <summary>Creates validated ice blocker rules.</summary>
    /// <param name="maxHealth">Starting health of each intact wall; must be finite and positive.</param>
    /// <param name="fireDamageMultiplier">Multiplier applied to <see cref="IceBlockerDamageKind.Fire"/> hits; must be finite and non-negative.</param>
    /// <param name="meltPerSecond">Health removed per second during continuous melting; must be finite and non-negative.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value is not finite or violates its range.</exception>
    public IceBlockerRules(double maxHealth = 100.0, double fireDamageMultiplier = 2.0, double meltPerSecond = 25.0)
    {
        if (!double.IsFinite(maxHealth) || maxHealth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxHealth), maxHealth, "Max health must be finite and positive.");
        }

        if (!double.IsFinite(fireDamageMultiplier) || fireDamageMultiplier < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fireDamageMultiplier), fireDamageMultiplier, "Fire damage multiplier must be finite and non-negative.");
        }

        if (!double.IsFinite(meltPerSecond) || meltPerSecond < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(meltPerSecond), meltPerSecond, "Melt per second must be finite and non-negative.");
        }

        MaxHealth = maxHealth;
        FireDamageMultiplier = fireDamageMultiplier;
        MeltPerSecond = meltPerSecond;
    }

    /// <summary>Starting health of each intact wall.</summary>
    public double MaxHealth { get; }

    /// <summary>Multiplier applied to <see cref="IceBlockerDamageKind.Fire"/> damage.</summary>
    public double FireDamageMultiplier { get; }

    /// <summary>Health removed per second when melting continuously.</summary>
    public double MeltPerSecond { get; }

    /// <summary>Default server-side rules for ice blockers.</summary>
    public static IceBlockerRules Default { get; } = new();
}

/// <summary>Result of applying damage or melting to one ice blocker.</summary>
/// <param name="Applied">Whether health or state changed.</param>
/// <param name="PreviousState">State before the call.</param>
/// <param name="NewState">State after the call.</param>
/// <param name="HealthRemaining">Health left after the call (zero when broken or melted).</param>
/// <param name="JustCleared">True only on the call that transitioned the wall from blocking to cleared.</param>
public readonly record struct IceBlockerHitOutcome(
    bool Applied,
    IceBlockerState PreviousState,
    IceBlockerState NewState,
    double HealthRemaining,
    bool JustCleared);

/// <summary>Diagnostic snapshot of one ice blocker.</summary>
/// <param name="Index">Index in <see cref="IceBlockerStates"/>.</param>
/// <param name="Id">Blocker identifier.</param>
/// <param name="Cell">World Partition cell package.</param>
/// <param name="Actor">Actor name.</param>
/// <param name="State">Current lifecycle state.</param>
/// <param name="Health">Remaining health.</param>
/// <param name="MaxHealth">Starting health.</param>
/// <param name="IsBlocking">Whether the wall currently blocks movement, ARCs, and bullets.</param>
/// <param name="DamageFraction">Fraction of health lost, clamped to <c>[0, 1]</c>.</param>
public sealed record IceBlockerSnapshot(
    int Index,
    string Id,
    string Cell,
    string Actor,
    IceBlockerState State,
    double Health,
    double MaxHealth,
    bool IsBlocking,
    double DamageFraction);

/// <summary>
/// Server-side state of a map's breakable/meltable ice blockers (such as the 14 walls on Pendola Pass
/// noted in <c>docs/content-map/categories/maps.md</c>).
/// </summary>
/// <remarks>
/// This class tracks intact/damaged/broken/melted transitions, fire-scaled damage, continuous melting,
/// reset hooks, diagnostics, and pending cleared placement indices for <c>CollisionWorld</c>.
/// Client replication is intentionally omitted until <c>IceBlockerActor</c> exports and properties are
/// extracted from game data.
/// </remarks>
public sealed class IceBlockerStates
{
    /// <summary>Number of ice blocker walls on Pendola Pass documented in the content map.</summary>
    public const int PendolaWallCount = 14;

    private readonly IceBlockerPlacement[] _placements;
    private readonly IceBlockerState[] _states;
    private readonly double[] _health;
    private readonly FrozenDictionary<string, int> _byId;
    private readonly FrozenDictionary<(string Cell, string Actor), int> _byActor;
    private readonly List<int> _gonePlacements = [];

    /// <summary>Creates ice blocker state for the given placements.</summary>
    /// <param name="placements">The ice blockers to track.</param>
    /// <param name="rules">Health and melt tuning; defaults to <see cref="IceBlockerRules.Default"/>.</param>
    public IceBlockerStates(IReadOnlyList<IceBlockerPlacement> placements, IceBlockerRules? rules = null)
    {
        ArgumentNullException.ThrowIfNull(placements);
        Rules = rules ?? IceBlockerRules.Default;
        _placements = [.. placements];
        _states = new IceBlockerState[_placements.Length];
        _health = new double[_placements.Length];
        Array.Fill(_health, Rules.MaxHealth);

        Dictionary<string, int> byId = new(StringComparer.Ordinal);
        Dictionary<(string Cell, string Actor), int> byActor = [];
        for (int index = 0; index < _placements.Length; index++)
        {
            IceBlockerPlacement blocker = _placements[index];
            byId.TryAdd(blocker.Id, index);
            if (!string.IsNullOrEmpty(blocker.Cell) && !string.IsNullOrEmpty(blocker.Actor))
            {
                byActor.TryAdd((blocker.Cell, blocker.Actor), index);
            }
        }

        _byId = byId.ToFrozenDictionary(StringComparer.Ordinal);
        _byActor = byActor.ToFrozenDictionary();
    }

    /// <summary>Health and melt tuning.</summary>
    private IceBlockerRules Rules { get; }

    /// <summary>Total number of tracked ice blockers.</summary>
    public int Count => _placements.Length;

    /// <summary>Tracked blockers by index.</summary>
    public IReadOnlyList<IceBlockerPlacement> Placements => _placements;

    /// <summary>Number of blockers that still block (intact or damaged).</summary>
    public int BlockingCount => _states.Count(IsBlockingState);

    /// <summary>Number of blockers that have been broken or melted.</summary>
    public int ClearedCount => _states.Length - BlockingCount;

    /// <summary>Looks up a blocker index by its identifier.</summary>
    /// <param name="id">Blocker id.</param>
    /// <returns>The zero-based index, or <c>-1</c> if not found.</returns>
    public int FindById(string id) => _byId.GetValueOrDefault(id, -1);

    /// <summary>Looks up a blocker index by cell and actor name.</summary>
    /// <param name="cell">World Partition cell package.</param>
    /// <param name="actor">Actor name.</param>
    /// <returns>The zero-based index, or <c>-1</c> if not found.</returns>
    public int FindByActor(string cell, string actor) => _byActor.GetValueOrDefault((cell, actor), -1);

    /// <summary>Current state of a blocker.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    public IceBlockerState StateOf(int index) => _states[index];

    /// <summary>Remaining health of a blocker.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    public double HealthOf(int index) => _health[index];

    /// <summary>Whether a blocker currently blocks movement, ARCs, and bullets.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    public bool IsBlocking(int index) => IsBlockingState(_states[index]);

    /// <summary>Applies damage to a blocker.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    /// <param name="amount">Raw damage amount; non-positive or non-finite values are ignored.</param>
    /// <param name="kind">Damage kind; fire scales damage and clears the wall as <see cref="IceBlockerState.Melted"/>.</param>
    /// <returns>Outcome describing whether the hit applied and whether it cleared the wall.</returns>
    public IceBlockerHitOutcome ApplyDamage(int index, double amount, IceBlockerDamageKind kind = IceBlockerDamageKind.Physical)
    {
        if (!double.IsFinite(amount) || amount <= 0)
        {
            IceBlockerState current = _states[index];
            return new IceBlockerHitOutcome(false, current, current, _health[index], false);
        }

        double scaled = kind == IceBlockerDamageKind.Fire ? amount * Rules.FireDamageMultiplier : amount;
        IceBlockerState cleared = kind == IceBlockerDamageKind.Fire ? IceBlockerState.Melted : IceBlockerState.Broken;
        return ApplyHealthLoss(index, scaled, cleared);
    }

    /// <summary>Applies continuous melting over an elapsed duration.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    /// <param name="seconds">Elapsed melting duration in seconds; non-positive or non-finite values are ignored.</param>
    /// <returns>Outcome describing whether melting applied and whether the wall melted through.</returns>
    public IceBlockerHitOutcome Melt(int index, double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0 || Rules.MeltPerSecond <= 0)
        {
            IceBlockerState current = _states[index];
            return new IceBlockerHitOutcome(false, current, current, _health[index], false);
        }

        double rawMelt = seconds * Rules.MeltPerSecond;
        return ApplyHealthLoss(index, rawMelt, IceBlockerState.Melted);
    }

    /// <summary>
    /// Returns the collision placement indices of blockers cleared since the last call, and clears the pending list.
    /// Blockers without a linked placement (<c>Placement &lt; 0</c>) are omitted.
    /// </summary>
    public IReadOnlyList<int> TakeGone()
    {
        if (_gonePlacements.Count == 0)
        {
            return [];
        }

        int[] gone = [.. _gonePlacements];
        _gonePlacements.Clear();
        return gone;
    }

    /// <summary>Restores one blocker to <see cref="IceBlockerState.Intact"/> at full health.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    public void Reset(int index)
    {
        _states[index] = IceBlockerState.Intact;
        _health[index] = Rules.MaxHealth;
        int placement = _placements[index].Placement;
        if (placement >= 0)
        {
            _gonePlacements.RemoveAll(gone => gone == placement);
        }
    }

    /// <summary>Restores all blockers to <see cref="IceBlockerState.Intact"/> at full health.</summary>
    public void ResetAll()
    {
        Array.Fill(_states, IceBlockerState.Intact);
        Array.Fill(_health, Rules.MaxHealth);
        _gonePlacements.Clear();
    }

    /// <summary>Captures a diagnostic snapshot of all blockers.</summary>
    public IReadOnlyList<IceBlockerSnapshot> Snapshot()
    {
        IceBlockerSnapshot[] snapshots = new IceBlockerSnapshot[_placements.Length];
        for (int index = 0; index < _placements.Length; index++)
        {
            IceBlockerPlacement placement = _placements[index];
            IceBlockerState state = _states[index];
            double health = _health[index];
            double fraction = Math.Clamp(1.0 - (health / Rules.MaxHealth), 0.0, 1.0);
            snapshots[index] = new IceBlockerSnapshot(
                index,
                placement.Id,
                placement.Cell,
                placement.Actor,
                state,
                health,
                Rules.MaxHealth,
                IsBlockingState(state),
                fraction);
        }

        return snapshots;
    }

    private IceBlockerHitOutcome ApplyHealthLoss(int index, double loss, IceBlockerState clearedState)
    {
        IceBlockerState previous = _states[index];
        if (!IsBlockingState(previous) || !double.IsFinite(loss) || loss <= 0)
        {
            return new IceBlockerHitOutcome(false, previous, previous, _health[index], false);
        }

        double remaining = Math.Max(0.0, _health[index] - loss);
        _health[index] = remaining;

        if (remaining > 0)
        {
            _states[index] = IceBlockerState.Damaged;
            return new IceBlockerHitOutcome(true, previous, IceBlockerState.Damaged, remaining, false);
        }

        _states[index] = clearedState;
        int placement = _placements[index].Placement;
        if (placement >= 0)
        {
            _gonePlacements.Add(placement);
        }

        return new IceBlockerHitOutcome(true, previous, clearedState, 0.0, true);
    }

    private static bool IsBlockingState(IceBlockerState state) => state is IceBlockerState.Intact or IceBlockerState.Damaged;
}
