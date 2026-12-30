using System.Collections.Immutable;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.World;

/// <summary>
/// The devices of a map's Hidden Bunker condition: antennas around the map, of which a raid has one per direction, the
/// relay that powers the bunker's main door once enough of them are activated, and the consoles inside.
/// </summary>
/// <param name="DataLayer">Name of the data layer that streams them: a raid without it has no Hidden Bunker.</param>
/// <param name="Relay">The relay the antennas power.</param>
/// <param name="Request">The antenna's interaction that requests the connection.</param>
/// <param name="RequestSeconds">Seconds from the request until the connection is established.</param>
/// <param name="Activation">The antenna's interaction that activates it once connected.</param>
/// <param name="Waves">The ARCs that come for whoever uses an antenna.</param>
/// <param name="Spots">The places an antenna can stand, ordered by level and actor name (ordinal).</param>
/// <param name="Downloads">The consoles data is downloaded from.</param>
public sealed record HiddenBunker(
    string DataLayer,
    BunkerRelay Relay,
    BunkerInteraction Request,
    double RequestSeconds,
    BunkerInteraction Activation,
    BunkerWaves Waves,
    ImmutableArray<BunkerAntennaSpot> Spots,
    BunkerDownloads Downloads);

/// <summary>An interaction of a device of the Hidden Bunker, over the standard interaction's class defaults.</summary>
/// <param name="Type">Whether one press starts it and it goes on by itself, or the player keeps the button down.</param>
/// <param name="HoldSeconds">Seconds the character stays at it after its alignment, whatever its type; 0 when the press alone does it, and for one that goes on until something ends it.</param>
/// <param name="AlignmentSeconds">Seconds the character lines up with the device before a press succeeds or the hold starts.</param>
/// <param name="AnimationContainer">Package of the interaction animation container, or <see langword="null"/>.</param>
public readonly record struct BunkerInteraction(StandardInteractionType Type, double HoldSeconds, double AlignmentSeconds, string? AnimationContainer)
{
    /// <summary>Whether it goes on until the player moves or the device ends it (<see cref="StandardInteractionType.Continuous"/>).</summary>
    public bool GoesOn => Type == StandardInteractionType.Continuous;

    /// <summary>Whether the press alone does it.</summary>
    public bool IsPress => !GoesOn && HoldSeconds <= 0;

    /// <summary>Time the hold starts, or a press succeeds.</summary>
    /// <param name="pressedAt">Time of the press, in seconds.</param>
    /// <returns>The time, after the alignment.</returns>
    public double HoldStartsAt(double pressedAt) => pressedAt + AlignmentSeconds;

    /// <summary>Time the interaction succeeds.</summary>
    /// <param name="pressedAt">Time of the press, in seconds.</param>
    /// <returns>The time, after the alignment and any hold.</returns>
    public double EndsAt(double pressedAt) => HoldStartsAt(pressedAt) + HoldSeconds;
}

/// <summary>The ARCs that come for whoever uses an antenna.</summary>
/// <param name="Count">Number of waves.</param>
/// <param name="DelaySeconds">Seconds between two waves.</param>
/// <param name="EnemyTable">Name of the enemy group table each wave draws from (<see cref="Enemies.EnemyTable"/>).</param>
/// <param name="Location">Where they come, relative to the antenna.</param>
public sealed record BunkerWaves(int Count, double DelaySeconds, string EnemyTable, Vector3D Location);

/// <summary>The relay between the antennas and the bunker's main door.</summary>
/// <param name="Cell">Level that places it.</param>
/// <param name="Actor">Its actor's name.</param>
/// <param name="ActivationsRequired">Number of antennas that must be activated, in any order, before it powers the door.</param>
/// <param name="DoorCell">Level that places the door.</param>
/// <param name="Door">Actor name of the door it powers.</param>
public sealed record BunkerRelay(string Cell, string Actor, int ActivationsRequired, string DoorCell, string Door);

