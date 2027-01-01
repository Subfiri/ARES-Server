using System.Globalization;
using System.Numerics;
using Ares.Common.Game.Players;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>A downed raider's flare, or one that looks like it: the launcher above the character, then the flare it launches.</summary>
/// <param name="Index">Index in <see cref="WorldFlares.All"/>.</param>
/// <param name="Launcher">The launcher actor (dynamic id); the flare actor takes the next id (<see cref="Flare"/>).</param>
/// <param name="Player">User id of the downed raider.</param>
/// <param name="Pawn">The downed raider's character, the launcher's attach parent.</param>
/// <param name="FiredAt">Raid clock at which the launcher spawned.</param>
/// <param name="LauncherLocation">Where the launcher spawned: its attach offset above the character's root.</param>
/// <param name="Drift">Unit horizontal direction the flare drifts in.</param>
/// <param name="PeakSideSpeed">The flare's peak sideways speed, in centimetres per second.</param>
public sealed record WorldFlare(int Index, ulong Launcher, long Player, ulong Pawn, double FiredAt, Vector3D LauncherLocation, Vector3D Drift, double PeakSideSpeed)
{
    /// <summary>The flare actor.</summary>
    public ulong Flare => Launcher + 2;

    /// <summary>How long clients let it burn (<c>TotalTime</c>), in seconds. One that burns longer also exists longer.</summary>
    public double TotalTime { get; init; } = DownedFlares.TotalTime;

    /// <summary>Raid clock at which the launcher is destroyed.</summary>
    public double LauncherEndsAt => FiredAt + DownedFlares.LauncherLifetime;

    /// <summary>Raid clock at which the flare is launched.</summary>
    public double LaunchedAt => FiredAt + DownedFlares.FlareDelay;

    /// <summary>Where the flare was launched (the launcher's position then); null before the launch.</summary>
    public Vector3D? Origin { get; init; }

    /// <summary>Seconds after the launch at which a ceiling stopped the flare; null for a free flight.</summary>
    public double? StuckAfter { get; init; }

    /// <summary>Raid clock at which the flare is destroyed: after its lifetime, or once it fizzled out under a ceiling.</summary>
    public double EndsAt { get; init; } = double.PositiveInfinity;
}

/// <summary>Where a flare is and what its light does at a moment.</summary>
/// <param name="Location">Location.</param>
/// <param name="Velocity">Velocity, in centimetres per second.</param>
/// <param name="FizzleOutValue">The light's intensity while the flare fizzles out; null before that.</param>
public readonly record struct FlareState(Vector3D Location, Vector3D Velocity, double? FizzleOutValue);

/// <summary>
/// The flares of a raid's downed raiders. A raider going down fires one (<see cref="Fire"/>) unless their last one is less
/// than <see cref="DownedFlares.Cooldown"/> old: the launcher spawns attached above the character and launches the flare
/// <see cref="DownedFlares.FlareDelay"/> later from where it then is. The flare flies the operator's flight
/// (<see cref="DownedFlareFlight"/>), drifting in a random direction; a ceiling straight above stops it, and it fizzles out
/// there. Its actors are destroyed at the end of their lifetimes.
/// </summary>
public sealed class WorldFlares
{
    // Static ids of the launcher and flare class defaults: clear of the other static ranges.
    private const ulong FirstExportGuid = 0x3C0001;

    // Dynamic ids of the flares: far above the pickups and clear of the ARCs (from 0x10000000, 128 ids each).
    private const ulong FirstGuid = 0x20000000;
    private const ulong GuidStride = 4;

    // How far below a ceiling a flare stops, in centimetres.
    private const double CeilingClearance = 10;

    // Salt of the random generator of the flares' drift, so it differs from the raid's other draws of the same seed.
    private const int DriftSeedSalt = 0x464C4152;

    private readonly ReplicationContext _replication;
    private readonly WorldState _state;
    private readonly DownedFlareFlight _flight;
    private readonly CollisionWorld? _collision;
    private readonly Random _random;
    private readonly ObjectExports _exports;
    private readonly Dictionary<long, double> _lastFired = [];
    private readonly List<WorldFlare> _flares = [];
    private readonly List<string> _events = [];

