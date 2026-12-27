using System.Collections.Frozen;
using Ares.Common.Maps;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>Lifecycle state of a Pendola Pass ice blocker wall.</summary>
public enum IceBlockerState
{
    /// <summary>Above the damaged health threshold; blocks fully.</summary>
    Intact,

    /// <summary>At or below the damaged health threshold (50% by default); only blocks half.</summary>
    Damaged,

    /// <summary>Destroyed by non-fire damage; no longer blocks until it refreezes.</summary>
    Broken,

    /// <summary>Cleared by fire damage or continuous melting; no longer blocks until it refreezes.</summary>
    Melted,
}

/// <summary>Kind of damage or heat applied to an ice blocker.</summary>
public enum IceBlockerDamageKind
{
    /// <summary>Bullets or other standard physical hits.</summary>
    Physical,

    /// <summary>Blunt impacts; scaled by <see cref="IceBlockerRules.BluntDamageMultiplier"/>.</summary>
    Blunt,

    /// <summary>Melee strikes; scaled by <see cref="IceBlockerRules.MeleeDamageMultiplier"/>.</summary>
    Melee,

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
/// <param name="Location">Optional world location of the actor in centimetres.</param>
public sealed record IceBlockerPlacement(string Id, string Cell, string Actor, int Placement = -1, Vector3D? Location = null);

/// <summary>Server-side tuning for ice blocker health, damage scaling, melting, and refreezing.</summary>
/// <remarks>
/// Defaults match the <c>AIceBlockerActor</c> class defaults from the game files: <c>BluntResistAmount = 0.75</c>,
/// <c>MeleeResistAmount = 0.5</c>, and <c>FireResistAmount = -0.75</c>, applied uniformly as <c>1 - resist</c>
/// (<c>0.25</c>, <c>0.5</c>, and <c>1.75</c> damage multipliers), with a damaged stage from 50% health and a
/// 7-minute default refreeze delay.
/// </remarks>
public sealed record IceBlockerRules
{
    /// <summary>Default refreeze delay in seconds (7 minutes).</summary>
    public const double DefaultRefreezeDelaySeconds = 420.0;

    /// <summary>Default <c>AIceBlockerActor.BluntResistAmount</c> (damage share removed).</summary>
    private const double DefaultBluntResist = 0.75;

    /// <summary>Default <c>AIceBlockerActor.MeleeResistAmount</c> (damage share removed).</summary>
    private const double DefaultMeleeResist = 0.5;

    /// <summary>Default <c>AIceBlockerActor.FireResistAmount</c> (negative so fire deals extra damage).</summary>
    private const double DefaultFireResist = -0.75;

    /// <summary>Default fraction of max health at or below which a wall enters <see cref="IceBlockerState.Damaged"/>.</summary>
    private const double DefaultDamagedThresholdFraction = 0.5;

    /// <summary>Creates validated ice blocker rules.</summary>
    /// <param name="maxHealth">Starting health of each intact wall; must be finite and positive.</param>
    /// <param name="fireDamageMultiplier">Multiplier applied to <see cref="IceBlockerDamageKind.Fire"/> hits; must be finite and non-negative.</param>
    /// <param name="meltPerSecond">Health removed per second during continuous melting; must be finite and non-negative.</param>
    /// <param name="bluntDamageMultiplier">Multiplier applied to <see cref="IceBlockerDamageKind.Blunt"/> hits; must be finite and non-negative.</param>
    /// <param name="meleeDamageMultiplier">Multiplier applied to <see cref="IceBlockerDamageKind.Melee"/> hits; must be finite and non-negative.</param>
    /// <param name="damagedThresholdFraction">Fraction of max health at or below which the wall becomes half-blocking; must be in <c>(0, 1]</c>.</param>
    /// <param name="refreezeDelaySeconds">Seconds before a cleared wall refreezes; must be finite and non-negative (<c>0</c> disables auto-refreeze).</param>
    /// <exception cref="ArgumentOutOfRangeException">A value is not finite or violates its range.</exception>
    public IceBlockerRules(
        double maxHealth = 100.0,
        double fireDamageMultiplier = 1.0 - DefaultFireResist,
        double meltPerSecond = 25.0,
        double bluntDamageMultiplier = 1.0 - DefaultBluntResist,
        double meleeDamageMultiplier = 1.0 - DefaultMeleeResist,
        double damagedThresholdFraction = DefaultDamagedThresholdFraction,
        double refreezeDelaySeconds = DefaultRefreezeDelaySeconds)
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

