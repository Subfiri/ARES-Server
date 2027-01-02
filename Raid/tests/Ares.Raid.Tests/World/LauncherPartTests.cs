using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>A launcher's rounds against the parts of a walking giant, whose legs reach far out of the ball around its middle.</summary>
public sealed class LauncherPartTests
{
    private const string UpperLeg = "UpperLeg_01_L_02";
    private const string LowerLeg = "LowerLeg_01_L_02";
    private const string FrontUpperLeg = "UpperLeg_01_L_01";
    private const string FrontLowerLeg = "LowerLeg_01_L_01";
    private const string OtherLeg = "LowerLeg_01_R_02";
    private const string Head = "Head_01";

    // Half as thick as the test's boxes around her bones are, in centimetres.
    private const double Thick = 40;

    // How far her head reaches ahead in the test, and how far from her a round starts.
    private const double Snout = 500;
    private const double Away = 1500;

    [Theory]
    [InlineData(UpperLeg, LowerLeg)]
    [InlineData(FrontUpperLeg, FrontLowerLeg)]
    public void A_round_goes_off_on_the_leg_it_touches_and_hurts_that_part_of_it(string upper, string lower)
    {
        WalkerYard yard = Yard();
        (Vector3D hip, Vector3D knee) = (Place(yard, upper), Place(yard, lower));
        Vector3D thigh = new((hip.X + knee.X) / 2, (hip.Y + knee.Y) / 2, (hip.Z + knee.Z) / 2);
        Struck(yard, upper, thigh with { Z = thigh.Z + Away }, new Vector3D(0, 0, -1));

        // Half way down from the knee, from outside.
        (Vector3D shin, Vector3D outward) = Shin(yard, upper, lower);
        Struck(yard, lower, new Vector3D(shin.X + (outward.X * Away), shin.Y + (outward.Y * Away), shin.Z), new Vector3D(-outward.X, -outward.Y, 0));
    }

    [Fact]
    public void A_round_passes_between_two_legs_and_under_her()
    {
        WalkerYard yard = Yard();
        Assert.Null(Between(yard));
    }

