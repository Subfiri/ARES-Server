using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Physics;

namespace Ares.Common.Tests;

/// <summary>The walking ARCs' bodies as the game data has them.</summary>
public sealed class WalkerBodyTests
{
    [RealDataFact]
    public void The_Leaper_stands_on_four_legs_of_two_parts()
    {
        if (!RealGameData.Data.ArcWalkers.ByClass.TryGetValue(LeaperArc.Class.Class.Class, out ArcWalker? leaper))
        {
            Assert.Skip("The game data was extracted before it had walkers");
        }

        ArcWalkerBody[] uppers = [.. leaper.Bodies.Where(body => body.Joint?.ParentPartId == LeaperArc.FramePartId)];
        ArcWalkerBody[] lowers = [.. leaper.Bodies.Where(body => body.Foot is not null)];

        Assert.Equal(9, leaper.Bodies.Count);
        Assert.Equal((4, 4), (uppers.Length, lowers.Length));
        Assert.All(uppers, upper => Assert.True(upper.Joint is { Swing1: > 0, Swing2: > 0, Twist: > 0 }));
        Assert.Equal(uppers.Select(upper => upper.PartId).Order(), lowers.Select(lower => lower.Joint!.ParentPartId).Order());
        Assert.All(lowers, lower => Assert.True(lower is { Joint: { Swing1: 0, Swing2: 0, Twist: > 0 }, Foot.X: >= 300 and <= 400 }));
    }

    [RealDataFact]
    public void The_Bastion_stands_on_six_legs_and_its_head_turns_on_a_pivot_that_nothing_holds()
    {
        if (!RealGameData.Data.ArcWalkers.ByClass.TryGetValue(BastionArc.Class.Class.Class, out ArcWalker? bastion))
        {
            Assert.Skip("The game data was extracted before it had the Bastion");
        }

        Assert.Equal(15, bastion.Bodies.Count);
        Assert.Equal(6, bastion.Bodies.Count(body => body.Foot is not null));
        ArcWalkerJoint pivot = bastion.Bodies.Single(body => body.PartId == BastionArc.HeadPivotPartId).Joint!;
        ArcWalkerJoint head = bastion.Bodies.Single(body => body.PartId == BastionArc.HeadPartId).Joint!;
        Assert.Equal((BastionArc.FramePartId, 180, 180, 180), (pivot.ParentPartId, pivot.Swing1, pivot.Swing2, pivot.Twist));
        Assert.Equal((BastionArc.HeadPivotPartId, 0, 0, 180), (head.ParentPartId, head.Swing1, head.Swing2, head.Twist));

        // The head's armor, two pieces on each side of it.
        ArcWalkerPart[] armor = [.. bastion.Carried.Where(part => !part.Empty)];
        Assert.Equal([4, 5, 6, 7], armor.Select(part => part.PartId));
        Assert.All(armor, part => Assert.Equal(BastionArc.HeadPartId, part.BodyPartId));
        Assert.All(armor, part => Assert.Equal(part.PartId % 2 == 0, part.Location.Y < 0));

        // Its core and its gun's pivot are large.
        if (bastion.Carried.Any(part => part.Empty))
        {
            Assert.Equal([3, 12], bastion.Carried.Where(part => part.Empty).Select(part => part.PartId));
        }

        // The plates on the left are those on the right turned over; the rear ones lean by 5 degrees.
        Quaternion[] turns = [new(0, -1, 0, 0), Quaternion.Identity, new(0, -0.999048, 0, 0.043619), new(0, 0.043619, 0, 0.999048)];
        Assert.All(armor.Where(part => part.Rotation is not null).Zip(turns), pair => Assert.Equal(1, Math.Abs(Dot(pair.First.Rotation!.Value, pair.Second)), 0.00001));

        ArcWeapon gun = Assert.Single(RealGameData.Data.ArcWeapons.ByClass[BastionArc.Class.Class.Class].Weapons);
        Assert.Equal((BastionGun.StateMachineClass, BastionGun.PartId), (gun.StateMachineClass, Assert.Single(gun.PartIds)));
    }

