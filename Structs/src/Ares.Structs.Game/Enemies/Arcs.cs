using System.Globalization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Enemies;

/// <summary>An ARC enemy as a spawnable actor.</summary>
/// <param name="Name">Short lower-case name.</param>
/// <param name="Class">The Blueprint class and its class default, the archetype of the spawned actor.</param>
/// <param name="EnemyType">Name of its enemy type, which enemy tables list.</param>
/// <param name="Blackboard">The blackboard its actor replicates its state with.</param>
/// <param name="AttributeSets">The attribute sets its ability system spawns, in the order they are created.</param>
/// <param name="NetCullDistance">Distance within which it is relevant to a player, in centimetres.</param>
/// <param name="TurretStates">The states of its weapons' turret state machines, by the state machine's class path.</param>
public sealed record ArcClass(string Name, ArchetypeClass Class, string EnemyType, ArcBlackboard Blackboard, IReadOnlyList<string> AttributeSets, double NetCullDistance,
    IReadOnlyDictionary<string, TurretStates> TurretStates)
{
    /// <summary>What its guns' <see cref="ArcGunAim.UnknownKind"/> is.</summary>
    public int TurretAimKind { get; init; } = 1;

    /// <summary>Its flamethrower, or null for an ARC without one.</summary>
    public ArcFlamethrower? Flamethrower { get; init; }

    /// <summary>What it does, for an ARC that crawls; null for any other.</summary>
    public ArcCrawler? Crawler { get; init; }

    /// <summary>Its charge at its target, or null for an ARC that does not charge.</summary>
    public ArcAbility? Ram { get; init; }

    /// <summary>The shockwaves it lets out around itself.</summary>
    public IReadOnlyList<ArcAbility> Shockwaves { get; init; } = [];

    /// <summary>The lasers it fires from its head, of which it uses one at a time.</summary>
    public IReadOnlyList<ArcAbility> Lasers { get; init; } = [];

    /// <summary>The laser with which it fires once at each of several targets, apart from <see cref="Lasers"/>, or null for an ARC without one.</summary>
    public ArcAbility? DeadEye { get; init; }

    /// <summary>The capability that puts up the dome it shields itself with (<see cref="ArcDome"/>), or null for an ARC without one.</summary>
    public ArcAbility? Shield { get; init; }

    /// <summary>Whether it has a dome (<see cref="ArcDome"/>) that goes up by itself when it is attacked, without a capability.</summary>
    public bool ShieldsByItself { get; init; }

    /// <summary>Whether it shields itself with a dome at all (<see cref="ArcDome"/>).</summary>
    public bool HasDome => Shield is not null || ShieldsByItself;

    /// <summary>Its stomp with one foot, or null for an ARC that does not stomp.</summary>
    public ArcAbility? Stomp { get; init; }

    /// <summary>Whether it uses one attack at a time: none starts until the one before has wound down.</summary>
    public bool OneAttackAtATime { get; init; }

    /// <summary>Its jumps, for an ARC that walks.</summary>
    public IReadOnlyList<ArcAbility> Jumps { get; init; } = [];

    /// <summary>The shotgun it has next to its gun, or null for an ARC without one.</summary>
    public ArcAbility? Shotgun { get; init; }

    /// <summary>The shrapnel it throws around itself, or null for an ARC that throws none.</summary>
    public ArcAbility? Shrapnel { get; init; }

    /// <summary>The shells it covers a piece of ground with, or null for an ARC that does not.</summary>
    public ArcAbility? Barrage { get; init; }

    /// <summary>The part whose aim (<see cref="ArcGunAim"/>) its gun follows during a <see cref="Barrage"/>.</summary>
    public int BarrageAimPartId { get; init; }

    /// <summary>How it throws players off who stand on it, or null for an ARC that does not.</summary>
    public ArcThrowOff? ThrowOff { get; init; }

    /// <summary>Its scanner and its signals to other ARCs, or null for an ARC without them.</summary>
    public ArcSignals? Signals { get; init; }

    /// <summary>
    /// The capabilities it calls others to its side with while it fights, by the name of the call and in the order it prefers them,
    /// and the part they need; null for an ARC without one.
    /// </summary>
    public (IReadOnlyList<(string Name, ArcAbility Ability)> Calls, int PartId)? Backup { get; init; }

    /// <summary>The part its wreck's piece names, or null for the frame.</summary>
    public int? WreckPartId { get; init; }

    /// <summary>
    /// The parts that break along with a part (its health component's chain destruction), in part id order, by the id of the
    /// part whose breaking starts it.
    /// </summary>
    public IReadOnlyDictionary<int, IReadOnlyList<int>> ChainedParts { get; init; } = new Dictionary<int, IReadOnlyList<int>>();

    /// <summary>The part of its wreck that is searched and that part's kind, or null for the frame.</summary>
    public (string Kind, int PartId)? SearchedPart { get; init; }

    /// <summary>The other parts of its wreck that are searched, each on its own; none for most ARCs.</summary>
    public IReadOnlyList<int> OtherSearchedParts { get; init; } = [];

    /// <summary>The kinds of its other searched parts by part id; one that is not in it is of the kind of the first.</summary>
    public IReadOnlyDictionary<int, string> OtherSearchedKinds { get; init; } = new Dictionary<int, string>();

    /// <summary>The part a stun shows on besides its thrusters and legs (<see cref="ArcHealthService.ShowsStun"/>), or null for most ARCs.</summary>
    public int? StunnedPartId { get; init; }

    /// <summary>The parts besides its frame that its debris list names once they came off, in the list's order; none for an ARC that stays whole.</summary>
    public IReadOnlyList<ArcPiece> Pieces { get; init; } = [];

    /// <summary>How its body falls once it is dead, for an ARC that stands somewhere; null for one that stays there, and for all others.</summary>
    public ArcPieceBody? WreckBody { get; init; }

    /// <summary>The animations clients are told to play, or null for an ARC without any that the server drives this way.</summary>
    public ArcAnimationSet? Animations { get; init; }

    /// <summary>Slot of its explosions (<see cref="ArcExplosions"/>), or null for an ARC that does not show one there.</summary>
    public int? ExplosionsSlot { get; init; }

    /// <summary>The part whose <see cref="ArcPartFacing"/> tells where a rolling ARC faces, or null for an ARC whose body does.</summary>
    public int? FacingPartId { get; init; }

    /// <summary>The part of its head, for an ARC whose head turns on its body: its turret aim always has an entry for where that looks.</summary>
    public int? HeadPartId { get; init; }

    /// <summary>
    /// How far above the place clients know of it its body is, along the body's own up, in centimetres; 0 for an ARC whose place is
    /// the middle of its body. Its velocity is the body's either way.
    /// </summary>
    public double BodyHeight { get; init; }

    /// <summary>Slot of its legs (<see cref="ArcPartPoses"/>), or null for an ARC without legs that the server moves.</summary>
    public int? PartPosesSlot { get; init; }

    /// <summary>
    /// Where it tells clients about its feet, for a giant walking ARC whose legs they work out themselves; null for any other. Its
    /// <see cref="PartPosesSlot"/> then only holds its head, in the body's own space, and the parts that fell off it.
    /// </summary>
    public ArcFeetSlots? Feet { get; init; }

    /// <summary>Slot of the angles of its legs (<see cref="ArcLegAngles"/>), for a hovering ARC whose legs turn to the ground; null for any other.</summary>
    public int? LegAnglesSlot { get; init; }

    /// <summary>What it lands with and does on the ground, for an ARC that floats and lands; null for any other.</summary>
    public ArcLandingClass? Landing { get; init; }

    /// <summary>What it docks at a ship with, for an ARC that carries raiders there; null for any other.</summary>
    public ArcDockingClass? Docking { get; init; }

    /// <summary>The body size whose navigation mesh it finds its ways on (<see cref="GroundAgents"/>), or null for an ARC that does not walk or roll.</summary>
    public string? GroundAgent { get; init; }
}

