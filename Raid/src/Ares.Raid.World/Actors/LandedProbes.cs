using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Loot;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Raid.World.Actors;

/// <summary>An ARC Probe that comes down during the raid.</summary>
/// <param name="StartsAt">Seconds after the raid's start it begins to come down.</param>
/// <param name="Place">Where it stands then, and its class.</param>
public readonly record struct ProbeLanding(double StartsAt, DynamicLootPlacement Place);

/// <summary>A probe that is there, on its way down or on its way up.</summary>
/// <param name="State">What it is doing.</param>
/// <param name="DescendsAt">Server world time it began to come down.</param>
/// <param name="LiftsOffAt">Server world time it took off, or null while it has not.</param>
public readonly record struct LandedProbeMoment(LandedProbeState State, double DescendsAt, double? LiftsOffAt);

/// <summary>
/// The ARC Probes that land on the map in one raid. When and where each comes down is drawn at the raid's start. A probe stays
/// for some minutes and takes off again; while someone breaches it, its time stands still, and an open one stays for good. Raiders
/// use them like crashed ones (<see cref="HuskStates"/>).
/// </summary>
public sealed class LandedProbes
{
    // Salts of the random generators, so they differ from the raid's other draws of the same seed.
    private const int LandingSalt = 0x4C50524F;
    private const int LootSalt = 0x4C504C4F;
    private const int AlarmSalt = 0x4C50414C;

    private readonly ImmutableArray<ProbeLanding> _landings;
    private readonly ImmutableArray<LandedProbe> _kinds;
    private readonly Phase?[] _phases;
    private readonly bool[] _gone;
    private readonly Queue<int> _touchedDown = [];

    private LandedProbes(ImmutableArray<ProbeLanding> landings, ImmutableArray<LandedProbe> kinds, Husks wrecks, HuskStates states, int seed)
    {
        _landings = landings;
        _kinds = kinds;
        _phases = new Phase?[landings.Length];
        _gone = new bool[landings.Length];
        States = states;
        Models = wrecks.Models;
        Alarms = new ProbeAlarms(states, [.. landings.Select(landing => landing.Place)], type => kinds.First(kind => kind.Probe.Husk.Class == type).Probe.Alarm, once: true, seed ^ AlarmSalt);
        for (int probe = 0; probe < landings.Length; probe++)
        {
            states.SetLocked(probe, locked: true);
        }
    }

