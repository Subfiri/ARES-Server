using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>A large floor with a walking ARC on it among scripted players, the raid clock advanced a frame at a time.</summary>
internal sealed class WalkerYard
{
    /// <summary>The target component of the player it fights.</summary>
    public const ulong Target = 0x5151;

    /// <summary>How high the floor is, in centimetres.</summary>
    public const double FloorHeight = 500;

    private const double Step = 1.0 / 30;

    private static readonly PlacementFlags s_solid = CollisionChannelMask.Of(GameCollisionChannels.Minion) | CollisionChannelMask.Of(GameCollisionChannels.AiVisibility)
        | CollisionChannelMask.Of(GameCollisionChannels.Projectile) | CollisionChannelMask.Of(GameCollisionChannels.AiTraceProjectile) | CollisionChannelMask.Of(CollisionChannel.WorldStatic) | CollisionChannelMask.Of(GameCollisionChannels.DamageOcclusion);

    private readonly List<CapabilityStatePath> _states = [];
    private readonly List<byte> _numbers = [];
    private readonly List<byte> _started = [];
    private long _logged;
    private int _frame;

    /// <summary>Where the ARC starts.</summary>
    public static Vector3D Place { get; } = new(100000, 100000, FloorHeight + 200);

    /// <summary>An ARC at <see cref="Place"/>.</summary>
    /// <param name="type">The ARC, one that walks.</param>
    /// <param name="shutIn">Whether it has a route and finds no way to it; otherwise it stands where it is, a giant on the floor, and goes straight.</param>
    /// <param name="walls">Walls on the floor, which stop bodies, sight and bullets.</param>
    public WalkerYard(ArcClass type, bool shutIn, params (Vector3D At, Vector3 Half)[] walls)
        : this(type, shutIn, null, walls)
    {
    }

    /// <summary>An ARC at <see cref="Place"/> that differs from the shipped one.</summary>
    /// <param name="type">The ARC, one that walks.</param>
    /// <param name="shutIn">Whether it has a route and finds no way to it; otherwise it stands where it is and goes straight.</param>
    /// <param name="change">What is different about it, or null for nothing.</param>
    /// <param name="walls">Walls on the floor, which stop bodies, sight and bullets.</param>
    public WalkerYard(ArcClass type, bool shutIn, Func<ArcBuild, ArcBuild>? change, params (Vector3D At, Vector3 Half)[] walls)
        : this(type, shutIn, change, null, walls)
    {
    }

    /// <summary>An ARC at <see cref="Place"/> among others that find their ways over ground of their own.</summary>
    /// <param name="type">The ARC, one that walks.</param>
    /// <param name="shutIn">Whether it has a route and finds no way to it; otherwise it stands where it is.</param>
    /// <param name="change">What is different about it, or null for nothing.</param>
    /// <param name="ways">What finds the ways by body size, or null to go straight.</param>
    /// <param name="walls">Walls on the floor, which stop bodies, sight and bullets.</param>
    public WalkerYard(ArcClass type, bool shutIn, Func<ArcBuild, ArcBuild>? change, IReadOnlyDictionary<string, IGroundPaths>? ways, params (Vector3D At, Vector3 Half)[] walls)
    {
        RaidGameData game = TestGameData.Raid;
        if (!game.Data.ArcWalkers.ByClass.ContainsKey(type.Class.Class) || !game.Data.ArcJumps.ByClass.ContainsKey(Structs.Game.Enemies.Arcs.Leaper.Class.Class))
        {
            Assert.Skip($"The game data was extracted before it had the {type.Name} or jumps");
        }

        CollisionWorld floor = Collision = Floor(walls);
        Arcs = new ArcYard
        {
            Collision = floor,
            Ways = shutIn ? new Dictionary<string, IGroundPaths> { [type.GroundAgent!] = new NoWay() } : ways,
            Players = () => Players,
            Lures = () => Lures,
            PlayerLocations = () => [.. Players.Select(static player => player.Location), .. Vanished],
            BulletLanded = Bullets.Add,
            BlastLanded = Blasts.Add,
            BumpLanded = Bumps.Add,
            BurnLanded = Burns.Add,
            LaserLanded = Lasers.Add,
            Change = change,
        }.Build();
        Arc = shutIn
            ? Arcs.Spawn(type, new ArcSpawner("1", "Spawner", "", Place, 0, "", [], ["Away"], 0, 0),
                [new SplinePathPlacement("Away", false) { Points = [Place, Place with { X = Place.X + 8000 }] }], game.ArcBuilds[type].Profile.Movement!, floor, 0)!
            : Arcs.Spawn(type, type.Feet is null ? Place : Place with { Z = FloorHeight + game.ArcBuilds[type].Profile.Movement!.GroundHeight!.Value }, default)!;
    }