/// <summary>Where a giant walking ARC's blackboard holds its feet.</summary>
/// <param name="FeetSlot">Slot of its feet (<see cref="ArcFeet"/>).</param>
/// <param name="StepCycleSlot">Slot of its steps (<see cref="ArcStepCycle"/>).</param>
/// <param name="LowerLegs">The part of each leg that ends at the foot, in the order of <see cref="ArcFeet.Feet"/>.</param>
public sealed record ArcFeetSlots(int FeetSlot, int StepCycleSlot, IReadOnlyList<int> LowerLegs);

/// <summary>
/// ARC enemies: Constructable pawns (<c>AConstructableBase</c>). A spawned ARC is the actor, then its attribute sets
/// created at runtime inside it (<see cref="ArcClass.AttributeSets"/>, in that order) and its ability system component,
/// which lists them. The client builds the ARC's parts and look from its class.
/// </summary>
public static class Arcs
{
    /// <summary>The Wasp, a light flying drone.</summary>
    public static ArcClass Wasp => WaspArc.Class;

    /// <summary>The Hornet, an armored flying drone that stuns.</summary>
    public static ArcClass Hornet => HornetArc.Class;

    /// <summary>The Pop, a small rolling ball that blows itself up beside its target.</summary>
    public static ArcClass Pop => PopArc.Class;