    /// <summary>The probes of a raid. The same seed gives the same ones.</summary>
    /// <param name="kinds">The kinds of probes, by class.</param>
    /// <param name="map">The map's data.</param>
    /// <param name="round">The content query of the raid's round.</param>
    /// <param name="timer">The raid's timer, for how long the raid lasts.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <param name="fill">Draws what is in a container of a kind of probe at a place.</param>
    /// <returns>The probes, or null in a raid without any.</returns>
    public static LandedProbes? Of(IReadOnlyDictionary<string, LandedProbe> kinds, MapData map, GameplayTagQuery round, RaidTimer timer, IReadOnlyCollection<string> activeDataLayers,
        int seed, Func<HuskModel, BeaconContainer, Vector3D, Random, IReadOnlyList<ContainerItem?>> fill)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(timer);
        ImmutableArray<ProbeLanding> landings = Plan([.. map.ProbeLandings.Where(activity => kinds.ContainsKey(activity.Class))], round, timer, activeDataLayers, seed);
        Husks wrecks = CrashedArcs.Wrecks([.. landings.Select(landing => landing.Place)], type => kinds[type].Probe);
        return HuskStates.Of(wrecks, activeDataLayers, seed ^ LootSalt, fill) is { } states
            ? new LandedProbes(landings, [.. landings.Select(landing => kinds[landing.Place.Class])], wrecks, states, seed)
            : null;
    }

    /// <summary>
    /// When and where probes come down in a raid. Each activity of the round draws the time to its next probe anew after every
    /// one, and goes round its places in an order of its own; they all share the places, and none is used twice.
    /// </summary>
    /// <param name="activities">The map's landings.</param>
    /// <param name="round">The content query of the raid's round.</param>
    /// <param name="timer">The raid's timer, for how long the raid lasts.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <returns>The probes, in the order they come down.</returns>
    public static ImmutableArray<ProbeLanding> Plan(IReadOnlyList<ProbeLandings> activities, GameplayTagQuery round, RaidTimer timer, IReadOnlyCollection<string> activeDataLayers, int seed)
    {
        ArgumentNullException.ThrowIfNull(activities);
        ArgumentNullException.ThrowIfNull(timer);
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        Random random = new(seed ^ LandingSalt);
        double midpoint = timer.Length - timer.GracePeriod - Between(random, LandedProbeClasses.MidpointMinSecondsBeforeEnd, LandedProbeClasses.MidpointMaxSecondsBeforeEnd);
        Round[] rounds =
        [
            .. activities.Where(activity => activity.ActivationEvent is null or LandedProbeClasses.MidpointEvent && DynamicLootRuns.InRound(activity.Rounds, round))
                .Select(activity => new Round(activity, [.. activity.Spots.Where(spot => spot.DataLayer is null || activeDataLayers.Contains(spot.DataLayer))], random)
                {
                    NextAt = (activity.ActivationEvent is null ? 0 : Math.Max(0, midpoint)) + Between(random, activity.MinSeconds, activity.MaxSeconds),
                }),
        ];
        HashSet<(string Cell, string Actor)> taken = [];
        List<ProbeLanding> landings = [];
        while (rounds.Where(activity => activity.StartsAt < timer.Length).MinBy(activity => activity.NextAt) is { } next)
        {
            if (next.Take(taken) is not { } spot)
            {
                // Places are never freed again, so it is done for good.
                next.NextAt = double.PositiveInfinity;
                continue;
            }

            landings.Add(new ProbeLanding(next.StartsAt, new DynamicLootPlacement(next.Activity.Class, spot.Location, new Rotator(0, Between(random, -180, 180), 0))));
            next.NextAt += Between(random, next.Activity.MinSeconds, next.Activity.MaxSeconds);
        }

        return [.. landings.OrderBy(landing => landing.StartsAt)];
    }

    /// <summary>What raiders did with them, by probe index.</summary>
    public HuskStates States { get; }

    /// <summary>Their noise, and their calls for ARCs.</summary>
    public ProbeAlarms Alarms { get; }

    /// <summary>The kinds of probe in the raid.</summary>
    public ImmutableArray<HuskModel> Models { get; }

    /// <summary>What they put in the way while they stand.</summary>
    public IEnumerable<Arrival> Arrivals => _landings.Select((landing, probe) =>
        new Arrival(landing.Place.Class[..landing.Place.Class.LastIndexOf('.')], landing.Place.Location, landing.Place.Rotation, () => Stands(probe)));

    /// <summary>When and where a probe comes down.</summary>
    /// <param name="probe">Probe index, in the order they come down.</param>
    /// <returns>The landing.</returns>
    public ProbeLanding Landing(int probe) => _landings[probe];

    /// <summary>A probe now.</summary>
    /// <param name="probe">Probe index.</param>
    /// <returns>What it is doing, or null before it comes and once it is gone.</returns>
    public LandedProbeMoment? Get(int probe) => _phases[probe] is { } phase ? new LandedProbeMoment(phase.State, phase.DescendsAt, phase.LiftsOffAt) : null;

    /// <summary>Whether a probe stands at its place.</summary>
    /// <param name="probe">Probe index.</param>
    /// <returns>False while it comes down or takes off, before that and after.</returns>
    public bool Stands(int probe) => _phases[probe] is { State: not (LandedProbeState.Landing or LandedProbeState.Launched) };

    /// <summary>Server world time a probe was or will be down.</summary>
    /// <param name="probe">Probe index of one that is there.</param>
    /// <param name="moment">The probe.</param>
    /// <returns>The time.</returns>
    public double LandsAt(int probe, LandedProbeMoment moment) => moment.DescendsAt + _kinds[probe].LandingSeconds;

    /// <summary>Takes the oldest probe index that just finished landing.</summary>
    /// <param name="probe">Probe index.</param>
    /// <returns>False when none just landed.</returns>
    public bool TryTakeLanding(out int probe) => _touchedDown.TryDequeue(out probe);

    /// <summary>The touchdown impact of probe <paramref name="probe"/>.</summary>
    /// <param name="probe">Probe index.</param>
    /// <returns>The impact.</returns>
    public BeaconImpact LandingImpact(int probe) => _kinds[probe].Landing ?? LandedProbeClasses.DefaultLandingImpact;

    /// <summary>Moves the probes on to where the time puts them, with what raiders did to them.</summary>
    /// <param name="world">Server world time.</param>
    /// <param name="elapsed">Seconds since the raid's start.</param>
    public void Advance(double world, double elapsed)
    {
        States.Advance(world);
        for (int probe = 0; probe < _phases.Length; probe++)
        {
            if (_phases[probe] is null && !_gone[probe] && elapsed >= _landings[probe].StartsAt)
            {
                double descendsAt = world - (elapsed - _landings[probe].StartsAt);
                _phases[probe] = new Phase(LandedProbeState.Landing, descendsAt, descendsAt + _kinds[probe].LandingSeconds, null, default, 0);
            }

            while (_phases[probe] is { } phase && Changes(probe, phase, world))
            {
                Phase? next = Next(probe, phase, world);
                if (phase.State == LandedProbeState.Landing && next is { State: not LandedProbeState.Landing })
                {
                    _touchedDown.Enqueue(probe);
                }

                _phases[probe] = next;
                _gone[probe] = _phases[probe] is null;
                States.SetLocked(probe, !Stands(probe));
            }
        }

        Alarms.Advance(world);
    }

    private static double Between(Random random, double min, double max) => min + ((max - min) * random.NextDouble());

    // Whether a probe goes on to its next state: raiders come first, then its time.
    private bool Changes(int probe, Phase phase, double world)
    {
        HuskState wreck = States.Get(probe);
        return phase.State switch
        {
            LandedProbeState.Breached => false,
            LandedProbeState.Breaching => wreck.Hold is null,
            _ => wreck.Searchable || wreck.Hold is not null || world >= phase.EndsAt,
        };
    }

    private Phase? Next(int probe, Phase phase, double world)
    {
        HuskState wreck = States.Get(probe);
        return phase switch
        {
            _ when wreck.Searchable => phase with { State = LandedProbeState.Breached },
            { State: LandedProbeState.Breaching } => phase with { State = phase.Before, EndsAt = world + phase.Left },
            _ when wreck.Hold is not null => phase with { State = LandedProbeState.Breaching, Before = phase.State, Left = Math.Max(0, phase.EndsAt - world) },
            { State: LandedProbeState.Landing } => phase with { State = LandedProbeState.Active, EndsAt = phase.EndsAt + LandedProbeClasses.ActiveSeconds },
            { State: LandedProbeState.Active } => phase with { State = LandedProbeState.Finalizing, EndsAt = phase.EndsAt + LandedProbeClasses.FinalizingSeconds },
            { State: LandedProbeState.Finalizing } => phase with { State = LandedProbeState.Leaving, EndsAt = phase.EndsAt + LandedProbeClasses.LeavingSeconds },
            { State: LandedProbeState.Leaving } => phase with { State = LandedProbeState.Launched, LiftsOffAt = phase.EndsAt, EndsAt = phase.EndsAt + _kinds[probe].LiftoffSeconds },
            _ => null,
        };
    }

    // What a probe is doing: until when unless a raider disturbs it, and what goes on once one lets go of it, with the seconds it had left.
    private readonly record struct Phase(LandedProbeState State, double DescendsAt, double EndsAt, double? LiftsOffAt, LandedProbeState Before, double Left);

    // An activity that brings probes, while the landings are drawn.
    private sealed class Round
    {
        private readonly ProbeSpot[] _spots;
        private int _last;

        public Round(ProbeLandings activity, ProbeSpot[] spots, Random random)
        {
            Activity = activity;
            _spots = spots;
            random.Shuffle(spots);
        }

        public ProbeLandings Activity { get; }

        public double NextAt { get; set; }

        public double StartsAt => NextAt + Activity.ApproachSeconds;

        // The next place nobody used, going round from the one after the last; the first pick starts at the second place.
        public ProbeSpot? Take(HashSet<(string Cell, string Actor)> taken)
        {
            for (int step = 1; step <= _spots.Length; step++)
            {
                int place = (_last + step) % _spots.Length;
                if (!taken.Add((_spots[place].Cell, _spots[place].Actor)))
                {
                    continue;
                }

                _last = place;
                return _spots[place];
            }

            return null;
        }
    }
}
