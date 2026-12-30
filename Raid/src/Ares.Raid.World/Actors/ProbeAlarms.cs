using System.Collections.Immutable;
using Ares.Raid.World.Loot;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>An ARC Probe calls ARCs for the raider who breaches it.</summary>
/// <param name="Wreck">Index of the probe.</param>
/// <param name="Player">User id of the raider.</param>
/// <param name="Number">Calls it made before.</param>
/// <param name="Location">Where it is.</param>
/// <param name="Alarm">Which ARCs it calls.</param>
public readonly record struct ProbeCall(int Wreck, long Player, int Number, Vector3D Location, ProbeAlarm Alarm);

/// <summary>
/// What the ARC Probes of a raid do when a raider starts to breach one (<see cref="ProbeAlarm"/>): they make noise for a while,
/// also once the raider lets go again, until they are open or take off; and some call ARCs, which is drawn once for each probe.
/// </summary>
public sealed class ProbeAlarms
{
    // Seconds between two moments ARCs can hear a probe at (UAINoiseEventComponent, which loops its event).
    private const double NoiseInterval = 1;

    private readonly HuskStates _wrecks;
    private readonly ImmutableArray<DynamicLootPlacement> _places;
    private readonly ProbeAlarm?[] _alarms;
    private readonly bool[] _calling;
    private readonly Watch[] _watches;
    private readonly bool _once;
    private readonly Queue<ProbeCall> _calls = [];
    private readonly Queue<Vector3D> _noises = [];

    /// <summary>The alarms of some probes.</summary>
    /// <param name="wrecks">What raiders do with the probes.</param>
    /// <param name="places">Where they are.</param>
    /// <param name="alarm">Finds the alarm of a class, null for one without.</param>
    /// <param name="once">Whether only the first breach of a probe sets its alarm off, and not each one that is started anew.</param>
    /// <param name="seed">The raid's seed.</param>
    internal ProbeAlarms(HuskStates wrecks, ImmutableArray<DynamicLootPlacement> places, Func<string, ProbeAlarm?> alarm, bool once, int seed)
    {
        _wrecks = wrecks;
        _places = places;
        _once = once;
        _alarms = [.. places.Select(place => alarm(place.Class))];
        _watches = new Watch[places.Length];
        Random random = new(seed);
        _calling = [.. _alarms.Select(own => own is not null && random.NextDouble() < own.CallChance)];
    }

    /// <summary>Notices the breaches raiders started, and lets the probes that make noise do so.</summary>
    /// <param name="world">Server world time.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            throw new ArgumentOutOfRangeException(nameof(world), world, "Server world time must be finite.");
        }

        for (int wreck = 0; wreck < _alarms.Length; wreck++)
        {
            if (_alarms[wreck] is { } alarm)
            {
                Advance(wreck, alarm, world);
            }
        }
    }

    /// <summary>Takes the next call for ARCs.</summary>
    /// <param name="call">The call.</param>
    /// <returns>False when there is none.</returns>
    public bool TryTakeCall(out ProbeCall call) => _calls.TryDequeue(out call);

    /// <summary>Takes the next noise ARCs can hear now.</summary>
    /// <param name="place">Where it comes from.</param>
    /// <returns>False when there is none.</returns>
    public bool TryTakeNoise(out Vector3D place) => _noises.TryDequeue(out place);

    private void Advance(int wreck, ProbeAlarm alarm, double world)
    {
        HuskState state = _wrecks.Get(wreck);
        ref Watch watch = ref _watches[wreck];
        if (state.Hold is { } hold && !watch.Held && !(_once && watch.Rang))
        {
            watch.Rang = true;
            watch.NoiseEndsAt = world + alarm.NoiseSeconds;
            watch.NextNoiseAt = world;
            if (_calling[wreck] && (watch.Calls == 0 || world >= watch.CallsAgainAt))
            {
                _calls.Enqueue(new ProbeCall(wreck, hold.Player, watch.Calls, _places[wreck].Location, alarm));
                watch.Calls++;
                watch.CallsAgainAt = world + alarm.CallCooldownSeconds;
            }
        }

        watch.Held = state.Hold is not null;
        if (state.Searchable || state.Locked || world >= watch.NoiseEndsAt || world < watch.NextNoiseAt)
        {
            return;
        }

        watch.NextNoiseAt = world + NoiseInterval;
        Vector3D offset = _places[wreck].Rotation.Rotate(alarm.NoisePlace);
        Vector3D place = _places[wreck].Location;
        _noises.Enqueue(new Vector3D(place.X + offset.X, place.Y + offset.Y, place.Z + offset.Z));
    }

    // What a probe did so far, and until when it makes noise.
    private struct Watch
    {
        public bool Held;
        public bool Rang;
        public int Calls;
        public double CallsAgainAt;
        public double NoiseEndsAt;
        public double NextNoiseAt;
    }
}