    /// <summary>The Firefly, an armored flying drone that burns players with a flamethrower.</summary>
    public static ArcClass Firefly => FireflyArc.Class;

    /// <summary>The Rocketeer, a heavy flying drone that fires missiles.</summary>
    public static ArcClass Rocketeer => RocketeerArc.Class;

    /// <summary>The Snitch, an unarmed flying scanner that calls in other ARCs.</summary>
    public static ArcClass Snitch => SnitchArc.Class;

    /// <summary>The Turret, a gun that stands on floors, walls and ceilings.</summary>
    public static ArcClass Turret => TurretArc.Class;

    /// <summary>The Sentinel, a long-range gun that stands where it spawned.</summary>
    public static ArcClass Sentinel => SentinelArc.Class;

    /// <summary>The Fireball, an armored ball with a flamethrower.</summary>
    public static ArcClass Fireball => FireballArc.Class;

    /// <summary>The Tick, a small crawler that jumps at its target and holds on to it.</summary>
    public static ArcClass Tick => TickArc.Class;

    /// <summary>The Comet, an armored ball that charges at its target and blows itself up beside it.</summary>
    public static ArcClass Comet => CometArc.Class;

    /// <summary>The Surveyor, a big armored ball that scans in quiet places and rams who disturbs it.</summary>
    public static ArcClass Surveyor => SurveyorArc.Class;

    /// <summary>The Shredder, an armored column that hovers up to its target and throws shrapnel around itself.</summary>
    public static ArcClass Shredder => ShredderArc.Class;

    /// <summary>The Spotter, a small unarmed scanner that tells the ARCs around it where the players are.</summary>
    public static ArcClass Spotter => SpotterArc.Class;

    /// <summary>The Skulker, a low glider with a gatling gun that slips out of sight between its bursts.</summary>
    public static ArcClass Skulker => SkulkerArc.Class;

    /// <summary>The Leaper, a heavy body on four legs that jumps at its target.</summary>
    public static ArcClass Leaper => LeaperArc.Class;

    /// <summary>The Bastion, a heavy body on six legs with a gatling gun on its turning head.</summary>
    public static ArcClass Bastion => BastionArc.Class;

    /// <summary>The Bombardier, a heavy body on six legs with a mortar on its turning head.</summary>
    public static ArcClass Bombardier => BombardierArc.Class;

    /// <summary>The Queen, a giant on six legs with a laser on its turning head.</summary>
    public static ArcClass Queen => QueenArc.Class;

    /// <summary>The Bully, a body on four high legs with a grenade launcher and a shotgun.</summary>
    public static ArcClass Bully => BullyArc.Class;

