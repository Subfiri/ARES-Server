using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World.Collision;

/// <summary>The extracted collision and air navigation of the onboarding raid's map (<see cref="RealGameData.DirectoryVariable"/>), far from the world's origin.</summary>
public sealed class OnboardingMapTests
{
    [RealDataFact]
    public void Players_and_containers_stand_on_the_ground_and_its_arcs_have_room_to_fly()
    {
        string collision = Path.Combine(RealGameData.Directory!, GameDataFiles.CollisionPath(GameNames.Maps.Onboarding));
        Assert.SkipUnless(File.Exists(collision), "The game data was extracted without the onboarding raid.");
        MapData map = Assert.Single(GameDataSet.Load(RealGameData.Directory!, MapSelection.Only(GameNames.Maps.Onboarding)).Maps);
        OnboardingRaid raid = map.Onboarding!;
        CollisionWorld world = new(MapCollisionLoader.Load(RealGameData.Directory!, GameNames.Maps.Onboarding, out string? problem)!);
        Assert.Null(problem);

        Vector3D[] standing = [.. map.PlayerStarts.Select(start => start.RootLocation), .. raid.Checkpoints.Select(point => point.RespawnLocation)];
        Assert.All(standing, at => Assert.InRange(Drop(at), 50, 200));

        // A container's own shape can be around the place it is measured from.
        Assert.All(map.PlacedLoot, container => Assert.InRange(Drop(container.Location), -50, 200));
        Assert.InRange(Drop(raid.Raider.Location), 50, 200);

        AirOctree air = new AirNavigation(map.AirNavigation).For(60)!;
        Assert.All(raid.Spawners, spawner => Assert.True(air.IsFree(map.SplinePaths.Single(path => path.Name == spawner.Path).Points[0])));
        return;

        // How far below a place, or 50 cm above it, the ground is.
        double Drop(Vector3D at) => at.Z - (world.GroundHeight(at.X, at.Y, at.Z + 50, 1000, PlacementFlags.BlocksPawn) ?? double.NegativeInfinity);
    }
}