        if (!double.IsFinite(bluntDamageMultiplier) || bluntDamageMultiplier < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bluntDamageMultiplier), bluntDamageMultiplier, "Blunt damage multiplier must be finite and non-negative.");
        }

        if (!double.IsFinite(meleeDamageMultiplier) || meleeDamageMultiplier < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(meleeDamageMultiplier), meleeDamageMultiplier, "Melee damage multiplier must be finite and non-negative.");
        }

        if (!double.IsFinite(damagedThresholdFraction) || damagedThresholdFraction <= 0 || damagedThresholdFraction > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(damagedThresholdFraction), damagedThresholdFraction, "Damaged threshold fraction must be finite and in (0, 1].");
        }

        if (!double.IsFinite(refreezeDelaySeconds) || refreezeDelaySeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(refreezeDelaySeconds), refreezeDelaySeconds, "Refreeze delay must be finite and non-negative.");
        }

        MaxHealth = maxHealth;
        FireDamageMultiplier = fireDamageMultiplier;
        MeltPerSecond = meltPerSecond;
        BluntDamageMultiplier = bluntDamageMultiplier;
        MeleeDamageMultiplier = meleeDamageMultiplier;
        DamagedThresholdFraction = damagedThresholdFraction;
        RefreezeDelaySeconds = refreezeDelaySeconds;
    }

    /// <summary>Starting health of each intact wall.</summary>
    public double MaxHealth { get; }

    /// <summary>Multiplier applied to <see cref="IceBlockerDamageKind.Fire"/> damage.</summary>
    public double FireDamageMultiplier { get; }

    /// <summary>Health removed per second when melting continuously.</summary>
    public double MeltPerSecond { get; }

    /// <summary>Multiplier applied to <see cref="IceBlockerDamageKind.Blunt"/> damage.</summary>
    public double BluntDamageMultiplier { get; }

    /// <summary>Multiplier applied to <see cref="IceBlockerDamageKind.Melee"/> damage.</summary>
    public double MeleeDamageMultiplier { get; }

    /// <summary>Fraction of max health at or below which a wall enters <see cref="IceBlockerState.Damaged"/>.</summary>
    public double DamagedThresholdFraction { get; }

    /// <summary>Seconds before a broken or melted wall refreezes back to <see cref="IceBlockerState.Intact"/>.</summary>
    public double RefreezeDelaySeconds { get; }

    /// <summary>Default server-side rules for ice blockers.</summary>
    public static IceBlockerRules Default { get; } = new();

    /// <summary>Creates rules populated from an extracted <see cref="IceBlocker"/> record, falling back to <paramref name="fallback"/> for unset values.</summary>
    /// <param name="blocker">Extracted <c>AIceBlockerActor</c> data.</param>
    /// <param name="fallback">Default rules for any field not set on the extracted actor; defaults to <see cref="Default"/>.</param>
    /// <remarks>Resist values represent the damage share removed, converted uniformly with <c>1 - resist</c>.</remarks>
    public static IceBlockerRules FromExtracted(IceBlocker blocker, IceBlockerRules? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(blocker);
        IceBlockerRules basis = fallback ?? Default;
        return new IceBlockerRules(
            maxHealth: basis.MaxHealth,
            fireDamageMultiplier: MultiplierFromResist(blocker.FireResistAmount, basis.FireDamageMultiplier),
            meltPerSecond: basis.MeltPerSecond,
            bluntDamageMultiplier: MultiplierFromResist(blocker.BluntResistAmount, basis.BluntDamageMultiplier),
            meleeDamageMultiplier: MultiplierFromResist(blocker.MeleeResistAmount, basis.MeleeDamageMultiplier),
            damagedThresholdFraction: basis.DamagedThresholdFraction,
            refreezeDelaySeconds: blocker.RefreezeDelay ?? basis.RefreezeDelaySeconds);
    }

    private static double MultiplierFromResist(double? resist, double fallback) =>
        resist is { } value ? Math.Max(0.0, 1.0 - value) : fallback;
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
/// <param name="BlockFraction">Blocking fraction for the current state (<c>1.0</c> intact, <c>0.5</c> damaged, <c>0.0</c> cleared).</param>
/// <param name="RefreezeRemainingSeconds">Seconds until a cleared wall refreezes; <c>0</c> when standing or disabled.</param>
public sealed record IceBlockerSnapshot(
    int Index,
    string Id,
    string Cell,
    string Actor,
    IceBlockerState State,
    double Health,
    double MaxHealth,
    bool IsBlocking,
    double DamageFraction,
    double BlockFraction,
    double RefreezeRemainingSeconds);