/// <summary>A place an antenna can stand.</summary>
/// <param name="Cell">Level of the actor that spawns the antenna.</param>
/// <param name="Actor">Name of that actor.</param>
/// <param name="Direction">Direction of the antenna: a raid has one of each.</param>
/// <param name="Location">Where the antenna stands.</param>
/// <param name="Rotation">Its rotation, in degrees.</param>
/// <param name="Interaction">Where its interactions are, relative to the antenna; a player has to be near.</param>
public sealed record BunkerAntennaSpot(string Cell, string Actor, BunkerDirection Direction, Vector3D Location, Rotator Rotation, Vector3D Interaction)
{
    /// <summary>A place given relative to the antenna, in the world. The antenna's tilt is left out: it stands upright.</summary>
    /// <param name="offset">The place, relative to the antenna.</param>
    /// <returns>The place in world centimetres.</returns>
    public Vector3D Place(Vector3D offset)
    {
        (double sin, double cos) = Math.SinCos(double.DegreesToRadians(Rotation.Yaw));
        return new Vector3D(Location.X + (offset.X * cos) - (offset.Y * sin), Location.Y + (offset.X * sin) + (offset.Y * cos), Location.Z + offset.Z);
    }
}

/// <summary>Direction of an antenna, as its Blueprint names it.</summary>
public enum BunkerDirection
{
    /// <summary>North.</summary>
    North = 0,

    /// <summary>East.</summary>
    East = 1,

    /// <summary>South.</summary>
    South = 2,

    /// <summary>West.</summary>
    West = 3,
}

/// <summary>State of an antenna (<c>EBunkerActivationState</c>).</summary>
public enum BunkerAntennaState
{
    /// <summary>Not set yet.</summary>
    Uninitialized = 0,

    /// <summary>Nobody requested the connection.</summary>
    Idle = 1,

    /// <summary>The connection is being established.</summary>
    ConnectionRequested = 2,

    /// <summary>The connection stands; the antenna can be activated.</summary>
    ConnectionEstablished = 3,

    /// <summary>Activated.</summary>
    Activated = 4,
}

/// <summary>What every player in the raid is told about the Hidden Bunker.</summary>
public static class HiddenBunkerAnnouncements
{
    private const string Texts = "/Game/Pioneer/UI/Localization/ST_Announcements.ST_Announcements";

    /// <summary>Tag of the announcements, by which a client picks their voice line.</summary>
    public const string Tag = "RoundConfiguration.HiddenBunker";

    /// <summary>Tag that says the bunker opens.</summary>
    public const string OpeningTag = "DialogueBucketParameter.Completed";

    /// <summary>The announcements' header.</summary>
    public static StringTableText Header { get; } = new(Texts, "ID_ANNOUNCEMENT_ATTENTION_RAIDERS");

    /// <summary>The text for the bunker that is about to open.</summary>
    public static StringTableText Opening { get; } = new(Texts, "ID_ANNOUNCEMENTS_THE_BUNKER_WILL_OPEN_IN_90_SECONDS");

    /// <summary>The text for an activated antenna.</summary>
    /// <param name="direction">The antenna's direction.</param>
    /// <returns>The text.</returns>
    public static StringTableText Activated(BunkerDirection direction) => new(Texts, $"ID_ANNOUNCEMENT_ANTENNA_{direction.ToString().ToUpperInvariant()}");
}

/// <summary>The classes of the Hidden Bunker's devices, their components and the script members the tables read.</summary>
public static class HiddenBunkerClasses
{
    private const string Folder = "/Game/Pioneer/Interactables/PoweredDevices/BunkerActivation/";

    /// <summary>Class whose replication layout the antennas use: their Blueprints add no replicated member.</summary>
    public const string AntennaClass = ClassPaths.BunkerActivation;

    /// <summary>Class whose replication layout the relay uses.</summary>
    public const string RelayClass = ClassPaths.SequencePuzzleRelay;

    /// <summary>The antenna's interaction that requests the connection.</summary>
    public const string RequestComponent = "RequestConnectionInteraction";

