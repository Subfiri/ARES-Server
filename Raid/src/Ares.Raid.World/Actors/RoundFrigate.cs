using System.Collections.Immutable;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The Frigate a map condition brings to a raid (<see cref="RoundConfiguration.Frigate"/>): which of the map's places it
/// stays over, and when it comes down there. The ship is a level of its own: most maps place it, far from where it stays,
/// and clients have it with the map; on the others they are told to load it. They see it from its arrival on. Once
/// it has come down it is solid (<see cref="Arrival"/>), with its doors and hatches as its level has them. From then
/// on its cannon (<see cref="Cannon"/>) shells the ground below, and wind blows behind its exhausts (<see cref="WindOn"/>).
/// The server knows no more of what is aboard.
/// </summary>
public sealed class RoundFrigate
{
    // Keeps the pick apart from the raid's others.
    private const int PoseSalt = 0x46726967;

    private readonly FrigateArrival _arrival;
    private readonly ShipWind? _wind;
    private bool _stands;

    private RoundFrigate(FrigateArrival arrival, string level, ImmutableArray<PlacedLevel> placed, FrigatePose pose)
    {
        _arrival = arrival;
        Level = level;
        LevelPackage = LevelPackageOf(arrival, level, placed);
        Pose = pose;
        _wind = arrival.Winds is { } winds ? new ShipWind(winds, pose) : null;
    }

    /// <summary>The place the ship stays over.</summary>
    public FrigatePose Pose { get; }

    /// <summary>Whether the map places the ship. A client told to load it as well would have two, and hide only the map's until the arrival.</summary>
    public bool Placed => LevelPackage == LevelFile;

    /// <summary>Name the clients give the ship's level when they are told to load it.</summary>
    public string Level { get; }

    /// <summary>
    /// The raid's name of the ship's level: the package the clients load it as, or <see cref="LevelFile"/> when the map
    /// places it, as each client then has it under a name of its own.
    /// </summary>
    public string LevelPackage { get; }

    /// <summary>Package the clients load the ship's level from.</summary>
    public string LevelFile => _arrival.Level;

    /// <summary>Seconds the ship takes to come down.</summary>
    public double DescentSeconds => _arrival.DescentSeconds;

    /// <summary>World time the ship starts to come down, in seconds; null until the raid has started.</summary>
    public double? EntersAt { get; private set; }

    /// <summary>World time the ship has come down, in seconds; null until the raid has started.</summary>
    public double? LandsAt => EntersAt + DescentSeconds;

    /// <summary>The ship at its place, in the way once it has come down, not while it does.</summary>
    public Arrival Arrival => new(LevelFile, Pose.Location, new Rotator(0, Pose.Yaw, 0), () => _stands);

    /// <summary>Where the ship's cannon hangs once it has come down, in world centimetres, and how it is turned; null for a ship without one.</summary>
    public (Vector3D Location, Rotator Rotation)? Cannon
    {
        get
        {
            if (_arrival.CannonMount is not { } mount)
            {
                return null;
            }

            Quaternion ship = ArcHoverMath.FromRotator(Arrival.Rotation);
            return ((Double3.From(Pose.Location) + ArcHoverMath.Rotate(ship, Double3.From(mount.Translation))).ToVector3D(), ArcHoverMath.ToRotator(ArcHoverMath.Multiply(ship, mount.Rotation)));
        }
    }

    /// <summary>The Frigate of a raid.</summary>
    /// <param name="round">The raid's round configuration.</param>
    /// <param name="poses">The places of the map it can stay over.</param>
    /// <param name="placed">The levels the cells of the map place.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <returns>The ship, or null when the round brings none or the map has no place for it.</returns>
    public static RoundFrigate? Of(RoundConfiguration round, ImmutableArray<FrigatePose> poses, ImmutableArray<PlacedLevel> placed, int seed)
    {
        ArgumentNullException.ThrowIfNull(round);
        return LevelOf(round) is { } level && !poses.IsDefaultOrEmpty
            ? new RoundFrigate(round.Frigate!, level, placed, poses[new Random(seed ^ PoseSalt).Next(poses.Length)])
            : null;
    }

    /// <summary>The name clients give the ship's level: that of the actor that brings it, then that of the level itself.</summary>
    /// <param name="round">A round configuration, or null for none.</param>
    /// <returns>The name, or null for a round without a ship.</returns>
    public static string? LevelOf(RoundConfiguration? round) =>
        round is { Frigate: { } arrival } && (round.Actors ?? []).FirstOrDefault(actor => actor.ScriptClass == ClassPaths.FrigateRoundManager) is { } manager
            ? $"{Last(manager.Class, '.')}_0_{Last(arrival.Level, '/')}"
            : null;

    /// <summary>
    /// The raid's name of the ship's level (<see cref="LevelPackage"/>). A client that is told to load it names it after the
    /// level, in the folder it was loaded from.
    /// </summary>
    /// <param name="arrival">The ship.</param>
    /// <param name="level">The level's name (<see cref="LevelOf"/>).</param>
    /// <param name="placed">The levels the cells of the map place.</param>
    /// <returns>The package.</returns>
    public static string LevelPackageOf(FrigateArrival arrival, string level, ImmutableArray<PlacedLevel> placed)
    {
        ArgumentNullException.ThrowIfNull(arrival);
        return placed.Any(own => own.Package == arrival.Level) ? arrival.Level : arrival.Level[..(arrival.Level.LastIndexOf('/') + 1)] + level;
    }

    /// <summary>Sets the time of the arrival. Call it every tick once the raid has started.</summary>
    /// <param name="world">World time, in seconds.</param>
    /// <param name="elapsed">Seconds since the raid started.</param>
    public void Advance(double world, double elapsed)
    {
        EntersAt ??= world - elapsed + _arrival.ArrivesAfterSeconds;
        _stands = Landed(world);
    }

    /// <summary>Whether the ship has come down.</summary>
    /// <param name="world">World time, in seconds.</param>
    /// <returns>Whether it has.</returns>
    public bool Landed(double world) => world >= LandsAt;

    /// <summary>
    /// The wind on a character behind the ship's exhausts, which blow in turns on their own: nothing has to turn them on, and
    /// what can shut them down is not in the raid. The server tells the clients to feel it; when the game's does is not known,
    /// here it is when the ship has come down.
    /// </summary>
    /// <param name="point">The middle of the character's body.</param>
    /// <param name="world">World time, in seconds.</param>
    /// <param name="collision">What can shelter the character, or null for nothing.</param>
    /// <returns>The wind's velocity, zero where none blows; null before the ship has come down, and with game data that does not hold its wind.</returns>
    public Vector3D? WindOn(Vector3D point, double world, CollisionWorld? collision) => Landed(world) ? _wind?.At(point, world, collision) : null;

    private static string Last(string path, char separator) => path[(path.LastIndexOf(separator) + 1)..];
}