    /// <summary>An ARC that never charges, for its other attacks.</summary>
    /// <param name="build">The ARC.</param>
    /// <returns>It without its charge.</returns>
    public static ArcBuild NeverCharges(ArcBuild build) => build with { Profile = build.Profile with { Ram = null } };

    /// <summary>An ARC that never charges and only stops near its target, for its weapons at one distance.</summary>
    /// <param name="build">The ARC, one that walks.</param>
    /// <returns>It without its charge and its maneuvers; a giant without the moves that take it anywhere in a fight.</returns>
    public static ArcBuild StaysThere(ArcBuild build) => build with
    {
        Profile = build.Profile with { Ram = null, Movement = build.Profile.Movement is ArcWalkingProfile walking ? walking with { Maneuvers = null } : build.Profile.Movement },
        Walker = build.Walker is { Moves: { } moves } walker
            ? walker with { Moves = moves with { Combat = [.. moves.Combat.Where(static move => move.Trip is null || move.Attack is not null).Select(static move => move with { Trip = null })] } }
            : build.Walker,
    };

    /// <summary>A giant with one attack, which it uses whenever it can.</summary>
    /// <param name="build">The giant.</param>
    /// <param name="capability">The attack.</param>
    /// <returns>It without its other moves and attacks; it does not go anywhere in a fight.</returns>
    public static ArcBuild OnlyUses(ArcBuild build, int capability) => build.Walker is { Moves: { } moves } walker
        ? build with { Walker = walker with { Moves = moves with { Combat = [.. moves.Combat.Where(move => move.Trip is null && move.Attack?.CapabilityId == capability)] } } }
        : build;

    /// <summary>An ARC that calls no others to its side, for its attacks.</summary>
    /// <param name="build">The ARC.</param>
    /// <returns>It without its calls.</returns>
    public static ArcBuild CallsNoOne(ArcBuild build) => build with { Profile = build.Profile with { Backup = null } };

    public WorldArcs Arcs { get; }

    public WorldArc Arc { get; }

    public CollisionWorld Collision { get; }

    public List<ArcSensedPlayer> Players { get; } = [];

    public List<ArcLure> Lures { get; } = [];

    /// <summary>Where players are that no ARC notices.</summary>
    public List<Vector3D> Vanished { get; } = [];

    public List<ArcBlastLanding> Blasts { get; } = [];

    public List<ArcBulletHit> Bullets { get; } = [];

    public List<ArcBumpLanding> Bumps { get; } = [];

    public List<ArcBurnLanding> Burns { get; } = [];

    public List<ArcLaserLanding> Lasers { get; } = [];

    public double Now => _frame * Step;

    public ArcPose Pose => Arcs.Pose(Arc);

    /// <summary>The animations clients are told to play, none for a class without.</summary>
    public IReadOnlyList<ArcAnimation> Animations => ArcAnimations.Read(Arcs.State(Arc)[BastionArc.AnimationsSlot].Value).Animations;

    // How high its middle is above the floor.
    public double Height => Pose.Location.Z - FloorHeight;