/// <summary>
/// Server-side state of a map's breakable/meltable ice blockers (such as the 14 walls on Pendola Pass
/// noted in <c>docs/content-map/categories/maps.md</c>).
/// </summary>
/// <remarks>
/// Tracks intact/damaged (50% half-blocking)/broken/melted transitions, blunt/melee resistance, fire-scaled
/// damage, continuous melting, 7-minute default refreezing, reset hooks, diagnostics, and pending cleared
/// placement indices for <c>CollisionWorld</c>. Client replication and raid spawning wait on a
/// <c>GameDataExtract</c> reader for <c>FrozenTrail_01_P</c>.
/// </remarks>
public sealed class IceBlockerStates
{
    /// <summary>Number of ice blocker walls on Pendola Pass documented in the content map.</summary>
    public const int PendolaWallCount = 14;

    // Maximum distance (cm) between an extracted actor/box origin and a collision placement in the same cell to link them.
    private const double PlacementMatchToleranceCm = 5.0;

    private readonly IceBlockerPlacement[] _placements;
    private readonly IceBlockerRules[] _rules;
    private readonly IceBlockerState[] _states;
    private readonly double[] _health;
    private readonly double[] _refreezeRemaining;
    private readonly FrozenDictionary<string, int> _byId;
    private readonly FrozenDictionary<(string Cell, string Actor), int> _byActor;
    private readonly Dictionary<ulong, int> _byNetworkActor = [];
    private readonly List<int> _gonePlacements = [];

    /// <summary>Creates ice blocker state for the given placements sharing one rule set.</summary>
    /// <param name="placements">The ice blockers to track.</param>
    /// <param name="rules">Health, damage, melt, and refreeze tuning; defaults to <see cref="IceBlockerRules.Default"/>.</param>
    public IceBlockerStates(IReadOnlyList<IceBlockerPlacement> placements, IceBlockerRules? rules = null)
        : this(placements, UniformRules(placements, rules ?? IceBlockerRules.Default))
    {
    }

