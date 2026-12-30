using Ares.Common.Game.Loot;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Loot;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Container sockets of props that stand back to back, and the Blue Gate's cellar that has such props.</summary>
public sealed class FacingSocketsTests
{
    private static readonly LootSocket s_drawer = new("Cell", "One", "StaticMeshComponent0", "LootSocket1", "Socket.LootContainer", new Vector3D(4.9, 0, -25460),
        new Rotator(0, 74, 0), Vector3D.One, 0, [], null);

    [Theory]
    [InlineData("Two", 0.5, -106, true)]
    [InlineData("Two", 4.5, -120, true)]
    [InlineData("Two", 5.5, -106, false)]
    [InlineData("Two", 0.5, 74, false)]
    [InlineData("Two", 0.5, -16, false)]
    [InlineData("One", 0.5, -106, false)]
    public void Sockets_of_two_props_that_face_each_other_at_one_place_are_found(string actor, double apart, double yaw, bool found)
    {
        LootSocket other = s_drawer with { Actor = actor, Location = s_drawer.Location with { X = s_drawer.Location.X + apart }, Rotation = new Rotator(0, yaw, 0) };
        LootSocket far = other with { Actor = "Three", Location = new Vector3D(500, 0, 0) };
        LootSocket[] expected = found ? [s_drawer, other] : [];
        Assert.Equal(expected.OrderBy(socket => socket.Actor), FacingSockets.Find([s_drawer, other, far]).OrderBy(socket => socket.Actor));
    }

    [Fact]
    public void Facing_sockets_get_no_container()
    {
        LootSocket cabinet = TestGameData.Dam.LootSockets.First(socket => socket is { DataLayer: null, Rotation: { Pitch: 0, Roll: 0 } } && TestGameData.Supported(socket).Count > 0);
        LootSocket behind = cabinet with { Actor = "Behind", Rotation = cabinet.Rotation with { Yaw = cabinet.Rotation.Yaw + 180 } };
        Assert.Equal((0, 2), Counts([cabinet, behind]));
        // The prop behind it is not there in this raid.
        Assert.Equal((1, 0), Counts([cabinet, behind with { DataLayer = "DataLayer_Inactive" }]));
        return;

        static (int Spawned, int Facing) Counts(LootSocket[] sockets)
        {
            LootSpawnCounts counts = new LootCatalog(TestGameData.Raid, new ScriptedPlayer().Raid.State.Replication, sockets, TestGameData.Dam.LootSocketMeshes,
                TestGameData.Dam.Rounds[0].ContentQuery, [], 7, LootSpawnRules.EverySocket).Counts;
            return (counts.Spawned, counts.Facing);
        }
    }

    [Fact]
    public void The_cellar_of_the_Blue_Gate_s_fort_always_has_something_to_search()
    {
        MapData? map = RealGameData.Require().Maps.FirstOrDefault(candidate => candidate.WorldName == GameNames.Maps.BlueGate);
        Assert.SkipWhen(map is null, "the game data has no Blue Gate");
        RaidGameData data = new(RealGameData.Data, map, ShippedContent.Value);
        RaidWorld raid = new ScriptedPlayer(gameData: data).Raid;
        string[] cellar = [.. Assert.Single(data.LootRules.Rules, rule => rule.Name == "Ancient Fort cellar").Containers];
        LootSocket[] sockets = [.. map.LootSockets.Where(socket => cellar.Contains(LootContainerIds.Of(socket)))];
        Assert.Equal(11, cellar.Length);
        Assert.Equal(cellar.Length, sockets.Length);
        Assert.Empty(sockets.Intersect(FacingSockets.Find(map.LootSockets)));
        for (int seed = 1; seed <= 20; seed++)
        {
            LootSpawnRules rules = LootSpawnRules.Of(map, data.LootSpawn).ForRaid(map.Rounds[0].ContentQuery, seed);
            LootCatalog loot = new(data, raid.State.Replication, map.Rounds[0].ContentQuery, raid.ActiveDataLayers, seed, rules);
            Assert.InRange(loot.Containers.Count(container => cellar.Contains(container.Id)), 2, 4);
        }
    }
}