    /// <summary>Creates the raid's empty set of flares.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="state">The raid's actors (the downed characters).</param>
    /// <param name="flight">How the flares fly.</param>
    /// <param name="collision">The raid's static collision, which stops flares under a ceiling; null for none.</param>
    /// <param name="seed">The raid's seed, from which the flares' drift is drawn.</param>
    public WorldFlares(ReplicationContext replication, WorldState state, DownedFlareFlight flight, CollisionWorld? collision, int seed)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _flight = flight ?? throw new ArgumentNullException(nameof(flight));
        _collision = collision;
        _random = new Random(seed ^ DriftSeedSalt);
        NamedExports exports = new(FirstExportGuid);
        LauncherArchetype = exports.Add(DownedFlares.Launcher.Archetype);
        FlareArchetype = exports.Add(DownedFlares.Flare.Archetype);
        _exports = exports.Build();
    }

    /// <summary>Static id of the launcher class default.</summary>
    public ulong LauncherArchetype { get; }

    /// <summary>Static id of the flare class default.</summary>
    public ulong FlareArchetype { get; }

    /// <summary>Every flare of the raid, also those destroyed, by index.</summary>
    public IReadOnlyList<WorldFlare> All => _flares;

    /// <summary>What happened to the flares, oldest first, one line each.</summary>
    public IReadOnlyList<string> Events => _events;

    /// <summary>
    /// Distance within which a launcher or flare is relevant to a player, in centimetres; null when both are relevant to
    /// every player (<see cref="DownedFlareFlight.CullDistance"/>).
    /// </summary>
    public double? CullDistance => _flight.CullDistance;

    /// <summary>Seconds between two movement updates of a flare.</summary>
    public double UpdateInterval => 1 / _flight.UpdatesPerSecond;

    /// <summary>
    /// Where a raider's character is when the flares need it (the launcher's position at the flare's launch): its root, or
    /// null when unknown. Unset, the flare launches where the launcher spawned.
    /// </summary>
    public Func<long, Vector3D?>? CharacterRoot { get; init; }

    /// <summary>
    /// A raider went down: their character fires a flare, unless their last flare is less than
    /// <see cref="DownedFlares.Cooldown"/> old.
    /// </summary>
    /// <param name="player">User id of the raider.</param>
    /// <param name="pawn">Their character.</param>
    /// <param name="root">The character's root (capsule centre).</param>
    /// <param name="now">Raid clock.</param>
    /// <returns>The flare, or null during the cooldown.</returns>
    public WorldFlare? Fire(long player, ulong pawn, Vector3D root, double now)
    {
        if (!double.IsFinite(now))
        {
            throw new ArgumentOutOfRangeException(nameof(now), now, "Raid time must be finite.");
        }

        if (_lastFired.TryGetValue(player, out double last) && now <= last + DownedFlares.Cooldown)
        {
            _events.Add(string.Create(CultureInfo.InvariantCulture, $"cooldown {player}: last flare {now - last:0.0} s ago"));
            return null;
        }

        _lastFired[player] = now;
        return Add(player, pawn, Above(root), now);
    }

    /// <summary>A flare goes up from a place without anybody being down there, as a Remote Raider Flare makes one.</summary>
    /// <param name="launcher">Where its launcher is.</param>
    /// <param name="now">Raid clock.</param>
    /// <param name="totalTime">The flare's <see cref="WorldFlare.TotalTime"/>.</param>
    /// <returns>The flare, which has no player and no character.</returns>
    public WorldFlare Launch(Vector3D launcher, double now, double totalTime)
    {
        WorldFlare flare = Add(0, 0, launcher, now) with { TotalTime = totalTime };
        _flares[flare.Index] = flare;
        return flare;
    }

    private WorldFlare Add(long player, ulong pawn, Vector3D launcher, double now)
    {
        double yaw = _random.NextDouble() * 2 * Math.PI;
        double peak = _flight.MinPeakSideSpeed + (_random.NextDouble() * (_flight.MaxPeakSideSpeed - _flight.MinPeakSideSpeed));
        WorldFlare flare = new(_flares.Count, FirstGuid + (GuidStride * (ulong)_flares.Count), player, pawn, now, launcher, new Vector3D(Math.Cos(yaw), Math.Sin(yaw), 0),
            peak);
        _flares.Add(flare);
        _events.Add($"fire #{flare.Index} by {player} at {Describe(flare.LauncherLocation)} guid 0x{flare.Launcher:x}");
        return flare;
    }

    /// <summary>Clears all active and recorded flares and cooldowns during world teardown.</summary>
    public void Clear()
    {
        _flares.Clear();
        _lastFired.Clear();
        _events.Clear();
    }

    /// <summary>Launches the flares whose launch time has come, from where their launcher is then.</summary>
    /// <param name="now">Raid clock.</param>
    public void Advance(double now)
    {
        if (!double.IsFinite(now))
        {
            throw new ArgumentOutOfRangeException(nameof(now), now, "Raid time must be finite.");
        }

        for (int index = 0; index < _flares.Count; index++)
        {
            WorldFlare flare = _flares[index];
            if (flare.Origin is not null || now < flare.LaunchedAt)
            {
                continue;
            }

            Vector3D origin = CharacterRoot?.Invoke(flare.Player) is { } root ? Above(root) : flare.LauncherLocation;
            double? stuck = StuckAfter(origin);
            _flares[index] = flare with
            {
                Origin = origin,
                StuckAfter = stuck,
                EndsAt = flare.LaunchedAt + (stuck is { } after
                    ? after + DownedFlares.TimeStuckThreshold + DownedFlares.FizzleOutTime
                    : _flight.LifetimeSeconds + flare.TotalTime - DownedFlares.TotalTime),
            };
            _events.Add(stuck is { } at
                ? string.Create(CultureInfo.InvariantCulture, $"launch #{index} at {Describe(origin)} under a ceiling, stuck after {at:0.00} s")
                : $"launch #{index} at {Describe(origin)}");
        }
    }

    /// <summary>Whether a flare's launcher still exists at a time.</summary>
    /// <param name="flare">The flare.</param>
    /// <param name="now">Raid clock.</param>
    /// <returns>True from its spawn until its lifetime ends.</returns>
    public static bool LauncherExists(WorldFlare flare, double now) => now >= flare.FiredAt && now < flare.LauncherEndsAt;

    /// <summary>Whether a flare exists at a time.</summary>
    /// <param name="flare">The flare.</param>
    /// <param name="now">Raid clock.</param>
    /// <returns>True from its launch until it is destroyed.</returns>
    public static bool FlareExists(WorldFlare flare, double now) => flare.Origin is not null && now >= flare.LaunchedAt && now < flare.EndsAt;

    /// <summary>Where a launched flare is at a time and what its light does.</summary>
    /// <param name="flare">The flare, launched.</param>
    /// <param name="now">Raid clock.</param>
    /// <returns>Its state.</returns>
    public FlareState State(WorldFlare flare, double now)
    {
        ArgumentNullException.ThrowIfNull(flare);
        if (!double.IsFinite(now))
        {
            throw new ArgumentOutOfRangeException(nameof(now), now, "Raid time must be finite.");
        }

        Vector3D origin = flare.Origin ?? throw new InvalidOperationException("The flare has not been launched");
        double seconds = Math.Max(0, now - flare.LaunchedAt);
        if (flare.StuckAfter is { } stuck && seconds >= stuck)
        {
            double fizzle = seconds - stuck - DownedFlares.TimeStuckThreshold;
            double? light = fizzle < 0 ? null : DownedFlares.LightIntensity * Math.Clamp(1 - (fizzle / DownedFlares.FizzleOutTime), 0, 1);
            return new FlareState(Position(flare, origin, stuck), default, light);
        }

        // At its launch the flare is at rest: its first update carries the climb.
        double side = flare.PeakSideSpeed * _flight.SideSpeedShare(seconds);
        Vector3D velocity = seconds < UpdateInterval ? default : new Vector3D(flare.Drift.X * side, flare.Drift.Y * side, _flight.VerticalSpeed(seconds));
        return new FlareState(Position(flare, origin, seconds), velocity, null);
    }

    /// <summary>Exports the launcher and flare class defaults by name; the client loads them.</summary>
    /// <param name="roots">Ids to export: <see cref="LauncherArchetype"/> and <see cref="FlareArchetype"/>.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ExportBunch(IReadOnlyList<ulong> roots) => Bunches.Exports(_exports, roots);

    /// <summary>
    /// Opens a launcher's channel: spawns it where it spawned in the raid, attached to the downed character when the client
    /// has that character (else it stays where it spawned).
    /// </summary>
    /// <param name="flare">The flare.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="attached">Whether the client has the downed character, so the launcher can name it.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch LauncherOpenBunch(WorldFlare flare, int channel, int sequence, bool attached)
    {
        ArgumentNullException.ThrowIfNull(flare);
        DownedFlareProperties properties = new()
        {
            Role = NetRole.Authority,
            RemoteRole = NetRole.SimulatedProxy,
            AttachParent = attached ? flare.Pawn : null,
            LocationOffset = attached ? DownedFlares.LauncherOffset : null,
            RelativeScale = attached ? DownedFlares.LauncherScale : null,
            TotalTime = flare.TotalTime,
        };
        ActorContentBlock actor = _replication.Encode(DownedFlares.LauncherActorClass, properties.ToValues(), attached ? _state.Objects([flare.Pawn]) : null);
        ActorSpawn spawn = new(flare.Launcher, LauncherArchetype, 0, flare.LauncherLocation);
        return new ActorInitialization(spawn, null, [actor]).ToBunch(channel, sequence, []);
    }

    /// <summary>
    /// Opens a flare's channel: spawns it where it is now at its spawn scale, moving as it moves now (a flare already on its
    /// way also carries its velocity in the spawn), with its light's fizzle-out once that started.
    /// </summary>
    /// <param name="flare">The flare, launched.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="now">Raid clock.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch FlareOpenBunch(WorldFlare flare, int channel, int sequence, double now)
    {
        FlareState state = State(flare, now);
        DownedFlareProperties properties = new()
        {
            Role = NetRole.Authority,
            RemoteRole = NetRole.SimulatedProxy,
            Movement = Movement(state),
            TotalTime = flare.TotalTime,
            FizzleOutValue = state.FizzleOutValue,
        };
        ActorContentBlock actor = _replication.Encode(DownedFlares.FlareActorClass, properties.ToValues());
        ActorSpawn spawn = new(flare.Flare, FlareArchetype, 0, state.Location)
        {
            Scale = DownedFlares.FlareScale,
            Velocity = state.Velocity == default ? null : state.Velocity,
        };
        return new ActorInitialization(spawn, null, [actor]).ToBunch(channel, sequence, []);
    }

    /// <summary>A flare's movement update, with its light's fizzle-out value once that started.</summary>
    /// <param name="state">The flare's state.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="movement">Whether the movement changed and goes too.</param>
    /// <returns>The bunch (unreliable).</returns>
    public ChannelBunch FlareUpdateBunch(FlareState state, int channel, bool movement)
    {
        DownedFlareProperties properties = new()
        {
            Movement = movement ? Movement(state) : null,
            FizzleOutValue = state.FizzleOutValue,
        };
        return Bunches.Actor(channel, _replication.Encode(DownedFlares.FlareActorClass, properties.ToValues()));
    }

    // A flare's replicated movement: a simulated body with its location and velocity.
    private static RepMovement Movement(FlareState state) => new(state.Location, default) { LinearVelocity = state.Velocity, RepPhysics = true };

    // Where the flare is a time after its launch: risen by the flight's height, drifted along its direction.
    private Vector3D Position(WorldFlare flare, Vector3D origin, double seconds)
    {
        double side = flare.PeakSideSpeed * _flight.SideDistanceShare(seconds);
        return new Vector3D(origin.X + (flare.Drift.X * side), origin.Y + (flare.Drift.Y * side), origin.Z + _flight.Height(seconds));
    }

    // How long a flare launched at a point climbs before the first ceiling straight above stops it; null when none stops it
    // below the flight's apex.
    private double? StuckAfter(Vector3D origin)
    {
        double apex = _flight.Apex;
        if (_collision?.Raycast(origin, Vector3.UnitZ, apex, CollisionChannel.PhysicsBody, CollisionComplexity.Simple) is not { } ceiling)
        {
            return null;
        }

        return _flight.TimeAtHeight(Math.Max(0, ceiling.Distance - CeilingClearance)) ?? 0;
    }

    private static Vector3D Above(Vector3D root) =>
        new(root.X + DownedFlares.LauncherOffset.X, root.Y + DownedFlares.LauncherOffset.Y, root.Z + DownedFlares.LauncherOffset.Z);

    private static string Describe(Vector3D location) => string.Create(CultureInfo.InvariantCulture, $"({location.X:0},{location.Y:0},{location.Z:0})");
}