    /// <summary>Creates ice blocker state where each wall carries its own rules.</summary>
    /// <param name="placements">The ice blockers to track.</param>
    /// <param name="rules">Per-wall rules; must match <paramref name="placements"/> in length.</param>
    private IceBlockerStates(IReadOnlyList<IceBlockerPlacement> placements, IReadOnlyList<IceBlockerRules> rules)
    {
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentNullException.ThrowIfNull(rules);
        if (rules.Count != placements.Count)
        {
            throw new ArgumentException($"Expected {placements.Count} rule entries, got {rules.Count}.", nameof(rules));
        }

        _placements = [.. placements];
        _rules = [.. rules];
        _states = new IceBlockerState[_placements.Length];
        _health = new double[_placements.Length];
        _refreezeRemaining = new double[_placements.Length];
        for (int index = 0; index < _placements.Length; index++)
        {
            _health[index] = _rules[index].MaxHealth;
        }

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

    /// <summary>Builds <see cref="IceBlockerStates"/> from extracted <see cref="IceBlocker"/> actors.</summary>
    /// <param name="extracted">Extracted <c>AIceBlockerActor</c> rows from map data.</param>
    /// <param name="rules">Override rules applied to every wall; when null, each wall derives its own rules from its extracted data.</param>
    /// <param name="map">Optional map collision used to link each wall's <see cref="IceBlockerPlacement.Placement"/> index.</param>
    public static IceBlockerStates FromExtracted(IReadOnlyList<IceBlocker> extracted, IceBlockerRules? rules = null, MapCollision? map = null)
    {
        ArgumentNullException.ThrowIfNull(extracted);
        IceBlockerPlacement[] placements = new IceBlockerPlacement[extracted.Count];
        IceBlockerRules[] perWallRules = new IceBlockerRules[extracted.Count];
        for (int index = 0; index < extracted.Count; index++)
        {
            IceBlocker blocker = extracted[index];
            int placement = map is null ? -1 : FindPlacement(map, blocker);
            placements[index] = new IceBlockerPlacement($"{blocker.Cell}:{blocker.Actor}", blocker.Cell, blocker.Actor, placement, blocker.Location);
            perWallRules[index] = rules ?? IceBlockerRules.FromExtracted(blocker);
        }

        IceBlockerStates states = new(placements, perWallRules);
        for (int index = 0; index < extracted.Count; index++)
        {
            if (extracted[index].CurrentIceBlockerState is not { } initial)
            {
                continue;
            }

            states._states[index] = initial switch
            {
                IceBlockerInitialState.Damaged => IceBlockerState.Damaged,
                IceBlockerInitialState.Destroyed => IceBlockerState.Broken,
                _ => IceBlockerState.Intact,
            };
        }

        return states;
    }

    /// <summary>Returns the rules governing one wall.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    public IceBlockerRules RulesOf(int index) => _rules[index];

    /// <summary>Associates a replicated network actor id with a tracked wall so client-reported bullet hits resolve directly.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    /// <param name="actor">Network actor id; <c>0</c> is ignored.</param>
    public void RegisterNetworkActor(int index, ulong actor)
    {
        if (index < 0 || index >= _placements.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "Blocker index out of range.");
        }

        if (actor != 0)
        {
            _byNetworkActor[actor] = index;
        }
    }

    /// <summary>Looks up a blocker index by its replicated network actor id.</summary>
    /// <param name="actor">Client-reported network actor id.</param>
    /// <returns>The zero-based index, or <c>-1</c> if <paramref name="actor"/> is <c>0</c> or unregistered.</returns>
    public int FindByNetworkActor(ulong actor) => actor == 0 ? -1 : _byNetworkActor.GetValueOrDefault(actor, -1);

    private static IceBlockerRules[] UniformRules(IReadOnlyList<IceBlockerPlacement> placements, IceBlockerRules rules)
    {
        ArgumentNullException.ThrowIfNull(placements);
        IceBlockerRules[] perWall = new IceBlockerRules[placements.Count];
        Array.Fill(perWall, rules);
        return perWall;
    }

    private static int FindPlacement(MapCollision map, IceBlocker blocker)
    {
        int best = FindClosestInCell(map, blocker.Cell, blocker.Location);
        if (best >= 0 || blocker.CollisionBoxWhole is not { } box)
        {
            return best;
        }

        return FindClosestInCell(map, blocker.Cell, box.Center);
    }