    /// <summary>The Matriarch, a giant built like the Queen with a heavier armoured head.</summary>
    public static ArcClass Matriarch => MatriarchArc.Class;

    /// <summary>The cannon under the Frigate, which shells the ground around the ship.</summary>
    public static ArcClass FrigateCannon => FrigateCannonArc.Class;

    /// <summary>The Vaporizer, a heavy flying drone that burns players with lasers and shields itself.</summary>
    public static ArcClass Vaporizer => VaporizerArc.Class;

    /// <summary>The Turbine, a tower that floats from place to place, lays mines and lands.</summary>
    public static ArcClass Turbine => TurbineArc.Class;

    /// <summary>The Reclaimer, an unarmed ferry that lands beside wrecks and docks at the Frigate.</summary>
    public static ArcClass Reclaimer => ReclaimerArc.Class;

    /// <summary>Every ARC the server can spawn.</summary>
    public static IReadOnlyList<ArcClass> All { get; } =
    [
        Wasp, Hornet, Pop, Firefly, Rocketeer, Snitch, Turret, Sentinel, Fireball, Tick, Comet, Surveyor, Shredder, Spotter, Skulker, Leaper, Bastion, Bombardier, Queen, Bully, Matriarch,
        FrigateCannon, Vaporizer, Turbine, Reclaimer,
    ];

    /// <summary>
    /// Class whose replication layout the actor's properties use. An ARC is a pawn, and a layout numbers its parent's
    /// properties first, so the actor and pawn properties keep their handles in every ARC class.
    /// </summary>
    public const string ActorClass = ClassPaths.Pawn;

    /// <summary>Name of the ability system component.</summary>
    public const string AbilitySystemComponent = "AbilitySystem";

    /// <summary>Class whose replication layout the ability system component uses.</summary>
    public const string AbilitySystemClass = ClassPaths.EmbarkAbilitySystemComponent;

    /// <summary>Export checksum of the ability system component; the character's component has the same.</summary>
    public static uint AbilitySystemExportChecksum => CharacterDefaults.AbilitySystem.ExportChecksum;

    /// <summary>Kind of the frame part in the name of its search interaction (<see cref="PartInteractionName"/>).</summary>
    public const string FramePartKind = "Frame";

    /// <summary>
    /// Name of the search interaction component a destroyed ARC gets for a part: its class name, <c>_Part_</c>, the part's
    /// kind and its part id (the wreck's is <c>C_LightDrone_02_C_Part_Frame_0</c> for the Wasp).
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="kind">The part's kind (<see cref="FramePartKind"/> for the frame).</param>
    /// <param name="partId">The part id.</param>
    /// <returns>The component name.</returns>
    public static string PartInteractionName(ArcClass arc, string kind, int partId)
    {
        ArgumentNullException.ThrowIfNull(arc);
        string path = arc.Class.Class;
        return string.Create(CultureInfo.InvariantCulture, $"{path[(path.LastIndexOf('.') + 1)..]}_Part_{kind}_{partId}");
    }

    /// <summary>The class of a part's search interaction component.</summary>
    public const string PartInteractionClass = ClassPaths.LootInteractionComponent;

    /// <summary>The ARC a name picks: its <see cref="ArcClass.Name"/>, ignoring case.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The ARC, or null.</returns>
    public static ArcClass? Find(string name) => All.FirstOrDefault(arc => arc.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The ARC the server spawns for an enemy type: the one with that <see cref="ArcClass.EnemyType"/>, and the Snitch for the one of a new
    /// player's first raid (<see cref="OnboardingClasses.SnitchType"/>).
    /// </summary>
    /// <param name="enemyType">The enemy type.</param>
    /// <returns>The ARC, or null.</returns>
    public static ArcClass? OfType(string enemyType) =>
        enemyType == OnboardingClasses.SnitchType ? Snitch : All.FirstOrDefault(arc => arc.EnemyType == enemyType);
}
