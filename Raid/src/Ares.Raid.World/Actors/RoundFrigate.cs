using System.Collections.Immutable;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Floating;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The Frigate a map condition brings to a raid (<see cref="RoundConfiguration.Frigate"/>): which of the map's places it
/// stays over, and when it comes down there. The ship is a level of its own: most maps place it, far from where it stays,
/// and clients have it with the map; on the others they are told to load it. They see it from its arrival on. Once
/// it has come down it is solid (<see cref="Arrival"/>). From then on its cannon (<see cref="Cannon"/>) shells the ground
/// below, wind blows behind its exhausts (<see cref="WindOn"/>), its inner doors open for raiders
/// (<see cref="RaidWorld.FrigateDoors"/>), and those can put out its power cores (<see cref="Devices"/>), destroy its weak
/// points (<see cref="WeakPoints"/>) and search its containers (<see cref="RaidWorld.FrigateContainers"/>).
/// </summary>
public sealed class RoundFrigate
{
    // Keeps the pick apart from the raid's others.
    private const int PoseSalt = 0x46726967;

    private readonly FrigateArrival _arrival;
    private readonly ShipWind? _wind;

    private RoundFrigate(FrigateArrival arrival, string level, ImmutableArray<PlacedLevel> placed, FrigatePose pose, double? cloudBottom)
    {
        _arrival = arrival;
        Level = level;
        LevelPackage = LevelPackageOf(arrival, level, placed);
        Pose = pose;
        _wind = arrival.Winds is { } winds ? new ShipWind(winds, pose) : null;
        CloudHole = arrival.CloudHole is { } hole ? CloudHole.Of(hole, pose, cloudBottom) : null;
        Devices = arrival.Devices is { } devices ? new FrigateDeviceStates(devices, [.. (arrival.Winds ?? []).Select(wind => wind.Actor)], InWorld) : null;
        WeakPoints = Devices is { Design.WeakPoints: not null } ? new FrigateWeakPoints(Devices.Design, InWorld, Devices.ShowPanel) : null;
        Docks = arrival.Docks is { } docks ? DocksOf(docks) : null;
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

    /// <summary>Whether the ship has come down, as of the last <see cref="Advance"/>.</summary>
    public bool Down { get; private set; }

    /// <summary>When the hole in the clouds opens, in seconds of world time; null until the ship's coming is set, and without a hole.</summary>
    public double? CloudOpensAt => EntersAt + CloudHole?.OpensAfter;

    /// <summary>The hole the ship leaves in the clouds; null under a sky without any, and with game data that does not hold it.</summary>
    public CloudHole? CloudHole { get; }

    /// <summary>Its power cores with their shields, and what they power; null with game data that does not hold them.</summary>
    public FrigateDeviceStates? Devices { get; }

    /// <summary>Its weak points and the panels they open; null with game data that does not hold them.</summary>
    public FrigateWeakPoints? WeakPoints { get; }

    /// <summary>The ship at its place, in the way once it has come down, not while it does.</summary>
    public Arrival Arrival => new(LevelFile, Pose.Location, new Rotator(0, Pose.Yaw, 0), () => Down)
    {
        Parts = [.. ((IArrivalParts?[])[Devices, WeakPoints]).OfType<IArrivalParts>()],
    };

    /// <summary>Where the ship's cannon hangs once it has come down, in world centimetres, and how it is turned; null for a ship without one.</summary>
    public (Vector3D Location, Rotator Rotation)? Cannon
    {
        get
        {
            if (_arrival.CannonMount is not { } mount)
            {
                return null;
            }

            return (InWorld(mount.Translation), ArcHoverMath.ToRotator(ArcHoverMath.Multiply(ArcHoverMath.FromRotator(Arrival.Rotation), mount.Rotation)));
        }
    }

    /// <summary>Where ARCs dock at the ship once it has come down, and which of them does; null with game data that does not hold it.</summary>
    public ArcDocks? Docks { get; }

    /// <summary>Where a place aboard is in the world once the ship has come down.</summary>
    /// <param name="aboard">The place, from the ship.</param>
    /// <returns>The place in world centimetres.</returns>
    public Vector3D InWorld(Vector3D aboard) => (Double3.From(Pose.Location) + ArcHoverMath.Rotate(ArcHoverMath.FromRotator(Arrival.Rotation), Double3.From(aboard))).ToVector3D();

    /// <summary>How something aboard is turned in the world: the ship itself only turns about the vertical.</summary>
    /// <param name="aboard">Its rotation, from the ship.</param>
    /// <returns>Its rotation in the world, in degrees.</returns>
    public Rotator InWorld(Rotator aboard) => aboard with { Yaw = aboard.Yaw + Pose.Yaw };

    /// <summary>The Frigate of a raid.</summary>
    /// <param name="round">The raid's round configuration.</param>
    /// <param name="poses">The places of the map it can stay over.</param>
    /// <param name="placed">The levels the cells of the map place.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <param name="cloudBottom">World altitude of the underside of the raid's clouds, or null for a sky without any.</param>
    /// <returns>The ship, or null when the round brings none or the map has no place for it.</returns>
    public static RoundFrigate? Of(RoundConfiguration round, ImmutableArray<FrigatePose> poses, ImmutableArray<PlacedLevel> placed, int seed, double? cloudBottom = null)
    {
        ArgumentNullException.ThrowIfNull(round);
        return LevelOf(round) is { } level && !poses.IsDefaultOrEmpty
            ? new RoundFrigate(round.Frigate!, level, placed, poses[new Random(seed ^ PoseSalt).Next(poses.Length)], cloudBottom)
            : null;
    }

    /// <summary>The name clients give the ship's level: that of the actor that brings it, then that of the level itself.</summary>
    /// <param name="round">A round configuration, or null for none.</param>
    /// <returns>The name, or null for a round without a ship.</returns>
    public static string? LevelOf(RoundConfiguration? round) =>
        round is { Frigate: { } arrival } && (round.Actors ?? []).FirstOrDefault(actor => actor.ScriptClass == ClassPaths.FrigateRoundManager) is { } manager
            ? $"{Last(manager.Class, '.')}_0_{WorldOf(arrival)}"
            : null;

    /// <summary>The name of the world in the ship's level, which it keeps under whatever name the level is loaded.</summary>
    /// <param name="arrival">The ship.</param>
    /// <returns>The name.</returns>
    public static string WorldOf(FrigateArrival arrival)
    {
        ArgumentNullException.ThrowIfNull(arrival);
        return Last(arrival.Level, '/');
    }

    /// <summary>
    /// The id of the ship's level, which everything aboard is named in (<see cref="MapPaths.MapObject"/>). A client finds those
    /// objects once the level is visible to it (<see cref="LevelPackage"/>).
    /// </summary>
    /// <param name="paths">Map path ids.</param>
    /// <param name="round">The raid's round configuration, one that brings a ship.</param>
    /// <param name="placed">The levels the cells of the map place.</param>
    /// <returns>The level id.</returns>
    public static ulong LevelIn(MapPaths paths, RoundConfiguration round, ImmutableArray<PlacedLevel> placed)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(round);
        return LevelOf(round) is { } level
            ? paths.Level(LevelPackageOf(round.Frigate!, level, placed), WorldOf(round.Frigate!))
            : throw new ArgumentException("The round brings no Frigate", nameof(round));
    }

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
        Down = Landed(world);
        if (!Down)
        {
            return;
        }