    // How far it is from a place on the floor ahead of where it started.
    public double Distance(double ahead) => double.Hypot(Pose.Location.X - Place.X - ahead, Pose.Location.Y - Place.Y);

    public void Fight() => Assert.True(Arcs.ForceAlertness(Arc, new ArcForcedAlertness(ArcAiState.Combat, Target)));

    public void Player(double ahead, double aside = 0) =>
        Players.Add(new ArcSensedPlayer(Target, new Vector3D(Place.X + ahead, Place.Y + aside, FloorHeight), default, CharacterStance.Stand, false, LocoMode.Still, null)
        {
            Status = PlayerStateStatus.Alive,
        });

    // Every state its capabilities went through; its log forgets old ones.
    public IReadOnlyList<CapabilityStatePath> States() => _states;

    // The number of every state change and event of its capabilities, in the order its clients get them.
    public IReadOnlyList<byte> Numbers() => _numbers;

    // The id of every capability it started, in order.
    public IReadOnlyList<byte> Started() => _started;

    public void Run(double seconds) => Until(() => false, seconds, required: false);

    public void Until(Func<bool> done, double seconds, bool required = true)
    {
        for (int end = _frame + (int)Math.Round(seconds / Step); _frame < end;)
        {
            _frame++;
            Arcs.Advance(_frame * Step);
            ArcFireLog log = Arcs.FireLog(Arc);
            _states.AddRange(log.Since(_logged).OfType<ArcCapabilityStatesMessage>().SelectMany(message => message.States.Select(state => state.State)));
            _numbers.AddRange(log.Since(_logged).SelectMany(Numbers));
            _started.AddRange(log.Since(_logged).OfType<ArcCapabilityEventMessage>().Where(message => message.Event.Type == CapabilityEventType.Start).Select(message => message.Event.CapabilityId));
            _logged = log.End;
            if (done())
            {
                return;
            }
        }

        Assert.False(required, $"not reached within {seconds} s; it is at {Pose.Location}, states {string.Join(", ", States())}");
    }

    private static IEnumerable<byte> Numbers(ArcFireMessage message) => message switch
    {
        ArcCapabilityEventMessage told => [told.Event.Sequence],
        ArcCapabilityStatesMessage told => told.States.Select(state => state.Sequence),
        _ => [],
    };

    /// <summary>A wide floor around <see cref="Place"/> with walls on it.</summary>
    /// <param name="walls">The middle and half size of each wall.</param>
    /// <returns>The level.</returns>
    internal static CollisionWorld Floor(params (Vector3D At, Vector3 Half)[] walls)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Floor.SM_Floor", boxes: [SyntheticMaps.Box(new Vector3(20000, 20000, 10))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex }), cell,
            SyntheticMaps.At((float)Place.X, (float)Place.Y, (float)FloorHeight - 10), s_solid);
        for (int index = 0; index < walls.Length; index++)
        {
            (Vector3D at, Vector3 half) = walls[index];
            builder.AddPlacement(builder.AddBody(SyntheticMaps.Body($"/Game/Test/SM_Wall{index}.SM_Wall{index}", boxes: [SyntheticMaps.Box(half)]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex }), cell,
                SyntheticMaps.At((float)at.X, (float)at.Y, (float)at.Z), s_solid);
        }

        return new CollisionWorld(builder.Build());
    }

    // Ground with nothing that leads from one place to another.
    private sealed class NoWay : IGroundPaths
    {
        public IReadOnlyList<Vector3D> Find(Vector3D from, Vector3D to) => [];

        public Vector3D? Nearest(Vector3D point, double maxDistance) => point;

        public Vector3D? Start(Vector3D near, IReadOnlyList<Vector3D> places, double maxDistance) => null;

        public GroundSpot? Spot(Vector3D point, double maxDistance, int? piece) => Nearest(point, maxDistance) is { } place ? new GroundSpot(place, 0) : null;
    }
}
