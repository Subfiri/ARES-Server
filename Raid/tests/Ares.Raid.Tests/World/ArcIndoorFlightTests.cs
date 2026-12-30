using Ares.Common.Game.Enemies;
using Ares.Common.Testing;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>Flying ARCs that hunt a player on another floor of Stella Montis, through the map's own collision and air navigation.</summary>
public sealed class ArcIndoorFlightTests
{
    private const string Map = "MountainCompound_P";
    private const double Step = 1.0 / 30;
    private const ulong Player = 0x5151;

    // The way between two floors can be nearly 200 m long, at 10 m/s.
    private const double Seconds = 60;

    // How near it comes: as far as the farthest point it looks at a spot from, the highest one up.
    private const double Near = 2500;

    /// <summary>The ARC, where it starts, and where the player it lost sight of was last.</summary>
    public static TheoryData<string, double[], double[]> Hunts => new()
    {
        { "wasp", [-6670, -9538, 1657], [3365, -8793, 4592] },
        { "wasp", [-6693, -9573, 1672], [3365, -8793, 4050] },
        { "wasp", [-3954, -9825, 1981], [2493, -9418, 4600] },
        { "wasp", [-3882, -9824, 1846], [2027, -9429, 4699] },
        { "wasp", [596, -9848, 2930], [2493, -9418, 4600] },
        { "wasp", [1195, -8107, 6529], [2095, -9542, 4600] },
        { "wasp", [1311, -8240, 6448], [-497, -11375, 1414] },
        { "hornet", [-1298, -10273, 2960], [335, -10469, 4685] },
        { "hornet", [1449, -9473, 4247], [2493, -9418, 4600] },
    };

    [RealDataTheory]
    [MemberData(nameof(Hunts))]
    public void Hunting_a_player_on_another_floor_it_finds_the_way_there_and_never_hops_on_the_spot(string name, double[] from, double[] to)
    {
        CollisionWorld world = new ScriptedPlayer(gameData: RealMaps.Game(Map), collision: RealMaps.Collision(Map)).Raid.Collision!;
        ArcMovementProfile profile = ShippedContent.Value.ArcProfiles[Arcs.All.Single(arc => arc.Name == name)].Flight!;
        Vector3D start = new(from[0], from[1], from[2]);
        Vector3D player = new(to[0], to[1], to[2]);
        ArcHitFlight body = new(profile, new ArcPose(start, default, 0, 0, true), start, world, 0, 1);
        ArcEngagedFlight flight = new(profile, body, start, world, 1, new ArcEngagedSight(new SightLines(world, null), 150, 0, 80));
        ArcPerception lost = new(ArcAiState.Combat, Player, null, false, player, 0, null, false);
        (int backOuts, bool backing, double nearest) = (0, false, double.PositiveInfinity);
        for (int tick = 1; tick * Step <= Seconds; tick++)
        {
            flight.Advance(tick * Step, lost);
            backOuts += flight.BackingOut is not null && !backing ? 1 : 0;
            backing = flight.BackingOut is not null;
            nearest = Math.Min(nearest, ArcRoutes.Distance(flight.Body.Pose.Location, player));
        }

        Assert.InRange(backOuts, 0, 2);
        Assert.InRange(nearest, 0, Near);
    }

    [Fact]
    public void Hunts_cover_known_flying_arcs_with_distinct_finite_coordinates()
    {
        Assert.NotEmpty(Hunts);
        foreach (TheoryDataRow<string, double[], double[]> row in Hunts)
        {
            (string name, double[] from, double[] to) = row.Data;

            Assert.Equal(3, from.Length);
            Assert.Equal(3, to.Length);
            Assert.All(from, value => Assert.True(double.IsFinite(value)));
            Assert.All(to, value => Assert.True(double.IsFinite(value)));

            Vector3D start = new(from[0], from[1], from[2]);
            Vector3D target = new(to[0], to[1], to[2]);
            Assert.True(ArcRoutes.Distance(start, target) > 0);

            ArcClass arc = Arcs.All.Single(candidate => candidate.Name == name);
            Assert.NotNull(ShippedContent.Value.ArcProfiles[arc].Flight);
        }
    }

    [Fact]
    public void Shipped_flight_profiles_for_indoor_hunts_have_positive_bounds()
    {
        string[] names = [.. Hunts.Select(row => row.Data.Item1).Distinct(StringComparer.Ordinal)];
        Assert.Equal(["wasp", "hornet"], names);

        foreach (string name in names)
        {
            ArcClass arc = Arcs.All.Single(candidate => candidate.Name == name);
            ArcMovementProfile profile = ShippedContent.Value.ArcProfiles[arc].Flight!;

            Assert.True(profile.CruiseSpeed > 0);
            Assert.True(profile.Acceleration > 0);
            Assert.True(profile.Deceleration > 0);
            Assert.True(profile.TurnRate > 0);
            Assert.True(profile.BodyRadius > 0);
            Assert.True(profile.ArriveDistance > 0);
        }
    }
}