    [RealDataFact]
    public void The_Bombardier_stands_on_six_legs_and_carries_a_mortar_on_its_head()
    {
        if (!RealGameData.Data.ArcWalkers.ByClass.TryGetValue(BombardierArc.Class.Class.Class, out ArcWalker? bombardier))
        {
            Assert.Skip("The game data was extracted before it had the Bombardier");
        }

        Assert.Equal(6, bombardier.Bodies.Count(body => body.Foot is not null));
        Assert.Equal(BombardierArc.HeadPivotPartId, bombardier.Bodies.Single(body => body.PartId == BombardierArc.HeadPartId).Joint!.ParentPartId);
        ArcWeapon mortar = Assert.Single(RealGameData.Data.ArcWeapons.ByClass[BombardierArc.Class.Class.Class].Weapons);
        Assert.NotNull(mortar.Mortar);
        Assert.Equal((BombardierMortar.StateMachineClass, BombardierMortar.PartId, BombardierMortar.CapabilityId),
            (mortar.StateMachineClass, Assert.Single(mortar.PartIds), mortar.CapabilityId));

        // It is searched part by part: its head, and both parts of every leg.
        ArcDamageModel model = RealGameData.Data.ArcDamage.ByClass[BombardierArc.Class.Class.Class];
        Assert.Equal(model.Parts.Where(part => part.Tags.Contains("Part.Decorator.Group.Scavenge")).Select(part => part.PartId),
            [BombardierArc.HeadPartId, .. BombardierArc.Class.OtherSearchedParts]);
    }

    [RealDataTheory]
    [InlineData("queen")]
    [InlineData("matriarch")]
    public void A_giant_stands_on_six_legs_whose_feet_hurt_and_whose_parts_are_searched(string name)
    {
        ArcClass type = Arcs.Find(name)!;
        if (!RealGameData.Data.ArcWalkers.ByClass.TryGetValue(type.Class.Class, out ArcWalker? giant) || giant.Trample is null)
        {
            Assert.Skip("The game data was extracted before it had the " + name);
        }

        ArcTrample trample = giant.Trample;
        Assert.Equal(14, giant.Bodies.Count);
        Assert.Equal(type.Feet!.LowerLegs.Order(), giant.Bodies.Where(body => body.Foot is not null).Select(body => body.PartId).Order());
        Assert.Equal((25, 250), (trample.Damage.Amount, trample.Area.Radius));
        Assert.True(trample.Swing.MinimumSpeed < trample.Swing.FullSpeed);

        // The core, and both parts of every leg with their armor.
        ArcDamageModel model = RealGameData.Data.ArcDamage.ByClass[type.Class.Class];
        Assert.Equal(model.Parts.Where(part => part.Tags.Contains("Part.Decorator.Group.Scavenge")).Select(part => part.PartId),
            [type.SearchedPart!.Value.PartId, .. type.OtherSearchedParts]);
    }

    [RealDataTheory]
    [InlineData("queen", 3, 18, 20)]
    [InlineData("matriarch", 3, 24, 29)]
    public void A_giant_s_large_parts_are_moved_by_the_server_though_nothing_is_in_them(string name, int first, int last, int launcher)
    {
        ArcClass type = Arcs.Find(name)!;
        if (!RealGameData.Data.ArcWalkers.ByClass.TryGetValue(type.Class.Class, out ArcWalker? giant) || !giant.Carried.Any(part => part.Empty))
        {
            Assert.Skip("The game data was extracted before it had the large parts of walkers");
        }

        // What sits on the head but the smaller parts inside it and the hatch, which stays on, and the cover and the weak point of each knee.
        ArcDamageModel model = RealGameData.Data.ArcDamage.ByClass[type.Class.Class];
        IEnumerable<int> onHead = Enumerable.Range(first, last - first + 1).Where(part => !model.Parts[part].Bone.Contains("HatchFrame", StringComparison.Ordinal));
        IEnumerable<int> knees = model.Parts.Where(part => part.Bone.StartsWith("LowerLeg_01_Insides", StringComparison.Ordinal) || part.Bone.StartsWith("LowerLeg_01_Weakpoint", StringComparison.Ordinal))
            .Select(part => part.PartId);
        Assert.Equal([.. onHead, launcher, .. knees], giant.Carried.Where(part => part.Empty).Select(part => part.PartId));

        // Were everything off, clients could still be told of all of it: the head, both parts of every leg and what sits on them.
        Assert.InRange(1 + (2 * type.Feet!.LowerLegs.Count) + giant.Carried.Count, 1, ArcPartPoses.Capacity);
    }

