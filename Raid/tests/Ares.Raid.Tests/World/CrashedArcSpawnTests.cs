using System.Numerics;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Loot;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Where the maps' spawners put the crashed ARC Couriers and Probes of a raid.</summary>
public sealed class CrashedArcSpawnTests
{
    private const int Seeds = 5;

    // A character's capsule, and how far from the prompt it may be.
    private const double CapsuleRadius = 30;
    private const double CapsuleHalfHeight = 90;
    private const double Reach = 200;

    [Theory]
    [InlineData(GameNames.Maps.Dam)]
    [InlineData(GameNames.Maps.Spaceport)]
    [InlineData(GameNames.Maps.BlueGate)]
    [InlineData(GameNames.Maps.BuriedCity)]
    public void Every_round_has_the_wrecks_its_groups_pick(string name)
    {
        MapData map = Map(name);
        foreach (RoundConfiguration round in map.Rounds.Concat(RealGameData.Data.MapConditions.Values))
        {
            DynamicLootGroup[] groups = [.. map.CrashedArcGroups.Where(group => DynamicLootRuns.InRound(group.Rounds, round.ContentQuery))];
            HashSet<string> places = [];
            for (int seed = 1; seed <= Seeds; seed++)
            {
                IReadOnlyList<Arrival> wrecks = Places(map, round, seed);
                Assert.Equal(wrecks.Select(wreck => wreck.Location), Places(map, round, seed).Select(wreck => wreck.Location));
                Assert.InRange(wrecks.Count, groups.Sum(group => group.Min * group.Spawners.Min(Count)), groups.Sum(group => group.Max * group.Spawners.Max(Count)));
                places.Add(string.Join(';', wrecks.Select(wreck => wreck.Location)));
            }

            Assert.True(groups.Length == 0 || places.Count > 1, $"{round.Name} always has the same wrecks");
        }

        return;

        static int Count(DynamicLootSpawner spawner) => spawner.Count ?? 1;
    }

    /// <summary>A storm brings far more of them down than a regular raid.</summary>
    [Fact]
    public void An_Electromagnetic_Storm_has_seventy_wrecks_on_the_Dam()
    {
        MapData map = Map(GameNames.Maps.Dam);
        Assert.InRange(Places(map, map.Rounds[0], 1).Count, 18, 24);
        Assert.Equal(70, Places(map, RealGameData.Data.MapConditions["ElectromagneticStorm"], 1).Count);
    }

    /// <summary>The prompts are computed from the wreck's place, so a mistake there would leave them in the air or in the ground.</summary>
    [Theory]
    [InlineData(GameNames.Maps.Dam)]
    [InlineData(GameNames.Maps.BlueGate)]
    public void Raiders_can_stand_at_the_hatch_of_every_wreck(string name)
    {
        MapData map = Map(name);
        CrashedArcs wrecks = Assert.IsType<CrashedArcs>(Of(map, map.Rounds.MaxBy(round => Places(map, round, 1).Count)!, 1));
        CollisionTrees trees = new(RealMaps.Collision(name), MapCollisionLoader.LoadArrivals(RealGameData.Directory!, out _));
        CollisionWorld bare = new(trees);
        CollisionWorld world = new(trees, arrivals: [.. wrecks.Arrivals]);

        // They stand from the raid's first tick on.
        Assert.Empty(world.TakeGone());
        for (int wreck = 0; wreck < wrecks.States.Count; wreck++)
        {
            DynamicLootPlacement place = wrecks.Place(wreck);
            Vector3D hatch = wrecks.States.Design(wreck).Breach!.Location;
            Assert.True(StandsNear(world, hatch), $"nobody reaches the hatch of {place.Class} at {place.Location}");

            // The wreck itself is in the way: somewhere around its middle it is hit from above before what is there without it.
            int covered = Enumerable.Range(-3, 7).SelectMany(x => Enumerable.Range(-3, 7).Select(y => place.Location with { X = place.Location.X + (x * 50), Y = place.Location.Y + (y * 50) }))
                .Count(spot => Top(world, spot) > Top(bare, spot) + 10);
            Assert.True(covered > 3, $"nothing of {place.Class} lies at {place.Location}");
        }

        return;

        static double Top(CollisionWorld world, Vector3D place) =>
            world.Raycast(place with { Z = place.Z + 200 }, -Vector3.UnitZ, 500, CollisionChannel.Pawn, CollisionComplexity.Simple)?.Point.Z ?? place.Z - 300;
    }

    // Whether a character fits somewhere around a prompt, with ground under it.
    private static bool StandsNear(CollisionWorld world, Vector3D prompt)
    {
        for (int step = 0; step < 16; step++)
        {
            (double sine, double cosine) = Math.SinCos(step * Math.PI / 8);
            foreach (double distance in (double[])[80, 120, 160])
            {
                Vector3D above = new(prompt.X + (distance * cosine), prompt.Y + (distance * sine), prompt.Z + 100);
                if (world.SweepSphere(above, above with { Z = above.Z - 400 }, CapsuleRadius, CollisionChannel.Pawn, CollisionComplexity.Simple) is { StartPenetrating: false } ground
                    && Math.Abs(above.Z - ground.Distance - CapsuleRadius + CapsuleHalfHeight - prompt.Z) < Reach)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static MapData Map(string name)
    {
        GameDataSet data = RealGameData.Require();
        Assert.SkipWhen(data.CrashedArcs.Count == 0, "the game data is older than the crashed ARCs");
        return data.Map(name);
    }

    private static CrashedArcs? Of(MapData map, RoundConfiguration round, int seed) =>
        CrashedArcs.Of(RealGameData.Data.CrashedArcs, map, round.ContentQuery, [.. map.CrashedArcSpawners.Select(spawner => spawner.DataLayer).OfType<string>().Distinct()], seed, (_, _, _, _) => []);

    private static IReadOnlyList<Arrival> Places(MapData map, RoundConfiguration round, int seed) => [.. Of(map, round, seed)?.Arrivals ?? []];
}