        Devices?.Advance(world);
        WeakPoints?.Advance(world);
    }

    /// <summary>Whether the ship has come down.</summary>
    /// <param name="world">World time, in seconds.</param>
    /// <returns>Whether it has.</returns>
    public bool Landed(double world) => world >= LandsAt;

    /// <summary>The hole the ship leaves in the clouds while it is open.</summary>
    /// <param name="world">World time, in seconds.</param>
    /// <returns>The hole, or null before it opens, once it has closed, and when there is none.</returns>
    internal OpenCloudHole? HoleAt(double world) =>
        CloudOpensAt is { } opens && world >= opens && world < opens + CloudHole!.Seconds ? new OpenCloudHole(opens) : null;

    /// <summary>
    /// The wind on a character behind the ship's exhausts, which blow in turns on their own: nothing has to turn them on, and
    /// one stops for good once it loses its power (<see cref="FrigateDeviceStates.StoppedWinds"/>). The server tells the clients
    /// to feel it; when the game's does is not known, here it is when the ship has come down.
    /// </summary>
    /// <param name="point">The middle of the character's body.</param>
    /// <param name="world">World time, in seconds.</param>
    /// <param name="collision">What can shelter the character, or null for nothing.</param>
    /// <param name="stopped">The winds that blow no more for the character's client, a bit for each by its index: it stops them when it learns of it.</param>
    /// <returns>The wind's velocity, zero where none blows; null before the ship has come down, and with game data that does not hold its wind.</returns>
    public Vector3D? WindOn(Vector3D point, double world, CollisionWorld? collision, uint stopped = 0) => Landed(world) ? _wind?.At(point, world, collision, stopped) : null;

    private ArcDocks DocksOf(FrigateDocks docks)
    {
        Quaternion turned = ArcHoverMath.FromRotator(Arrival.Rotation);
        return new ArcDocks(Pose.Location, ArcHoverMath.Rotate(turned, new Double3(1, 0, 0)).ToVector3D(), InWorld(docks.Entry.Translation),
            [.. docks.Points.Select(point => (InWorld(point.Translation), ArcHoverMath.Multiply(turned, point.Rotation)))]);
    }

    private static string Last(string path, char separator) => path[(path.LastIndexOf(separator) + 1)..];
}