    [RealDataFact]
    public void Walkers_hurt_whom_their_bodies_run_into_by_how_fast_they_are()
    {
        if (!RealGameData.Data.ArcWalkers.ByClass.TryGetValue(BullyArc.Class.Class.Class, out ArcWalker? walker) || walker.BodyHit is not { } bully)
        {
            Assert.Skip("The game data was extracted before it had what the bodies of walking ARCs do");
            return;
        }

        Assert.Equal((new ArcAttackDamage(ArcDamageType.Blunt, 17), 0.5), (bully.Damage with { Amount = Math.Round(bully.Damage.Amount, 3) }, bully.Share(1000)));
        Assert.Equal([ForceMagnitude.None, ForceMagnitude.Heavy, ForceMagnitude.VeryHeavy], new[] { 500.0, 700, 1700 }.Select(bully.PushAt));

        // The body and both parts of every leg, with what sits on them.
        Assert.Equal([BullyArc.FramePartId, 32, 33, 39, 40, 46, 47, 53, 54], bully.Shapes.Select(shape => shape.BodyPartId).Distinct().Order());
        ArcBodyHit leaper = RealGameData.Data.ArcWalkers.ByClass[Arcs.Leaper.Class.Class].BodyHit!;
        Assert.Equal((0.0, 1.0), (leaper.Share(150), leaper.Share(650)));
        Assert.All([Arcs.Leaper, Arcs.Bastion, Arcs.Bombardier, Arcs.Bully],
            arc => Assert.Equal(0.7, RealGameData.Data.ArcWalkers.ByClass[arc.Class.Class].BodyHit!.ImmuneSeconds, 0.001));
    }

    [RealDataFact]
    public void Every_walker_has_the_shapes_of_its_body_and_of_both_parts_of_each_leg()
    {
        ArcWalker[] walkers = [.. RealGameData.Data.ArcWalkers.ByClass.Values];
        if (walkers.All(walker => walker.Shapes.Count == 0))
        {
            Assert.Skip("The game data was extracted before it had the shapes of walking ARCs' parts");
        }

        Assert.All(walkers, walker =>
        {
            HashSet<int> shaped = [.. walker.Shapes.Select(shape => shape.BodyPartId)];
            Assert.All(walker.Bodies.Where(body => body.Foot is not null), leg => Assert.Superset(new HashSet<int> { leg.PartId, leg.Joint!.ParentPartId }, shaped));
            Assert.Contains(walker.Bodies[0].PartId, shaped);
        });
    }

