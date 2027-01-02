using Ares.Raid.World;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>
/// Builds the ARCs of a raid on their own, for tests that advance them by hand: with the shipped data of every ability, like
/// <see cref="RaidWorld"/> does it, so that a test names only what it wants different and where its hits go.
/// </summary>
internal sealed class ArcYard
{
    /// <summary>The raid rules the ARCs follow; the Dam's by default.</summary>
    public RaidGameData Game { get; init; } = TestGameData.Raid;

    /// <summary>What the ARCs collide with; nothing by default.</summary>
    public CollisionWorld? Collision { get; init; }

    /// <summary>Whether flying ARCs placed by hand move; without, they stay where they are and do not react to hits.</summary>
    public bool Moves { get; init; } = true;

    /// <summary>What finds the ways of ARCs on the ground, by body size (<see cref="RaidGameData.GroundPaths"/> for a real map); without, they go straight.</summary>
    public IReadOnlyDictionary<string, IGroundPaths>? Ways { get; init; }

    /// <summary>Whether ARCs sleep while no player is near.</summary>
    public bool Dormancy { get; init; }

    /// <summary>The players the ARCs can notice; none by default.</summary>
    public Func<IReadOnlyList<ArcSensedPlayer>>? Players { get; init; }

    /// <summary>Where all players are, those too the ARCs cannot notice; without, where <see cref="Players"/> are.</summary>
    public Func<IReadOnlyList<Vector3D>>? PlayerLocations { get; init; }

    /// <summary>The lures ARCs go for; none by default.</summary>
    public Func<IReadOnlyList<ArcLure>>? Lures { get; init; }

    /// <summary>Share of their normal sight range ARCs keep at a raid clock reading; without, 1.</summary>
    public Func<double, double>? SightScale { get; init; }

    /// <summary>Share of their normal hearing range ARCs keep at a raid clock reading; without, 1.</summary>
    public Func<double, double>? HearingScale { get; init; }

    /// <summary>What is different about every ARC, instead of the shipped data.</summary>
    public Func<ArcBuild, ArcBuild>? Change { get; init; }

    /// <summary>What decides whom an ARC may grab; without, nobody is grabbed.</summary>
    public IArcGrabs? Grabs { get; init; }

    /// <summary>What wrecks hold; nothing by default.</summary>
    public ArcWreckLoot? WreckLoot { get; init; }

    /// <summary>Called for each bullet that hits a player.</summary>
    public Action<ArcBulletHit>? BulletLanded { get; init; }

    /// <summary>Called for each time a flame reaches a player.</summary>
    public Action<ArcFlameHit>? FlameLanded { get; init; }

    /// <summary>Called for each time fire on the ground burns a player.</summary>
    public Action<ArcGroundFireHit>? GroundFireLanded { get; init; }

    /// <summary>Called for each player a blast reaches.</summary>
    public Action<ArcBlastLanding>? BlastLanded { get; init; }

    /// <summary>Called for each player an ARC rams.</summary>
    public Action<ArcRamLanding>? RamLanded { get; init; }

    public Action<ArcBumpLanding>? BumpLanded { get; init; }

    public Action<ArcBurnLanding>? BurnLanded { get; init; }

    public Action<ArcLaserLanding>? LaserLanded { get; init; }

    public Action<ArcThrowLanding>? ThrowLanded { get; init; }

    /// <summary>What players threw or launched that flies, and how fast; nothing by default.</summary>
    public Func<IReadOnlyList<(Vector3D Place, double Speed)>>? Thrown { get; init; }

    /// <summary>Called for each damage an ARC takes.</summary>
    public Action<ArcDamageTaken>? Damaged { get; init; }

    /// <summary>Builds the ARCs of a raid that has none yet.</summary>
    /// <param name="session">The raid whose ids they get; one of their own by default.</param>
    /// <returns>The raid's ARCs.</returns>
    public WorldArcs Build(ScriptedPlayer? session = null)
    {
        RaidWorld raid = (session ?? new ScriptedPlayer()).Raid;
        Dictionary<ArcClass, ArcBuild> builds = Game.ArcBuilds.ToDictionary(pair => pair.Key, pair => Built(pair.Value));
        return new WorldArcs(raid.State.Replication, raid.Imports, builds, Game.ArcDamage, Collision)
        {
            Players = Players,
            PlayerLocations = PlayerLocations,
            Lures = Lures,
            SightScale = SightScale,
            HearingScale = HearingScale,
            Dormancy = Dormancy,
            GroundPaths = Ways,
            BulletLanded = BulletLanded,
            FlameLanded = FlameLanded,
            GroundFireLanded = GroundFireLanded,
            Blast = new ArcBlast(Collision, PlayerStartCapsule.Group),
            BlastLanded = BlastLanded,
            RamLanded = RamLanded,
            BumpLanded = BumpLanded,
            BurnLanded = BurnLanded,
            LaserLanded = LaserLanded,
            ThrowLanded = ThrowLanded,
            Grabs = Grabs,
            WreckLoot = WreckLoot,
            Damaged = Damaged,
            Thrown = Thrown,
        };
    }

    private ArcBuild Built(ArcBuild shipped)
    {
        ArcBuild arc = Change?.Invoke(shipped) ?? shipped;
        return Moves || arc.Profile.Flight is null ? arc : arc with { Profile = arc.Profile with { Movement = null } };
    }
}
