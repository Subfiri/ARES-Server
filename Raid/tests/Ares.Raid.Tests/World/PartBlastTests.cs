using System.Numerics;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Which parts of a large walking ARC an explosion hurts.</summary>
public sealed class PartBlastTests
{
    private const string Seeker = "DA_Item_HomingMissileGrenade";
    private const string HeavyFuze = "DA_Item_HEGrenade";

    public static TheoryData<string> Large { get; } = [.. new[] { Arcs.Leaper, Arcs.Bastion, Arcs.Bombardier, Arcs.Bully, Arcs.Queen, Arcs.Matriarch }.Select(static arc => arc.Name)];

    [Theory]
    [MemberData(nameof(Large))]
    public void One_Seeker_breaks_at_most_a_part_or_two_and_leaves_the_rest_whole(string name)
    {
        WalkerYard yard = Yard(name);
        Vector3D place = Front(yard);
        HashSet<int> near = [.. Hull(yard).Within(Double3.From(place), Thrown(Seeker).Area.Radius).Select(static part => part.PartId)];
        ArcHealth health = yard.Arcs.Health(yard.Arc)!;
        double[] before = [.. health.Health];
        Explode(yard, Seeker, place);

        Assert.False(yard.Arcs.IsWreck(yard.Arc));
        Assert.InRange(before.Where((was, part) => was > 0 && health.Health[part] <= 0).Count(), 0, 2);
        int frame = health.Model.FramePartId;
        Assert.InRange(health.Health[frame], before[frame] * 0.9, before[frame] - 1);

        // What is out of its reach takes nothing but what hurt parts pass on to those that carry them.
        HashSet<int> reached = [.. near];
        foreach (int part in near)
        {
            for (int above = health.Model.Parts[part].ParentPartId; above >= 0; above = health.Model.Parts[above].ParentPartId)
            {
                _ = reached.Add(above);
            }
        }

        int[] far = [.. Hull(yard).Parts.Where(part => !reached.Contains(part))];
        Assert.NotEmpty(far);
        Assert.All(far, part => Assert.Equal(before[part], health.Health[part]));
    }

    [Theory]
    [MemberData(nameof(Large))]
    public void The_part_it_goes_off_at_takes_more_than_any_farther_one(string name)
    {
        WalkerYard yard = Yard(name);
        Vector3D place = Front(yard);
        BlastArea area = Thrown(HeavyFuze).Area;
        IReadOnlyList<double> shares = Shares(yard, place);

        // Parts overlap where they join, so it can be another one that is right there too.
        ILookup<bool, double> near = Hull(yard).Within(Double3.From(place), area.Radius).ToLookup(static part => part.Distance < 20, part => shares[part.PartId]);
        Assert.InRange(near[true].Max(), near[false].Max(), 1);
        Assert.InRange(shares.Sum(), 0.5, 2.3);
    }

    [Fact]
    public void A_wall_spares_what_stands_behind_it()
    {
        WalkerYard yard = Yard(Arcs.Bastion.Name);
        Vector3D front = Front(yard);
        Vector3D place = front with { X = front.X + 300 };
        int open = Behind(-4000);
        Assert.InRange(Behind(0), 1, open - 1);
        Assert.Equal(0, Behind(2000));
        return;

        // How many parts take anything with a wall two metres ahead of it that is so much higher than the blast.
        int Behind(double height)
        {
            MapCollisionBuilder builder = SyntheticMaps.Builder();
            int cell = builder.AddCell("/Game/Cell", []);
            int wall = builder.AddBody(SyntheticMaps.Body("/Game/Test/SM_Wall.SM_Wall", boxes: [SyntheticMaps.Box(new Vector3(20, 2000, 3000))]));
            builder.AddPlacement(wall, cell, SyntheticMaps.At((float)front.X + 200, (float)front.Y, (float)(place.Z + height - 3000)), CollisionChannelMask.Of(ArcExplosionDefaults.PartOcclusionTraceChannel));
            return Shares(yard, place, blast: new ArcBlast(new CollisionWorld(builder.Build()), PlayerStartCapsule.Group)).Count(static share => share > 0);
        }
    }

    [Fact]
    public void Two_ARCs_share_the_lines_of_a_blast_and_each_takes_about_as_much()
    {
        WalkerYard yard = Yard(Arcs.Bastion.Name);
        Vector3D place = Front(yard);
        double alone = Shares(yard, place).Sum();
        Assert.InRange(Shares(yard, place, arcs: 2).Sum(), alone * 0.6, alone * 1.4);
    }

    [Fact]
    public void Without_the_points_on_its_parts_a_blast_looks_at_the_middle_of_each()
    {
        WalkerYard yard = new(Arcs.Bastion, false, static build => WalkerYard.CallsNoOne(build) with { Walker = build.Walker is { } walker ? walker with { SurfacePoints = [] } : null });
        yard.Run(0.1);
        Vector3D place = Front(yard);
        Assert.Single(Hull(yard).Surface(Hull(yard).Parts[0]));
        Explode(yard, Seeker, place);
        Assert.False(yard.Arcs.IsWreck(yard.Arc));
        Assert.Contains(Shares(yard, place), static share => share > 0);
    }

    private static WalkerYard Yard(string name)
    {
        ArcClass type = Arcs.All.First(arc => arc.Name == name);
        if (!TestGameData.Raid.Data.ArcWalkers.ByClass.TryGetValue(type.Class.Class, out ArcWalker? walker) || walker.Shapes.Count == 0)
        {
            Assert.Skip("The game data was extracted before it had the shapes of walking ARCs' parts");
        }

        WalkerYard yard = new(type, false, WalkerYard.CallsNoOne);
        yard.Run(0.1);
        return yard;
    }

    private static ArcHull Hull(WalkerYard yard) => yard.Arcs.Body(yard.Arc.Index)!.Value.Hull!;

    // Where something that comes straight at its front meets it.
    private static Vector3D Front(WalkerYard yard)
    {
        Vector3D middle = yard.Pose.Location;
        for (double height = 100; height > -300; height -= 20)
        {
            Vector3D start = new(middle.X + 3000, middle.Y, middle.Z + height);
            if (Hull(yard).Meet(start, start with { X = middle.X - 100 }, 5) is { } met)
            {
                return met.Point.ToVector3D();
            }
        }

        throw new InvalidOperationException("Nothing is in front of it");
    }

    internal static JumpMineBlast Thrown(string item)
    {
        ThrowableDefinition thrown = TestGameData.Data.Items.Throwables.First(one => one.TechnicalName == item);
        return thrown.Blast ?? thrown.Missiles!.Blast;
    }

    private static ArcExplosion Explosion(string item)
    {
        JumpMineBlast blast = Thrown(item);
        return new ArcExplosion(0, item, [], 0, false, "", 0, 0, "", 0, "", [blast.Damage!], blast.Area, []);
    }

    private static void Explode(WalkerYard yard, string item, Vector3D place) =>
        _ = yard.Arcs.Explode(Explosion(item), place, new RoundShooter(1, 7, WalkerYard.Target, place, true), yard.Now);

    private static IReadOnlyList<double> Shares(WalkerYard yard, Vector3D place, int arcs = 1, ArcBlast? blast = null) =>
        (blast ?? yard.Arcs.Blast!).PartShares(Explosion(HeavyFuze), place, Hull(yard), yard.Arcs.Health(yard.Arc)!.Health.Count, arcs);
}