    [RealDataFact]
    public void Every_part_of_a_walker_with_a_shape_has_points_on_it()
    {
        ArcWalker[] walkers = [.. RealGameData.Data.ArcWalkers.ByClass.Values];
        if (walkers.All(walker => walker.SurfacePoints.Count == 0))
        {
            Assert.Skip("The game data was extracted before it had the points on walking ARCs' parts");
        }

        Assert.All(walkers, walker =>
        {
            ILookup<(int, int), Vector3D> shapes = walker.Shapes.SelectMany(shape => shape.Points, (shape, point) => (Part: (shape.PartId, shape.BodyPartId), point)).ToLookup(corner => corner.Part, corner => corner.point);
            Assert.Equal(shapes.Select(shape => shape.Key).Order(), walker.SurfacePoints.Select(part => (part.PartId, part.BodyPartId)).Order());
            Assert.All(walker.SurfacePoints, part =>
            {
                Vector3D[] corners = [.. shapes[(part.PartId, part.BodyPartId)]];
                Assert.InRange(part.Points.Count, 1, 4);
                foreach (Func<Vector3D, double> axis in (Func<Vector3D, double>[])[point => point.X, point => point.Y, point => point.Z])
                {
                    Assert.InRange(part.Points.Min(axis), corners.Min(axis) - 10, corners.Max(axis) + 10);
                    Assert.InRange(part.Points.Max(axis), corners.Min(axis) - 10, corners.Max(axis) + 10);
                }
            });
        });
    }

    [RealDataFact]
    public void The_Bully_stands_on_four_legs_and_carries_a_grenade_launcher_on_its_head()
    {
        if (!RealGameData.Data.ArcWalkers.ByClass.TryGetValue(BullyArc.Class.Class.Class, out ArcWalker? bully))
        {
            Assert.Skip("The game data was extracted before it had the Bully");
        }

        Assert.Equal(["LowerLeg_01_L", "LowerLeg_01_R", "LowerLeg_02_L", "LowerLeg_02_R"], bully.Bodies.Where(body => body.Foot is not null).Select(body => body.Bone));
        Assert.Equal(BullyArc.HeadPivotPartId, bully.Bodies.Single(body => body.PartId == BullyArc.HeadPartId).Joint!.ParentPartId);
        ArcWeapon launcher = RealGameData.Data.ArcWeapons.ByClass[BullyArc.Class.Class.Class].Weapons.First(weapon => weapon.CapabilityId == BullyLauncher.CapabilityId);
        Assert.NotNull(launcher.Mortar?.Scatter);
        Assert.Equal((BullyLauncher.StateMachineClass, BullyLauncher.PartId), (launcher.StateMachineClass, Assert.Single(launcher.PartIds)));

        // Its shotgun has all of its 25 pellets from the game, and the head carries it too.
        ArcWeapon shotgun = RealGameData.Data.ArcWeapons.ByClass[BullyArc.Class.Class.Class].Weapons.Single(weapon => weapon.CapabilityId == BullyArc.ShotgunCapabilityId);
        Assert.Equal((1.0, 1.0, 25, 0.01, 3.0), (shotgun.WindUpSeconds, shotgun.WindDownSeconds, shotgun.Pellets!.Count, shotgun.Pellets.ShotSeconds, shotgun.Pellets.HorizontalFactor));
        Assert.Equal((-5.0, 0.0, new ArcAttackDamage(0, 15)), (shotgun.Pellets.FirstRise, shotgun.Pellets.LastRise, shotgun.Damage));

        // It is searched part by part: its body, its head, and both parts of every leg.
        ArcDamageModel model = RealGameData.Data.ArcDamage.ByClass[BullyArc.Class.Class.Class];
        Assert.Equal(["Part.Decorator.ID.Head"], model.Parts[BullyArc.Class.SearchedPart!.Value.PartId].Tags.Where(tag => tag.StartsWith("Part.Decorator.ID.", StringComparison.Ordinal)));
        Assert.Equal(Searched("Part.Decorator.ID.Frame", "Frame").Concat(Searched("Part.Decorator.ID.Leg", "Legs")),
            BullyArc.Class.OtherSearchedParts.Select(part => (part, BullyArc.Class.OtherSearchedKinds[part])));

        return;

        IEnumerable<(int, string)> Searched(string tag, string kind) => model.Parts.Where(part => part.Tags.Contains(tag)).Select(part => (part.PartId, kind));
    }

    private static double Dot(Quaternion a, Quaternion b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z) + (a.W * b.W);
}
