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

/// <summary>Where the maps' spawners put the wrecks of a raid: crashed Couriers and Probes, Rocketeers and Wasps.</summary>
public sealed class CrashedArcSpawnTests
{
    private const int Seeds = 5;

    // Wrecks there are ids for before those of the launched ziplines (CrashedArcCatalog).
    private const int MostIds = 256;

    // A character's capsule, and how far from the prompt it may be.
    private const double CapsuleRadius = 30;
    private const double CapsuleHalfHeight = 90;
    private const double Reach = 200;

    [Theory]
    [InlineData(GameNames.Maps.Dam)]
    [InlineData(GameNames.Maps.Spaceport)]
    [InlineData(GameNames.Maps.BlueGate)]
    [InlineData(GameNames.Maps.BuriedCity)]
    [InlineData(GameNames.Maps.StellaMontis)]
    [InlineData(GameNames.Maps.RivenTides)]
    [InlineData(GameNames.Maps.PendolaPass)]
    public void Every_round_has_the_wrecks_its_groups_pick(string name)
    {
        MapData map = Map(name);
        foreach (RoundConfiguration round in map.Rounds.Concat(RealGameData.Data.MapConditions.Values))
        {
            DynamicLootGroup[] groups = [.. map.CrashedArcGroups.Where(group => DynamicLootRuns.InRound(group.Rounds, round.ContentQuery))];

            // A spawner that several groups pick runs once, so only groups without a spawner of an earlier one are sure to add theirs.
            DynamicLootGroup[] apart = [.. groups.Where((group, index) => !groups.Take(index).Any(earlier => earlier.Spawners.Intersect(group.Spawners).Any()))];
            HashSet<string> places = [];
            for (int seed = 1; seed <= Seeds; seed++)
            {
                IReadOnlyList<Arrival> wrecks = Places(map, round, seed);
                Assert.Equal(wrecks.Select(wreck => wreck.Location), Places(map, round, seed).Select(wreck => wreck.Location));
                Assert.InRange(wrecks.Count, apart.Sum(group => Fewest(group) * group.Spawners.Min(Count)), groups.Sum(group => group.Max * group.Spawners.Max(Count)));
                Assert.DoesNotContain(wrecks, wreck => wreck.Package is HuskClasses.StunningRocketeer or HuskClasses.StunningWasp);
                Assert.InRange(wrecks.Count, 0, MostIds);
                places.Add(string.Join(';', wrecks.Select(wreck => wreck.Location)));
            }

            Assert.True(groups.Length == 0 || places.Count > 1, $"{round.Name} always has the same wrecks");
        }

        return;

        static int Count(DynamicLootSpawner spawner) => spawner.Count ?? 1;

        // Every spawner of a group that may draw a wreck that shocks may stay empty.
        static int Fewest(DynamicLootGroup group) => Math.Max(0, group.Min - group.Spawners.Count(spawner => spawner.Classes.Any(entry => HuskClasses.IsStunning(entry.Class))));
    }

    /// <summary>A storm brings far more Couriers and Probes down than a regular raid.</summary>
    [Fact]
    public void An_Electromagnetic_Storm_has_seventy_crashed_ARCs_on_the_Dam()
    {
        MapData map = Map(GameNames.Maps.Dam);
        Assert.InRange(Crashed(map.Rounds[0]), 18, 24);
        Assert.Equal(70, Crashed(RealGameData.Data.MapConditions["ElectromagneticStorm"]));
        return;

        int Crashed(RoundConfiguration round) => Places(map, round, 1).Count(wreck => wreck.Package is CrashedArcClasses.Courier or CrashedArcClasses.Probe);
    }

    /// <summary>The Dam always has some, and eight more places where a Wasp lies or one that shocks would.</summary>
    [Fact]
    public void A_regular_raid_has_Rocketeers_and_Wasps_on_the_Dam()
    {
        MapData map = Map(GameNames.Maps.Dam);
        Assert.SkipUnless(RealGameData.Data.CrashedArcs.Keys.Any(HuskClasses.IsStunning), "the game data is older than the husks of the spawners");
        int[] wasps =
        [
            .. Enumerable.Range(1, Seeds).Select(seed =>
            {
                IReadOnlyList<Arrival> wrecks = Places(map, map.Rounds[0], seed);
                Assert.InRange(wrecks.Count(wreck => wreck.Package == HuskClasses.Rocketeer), 10, 13);
                return wrecks.Count(wreck => wreck.Package == HuskClasses.Wasp);
            }),
        ];
        Assert.All(wasps, count => Assert.InRange(count, 15, 18 + 8));

        // The draw of the eight goes both ways.
        Assert.True(wasps.Distinct().Count() > 1);
    }

    /// <summary>The prompts are computed from the wreck's place, so a mistake there would leave them in the air or in the ground.</summary>
    [Theory]
    [InlineData(GameNames.Maps.Dam)]
    [InlineData(GameNames.Maps.BlueGate)]
    [InlineData(GameNames.Maps.Spaceport)]
    public void Raiders_can_stand_at_the_prompt_of_every_wreck(string name)
    {
        MapData map = Map(name);
        CrashedArcs wrecks = Assert.IsType<CrashedArcs>(Of(map, map.Rounds.MaxBy(round => Places(map, round, 1).Count)!, 1));
        CollisionTrees trees = new(RealMaps.Collision(name), MapCollisionLoader.LoadArrivals(RealGameData.Directory!, out _));
        CollisionWorld bare = new(trees);
        CollisionWorld world = new(trees, arrivals: [.. wrecks.Arrivals]);

        // They stand from the raid's first tick on.
        Assert.Empty(world.TakeGone());
        int buried = 0;
        for (int wreck = 0; wreck < wrecks.States.Count; wreck++)
        {
            DynamicLootPlacement place = wrecks.Place(wreck);
            Husk design = wrecks.States.Design(wreck);
            Assert.True(StandsNear(world, (design.Breach ?? design.Searches[0]).Location), $"nobody reaches the prompt of {place.Class} at {place.Location}");

            // The wreck itself is in the way: somewhere around its middle it is hit from above before what is there without it. A
            // Rocketeer or a Wasp is small enough to lie under something.
            (double step, double above) = design.Breach is null ? (20, 80) : (50, 200);
            int covered = Enumerable.Range(-3, 7).SelectMany(x => Enumerable.Range(-3, 7).Select(y => place.Location with { X = place.Location.X + (x * step), Y = place.Location.Y + (y * step) }))
                .Count(spot => Top(world, spot, above) > Top(bare, spot, above) + 10);
            Assert.True(covered > 3 || design.Breach is null, $"only {covered} spots of {place.Class} at {place.Location} are in the way");
            buried += covered == 0 ? 1 : 0;
        }

        // Spaceport has two spawners for a Wasp at one place half a metre below a surface.
        Assert.InRange(buried, 0, 2);
        return;

        static double Top(CollisionWorld world, Vector3D place, double above) =>
            world.Raycast(place with { Z = place.Z + above }, -Vector3.UnitZ, above + 300, CollisionChannel.Pawn, CollisionComplexity.Simple)?.Point.Z ?? place.Z - 300;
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