    private static int FindClosestInCell(MapCollision map, string cell, Vector3D target)
    {
        if (string.IsNullOrEmpty(cell))
        {
            return -1;
        }

        double bestDistanceSq = PlacementMatchToleranceCm * PlacementMatchToleranceCm;
        int best = -1;
        for (int index = 0; index < map.Placements.Length; index++)
        {
            BodyPlacement placement = map.Placements[index];
            if (!string.Equals(map.Cells[placement.CellIndex].PackageName, cell, StringComparison.Ordinal))
            {
                continue;
            }

            double dx = target.X - placement.Translation.X;
            double dy = target.Y - placement.Translation.Y;
            double dz = target.Z - placement.Translation.Z;
            double distanceSq = (dx * dx) + (dy * dy) + (dz * dz);
            if (distanceSq <= bestDistanceSq)
            {
                bestDistanceSq = distanceSq;
                best = index;
            }
        }

        return best;
    }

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

    /// <summary>Finds the nearest blocking wall within <paramref name="maxDistance"/> centimetres of <paramref name="point"/>.</summary>
    /// <param name="point">World-space hit position in centimetres.</param>
    /// <param name="maxDistance">Maximum distance from the wall's placement location in centimetres.</param>
    /// <returns>The zero-based wall index, or <c>-1</c> if no blocking wall with a known location is in range.</returns>
    public int FindNearestBlocking(Vector3D point, double maxDistance)
    {
        if (!double.IsFinite(maxDistance) || maxDistance < 0)
        {
            return -1;
        }

        double bestDistanceSq = maxDistance * maxDistance;
        int best = -1;
        for (int index = 0; index < _placements.Length; index++)
        {
            if (!IsBlockingState(_states[index]) || _placements[index].Location is not { } location)
            {
                continue;
            }

            double dx = point.X - location.X;
            double dy = point.Y - location.Y;
            double dz = point.Z - location.Z;
            double distanceSq = (dx * dx) + (dy * dy) + (dz * dz);
            if (distanceSq <= bestDistanceSq)
            {
                bestDistanceSq = distanceSq;
                best = index;
            }
        }

        return best;
    }

    /// <summary>Current state of a blocker.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    public IceBlockerState StateOf(int index) => _states[index];

    /// <summary>Remaining health of a blocker.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    public double HealthOf(int index) => _health[index];

    /// <summary>Seconds remaining until a cleared blocker refreezes, or <c>0</c> if standing or disabled.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    public double RefreezeRemainingOf(int index) => _refreezeRemaining[index];

    /// <summary>Blocking fraction for a blocker's current state (<c>1.0</c> intact, <c>0.5</c> damaged, <c>0.0</c> cleared).</summary>
    /// <param name="index">Zero-based blocker index.</param>
    public double BlockFractionOf(int index) => BlockFractionFor(_states[index]);

    /// <summary>Whether a blocker currently blocks movement, ARCs, and bullets.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    public bool IsBlocking(int index) => IsBlockingState(_states[index]);

    /// <summary>Applies damage to a blocker.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    /// <param name="amount">Raw damage amount; non-positive or non-finite values are ignored.</param>
    /// <param name="kind">Damage kind; blunt/melee resist, fire scales up and clears as <see cref="IceBlockerState.Melted"/>.</param>
    /// <returns>Outcome describing whether the hit applied and whether it cleared the wall.</returns>
    public IceBlockerHitOutcome ApplyDamage(int index, double amount, IceBlockerDamageKind kind = IceBlockerDamageKind.Physical)
    {
        if (!double.IsFinite(amount) || amount <= 0)
        {
            IceBlockerState current = _states[index];
            return new IceBlockerHitOutcome(false, current, current, _health[index], false);
        }

        IceBlockerRules rules = _rules[index];
        double scaled = amount * (kind switch
        {
            IceBlockerDamageKind.Blunt => rules.BluntDamageMultiplier,
            IceBlockerDamageKind.Melee => rules.MeleeDamageMultiplier,
            IceBlockerDamageKind.Fire => rules.FireDamageMultiplier,
            _ => 1.0,
        });
        IceBlockerState cleared = kind == IceBlockerDamageKind.Fire ? IceBlockerState.Melted : IceBlockerState.Broken;
        return ApplyHealthLoss(index, scaled, cleared);
    }