    [Fact]
    public void A_round_hits_the_head_where_it_is_turned()
    {
        WalkerYard yard = Yard();
        yard.Player(0, 6000);
        yard.Fight();
        yard.Run(8);
        Vector3D head = Place(yard, Head);
        Vector3D over = head with { Y = head.Y + (Snout / 2), Z = head.Z + Away };
        Assert.Contains($"part {PartOf(yard, Head)} at", Fly(yard, over, new Vector3D(0, 0, -1), 1), StringComparison.Ordinal);
        Assert.DoesNotContain($"part {PartOf(yard, Head)} at", Fly(yard, over with { Y = head.Y - (Snout / 2) }, new Vector3D(0, 0, -1), 0.1) ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public void A_leg_that_broke_off_stops_no_round()
    {
        WalkerYard yard = Yard();
        (Vector3D shin, Vector3D outward) = Shin(yard, UpperLeg, LowerLeg);
        yard.Arcs.Break(yard.Arc, LowerLeg);
        Vector3D from = new(shin.X + (outward.X * 300), shin.Y + (outward.Y * 300), shin.Z);
        Assert.Null(Fly(yard, from, new Vector3D(-outward.X, -outward.Y, 0), 1.0 / 30));
    }

    [Fact]
    public void Her_real_shapes_stop_a_round_at_her_legs_and_let_one_pass_between_them()
    {
        if (TestGameData.Raid.ArcBuilds[Arcs.Matriarch].Walker is not { Shapes.Count: > 0 })
        {
            Assert.Skip("The game data was extracted before it had the shapes of walking ARCs' parts");
        }

        WalkerYard yard = new(Arcs.Matriarch, false, WalkerYard.CallsNoOne);
        yard.Run(0.1);
        (Vector3D shin, Vector3D outward) = Shin(yard, UpperLeg, LowerLeg);
        string? end = Fly(yard, new Vector3D(shin.X + (outward.X * Away), shin.Y + (outward.Y * Away), shin.Z), new Vector3D(-outward.X, -outward.Y, 0), 1.0 / 7);
        Assert.Contains($"arc #{yard.Arc.Index} part", end, StringComparison.Ordinal);
        Assert.Null(Between(yard));
    }

    // Has a round hit a part of a leg, which takes most of its damage; the leg on the other side takes none.
    private static void Struck(WalkerYard yard, string bone, Vector3D from, Vector3D direction)
    {
        (int part, int other) = (PartOf(yard, bone), PartOf(yard, OtherLeg));
        ArcHealth health = yard.Arcs.Health(yard.Arc)!;
        double[] before = [.. health.Health];
        Assert.Contains($"arc #{yard.Arc.Index} part {part} at", Fly(yard, from, direction, 1), StringComparison.Ordinal);
        double resistance = TestGameData.Raid.ArcDamage.Resistance(health.Model.Parts[part].ResistanceGroup, ArcDamageType.Explosive);
        double dealt = LauncherTests.Shot(LauncherTests.Hullcracker).Stats.Firearm.Projectile!.Effects[0].ExplosiveDamage;
        Assert.InRange(before[part] - health.Health[part], dealt * (1 - resistance) * 0.8, dealt * (1 - resistance));
        Assert.Equal(before[other], health.Health[other]);
    }

    // Fires a round low above the floor across her, between her front and her middle leg; what it met.
    private static string? Between(WalkerYard yard)
    {
        (Vector3D front, Vector3D middle) = (Place(yard, FrontLowerLeg), Place(yard, LowerLeg));
        return Fly(yard, new Vector3D((front.X + middle.X) / 2, middle.Y - Away, WalkerYard.FloorHeight + 60), new Vector3D(0, 1, 0), 0.15);
    }

    private static WalkerYard Yard()
    {
        WalkerYard yard = new(Arcs.Matriarch, false, static build => WalkerYard.CallsNoOne(build) with { Walker = build.Walker is { } walker && walker.ArcClass == Arcs.Matriarch.Class.Class ? Boxed(walker) : build.Walker });
        yard.Run(0.1);
        return yard;
    }

    // Her, with a box around each bone of her legs and one on her head that reaches ahead.
    private static ArcWalker Boxed(ArcWalker walker) => walker with
    {
        Shapes =
        [
            .. from body in walker.Bodies
               where body.Joint is not null
               let end = body.Bone == Head ? new Vector3D(Snout, 0, 0) : body.Foot ?? walker.Bodies.First(child => child.Joint?.ParentPartId == body.PartId).Joint!.Parent.Location
               select new ArcBodyShape(body.PartId, body.PartId, Box(end)),
        ],
    };

    // The corners of a box from a body's place to the end of its bone.
    private static Vector3D[] Box(Vector3D end) =>
    [
        .. from x in Around(end.X)
           from y in Around(end.Y)
           from z in Around(end.Z)
           select new Vector3D(x, y, z),
    ];

    private static double[] Around(double end) => [Math.Min(end, 0) - Thick, Math.Max(end, 0) + Thick];

    // The middle of the lower part of a leg that stands on the floor, and the way the leg goes out from her.
    private static (Vector3D Middle, Vector3D Outward) Shin(WalkerYard yard, string upper, string lower)
    {
        (Vector3D hip, Vector3D knee) = (Place(yard, upper), Place(yard, lower));
        double flat = double.Hypot(knee.X - hip.X, knee.Y - hip.Y);
        Vector3D outward = new((knee.X - hip.X) / flat, (knee.Y - hip.Y) / flat, 0);
        ArcFootStance foot = ((ArcWalkingProfile)TestGameData.Raid.ArcBuilds[Arcs.Matriarch].Profile.Movement!).Stance.First(stance => stance.Bone == lower);
        return (new Vector3D((knee.X + WalkerYard.Place.X + foot.Forward) / 2, (knee.Y + WalkerYard.Place.Y + foot.Right) / 2, (knee.Z + WalkerYard.FloorHeight) / 2), outward);
    }

    private static int PartOf(WalkerYard yard, string bone) => yard.Arcs.Health(yard.Arc)!.Model.Parts.First(part => part.Bone == bone).PartId;

    private static Vector3D Place(WalkerYard yard, string bone) => yard.Arcs.PartPlace(yard.Arc, PartOf(yard, bone));

    // Fires a round that flies for a while; what the raid notes about what it met, or null.
    private static string? Fly(WalkerYard yard, Vector3D from, Vector3D direction, double seconds)
    {
        LaunchedRounds rounds = new(yard.Arcs, null, PlayerStartCapsule.Group, TestGameData.Raid.PlayerHitZones, () => [], static _ => { });
        rounds.Launch(new RoundShooter(1, 7, WalkerYard.Target, from, false), LauncherTests.Shot(LauncherTests.Hullcracker), new WeaponAim(from, from, direction), yard.Now);
        rounds.Advance(yard.Now + seconds);
        return rounds.Events.SingleOrDefault();
    }
}