    /// <summary>The antenna's interaction that activates it.</summary>
    public const string ActivationComponent = "ActivationInteraction";

    /// <summary>Script class of the actors that spawn the antennas.</summary>
    public const string SpawnerClass = "/Script/Angelscript.PoweredActorSpawner";

    /// <summary><c>APoweredActorSpawner.WeightedActorTypes</c>: the classes it can spawn.</summary>
    public const string SpawnedTypes = "WeightedActorTypes";

    /// <summary><c>FActorSpawnerWeightedActorClass.ActorType</c>.</summary>
    public const string SpawnedType = "ActorType";

    /// <summary>
    /// <c>APoweredActorSpawner.PowerOutConnections</c>: what the spawned actor powers. A power component
    /// (<c>UPowerComponent</c>) has such a member too, for what it powers in its own level.
    /// </summary>
    public const string Powers = "PowerOutConnections";

    /// <summary>Name of a spawner's root component.</summary>
    public const string SpawnerRoot = "Root";

    /// <summary><c>ABunkerActivation.RequestDuration</c>.</summary>
    public const string RequestSeconds = "RequestDuration";

    /// <summary><c>ABunkerActivation.RequestDuration</c> when no Blueprint sets it.</summary>
    public const double DefaultRequestSeconds = 40;

    /// <summary><c>ABunkerActivation.AISpawnLocation</c>.</summary>
    public const string WaveLocation = "AISpawnLocation";

    /// <summary>The antenna's component that brings the waves.</summary>
    public const string WaveComponent = "EnemySpawnSequenceComponent";

    /// <summary><c>USpawnEnemySequenceComponent.WaveSpawn</c>: the class that spawns a wave.</summary>
    public const string WaveSequence = "WaveSpawn";

    /// <summary><c>USpawnEnemySequenceComponent.WavespawnerConfig</c>.</summary>
    public const string WaveSettings = "WavespawnerConfig";

    /// <summary><c>FWavespawnerConfig.WaveCount</c>.</summary>
    public const string WaveCount = "WaveCount";

    /// <summary><c>FWavespawnerConfig.WaveDelay</c>.</summary>
    public const string WaveDelay = "WaveDelay";

    /// <summary><c>ASpawnSequence.EnemyTable</c>.</summary>
    public const string WaveTable = "EnemyTable";

    /// <summary>The relay's component that counts the activations.</summary>
    public const string RelayPower = "MultiPowerComponent";

    /// <summary><c>UMultiPowerComponent.ActivationsRequired</c>.</summary>
    public const string ActivationsRequired = "ActivationsRequired";

    /// <summary><c>UMultiPowerComponent.ActivationsRequired</c> of a relay (<c>ASequencePuzzleRelay</c>) that sets no other.</summary>
    public const int DefaultActivationsRequired = 4;

    /// <summary><c>UPowerComponent.PowerOutSoftConnections</c>: what the relay powers.</summary>
    public const string RelayPowers = "PowerOutSoftConnections";

    /// <summary>The antenna-state enum (<see cref="BunkerAntennaState"/>) as replication needs it.</summary>
    public static EnumDefinition AntennaState { get; } = new(EnumPaths.EBunkerActivationState, 5, Enum.GetNames<BunkerAntennaState>());

    /// <summary>The Blueprint of a direction's antenna, with its class default.</summary>
    /// <param name="direction">The direction.</param>
    /// <returns>The class.</returns>
    public static ArchetypeClass Antenna(BunkerDirection direction) => new(
        $"{Package(direction)}.BP_BunkerActivation_{direction}_C",
        $"{Package(direction)}.Default__BP_BunkerActivation_{direction}_C");

    /// <summary>Package of the Blueprint of a direction's antenna.</summary>
    /// <param name="direction">The direction.</param>
    /// <returns>The package.</returns>
    public static string Package(BunkerDirection direction) => $"{Folder}BP_BunkerActivation_{direction}";
}