    /// <summary>Applies continuous melting over an elapsed duration.</summary>
    /// <param name="index">Zero-based blocker index.</param>
    /// <param name="seconds">Elapsed melting duration in seconds; non-positive or non-finite values are ignored.</param>
    /// <returns>Outcome describing whether melting applied and whether the wall melted through.</returns>
    public IceBlockerHitOutcome Melt(int index, double seconds)
    {
        IceBlockerRules rules = _rules[index];
        if (!double.IsFinite(seconds) || seconds <= 0 || rules.MeltPerSecond <= 0)
        {
            IceBlockerState current = _states[index];
            return new IceBlockerHitOutcome(false, current, current, _health[index], false);
        }

        double rawMelt = seconds * rules.MeltPerSecond;
        return ApplyHealthLoss(index, rawMelt, IceBlockerState.Melted);
    }

    /// <summary>Advances refreeze timers on cleared walls and restores any wall whose timer elapses.</summary>
    /// <param name="seconds">Elapsed time in seconds; non-positive or non-finite values are ignored.</param>
    /// <returns>Indices of walls that refroze back to <see cref="IceBlockerState.Intact"/> on this call.</returns>
    public IReadOnlyList<int> Advance(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            return [];
        }

        List<int>? refrozen = null;
        for (int index = 0; index < _states.Length; index++)
        {
            if (IsBlockingState(_states[index]) || _rules[index].RefreezeDelaySeconds <= 0 || _refreezeRemaining[index] <= 0)
            {
                continue;
            }

            _refreezeRemaining[index] -= seconds;
            if (_refreezeRemaining[index] > 0)
            {
                continue;
            }

            Reset(index);
            (refrozen ??= []).Add(index);
        }

        return refrozen ?? (IReadOnlyList<int>)[];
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
        _health[index] = _rules[index].MaxHealth;
        _refreezeRemaining[index] = 0.0;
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
        for (int index = 0; index < _health.Length; index++)
        {
            _health[index] = _rules[index].MaxHealth;
        }

        Array.Fill(_refreezeRemaining, 0.0);
        _gonePlacements.Clear();
    }

    /// <summary>Captures a diagnostic snapshot of all blockers.</summary>
    public IReadOnlyList<IceBlockerSnapshot> Snapshot()
    {
        IceBlockerSnapshot[] snapshots = new IceBlockerSnapshot[_placements.Length];
        for (int index = 0; index < _placements.Length; index++)
        {
            IceBlockerPlacement placement = _placements[index];
            IceBlockerRules rules = _rules[index];
            IceBlockerState state = _states[index];
            double health = _health[index];
            double fraction = Math.Clamp(1.0 - (health / rules.MaxHealth), 0.0, 1.0);
            snapshots[index] = new IceBlockerSnapshot(
                index,
                placement.Id,
                placement.Cell,
                placement.Actor,
                state,
                health,
                rules.MaxHealth,
                IsBlockingState(state),
                fraction,
                BlockFractionFor(state),
                _refreezeRemaining[index]);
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

        IceBlockerRules rules = _rules[index];
        double remaining = Math.Max(0.0, _health[index] - loss);
        _health[index] = remaining;

        if (remaining > 0)
        {
            IceBlockerState next = remaining <= rules.MaxHealth * rules.DamagedThresholdFraction ? IceBlockerState.Damaged : IceBlockerState.Intact;
            _states[index] = next;
            return new IceBlockerHitOutcome(true, previous, next, remaining, false);
        }

        _states[index] = clearedState;
        _refreezeRemaining[index] = rules.RefreezeDelaySeconds;
        int placement = _placements[index].Placement;
        if (placement >= 0)
        {
            _gonePlacements.Add(placement);
        }

        return new IceBlockerHitOutcome(true, previous, clearedState, 0.0, true);
    }

    private static bool IsBlockingState(IceBlockerState state) => state is IceBlockerState.Intact or IceBlockerState.Damaged;

    private static double BlockFractionFor(IceBlockerState state) => state switch
    {
        IceBlockerState.Intact => 1.0,
        IceBlockerState.Damaged => 0.5,
        _ => 0.0,
    };
}
