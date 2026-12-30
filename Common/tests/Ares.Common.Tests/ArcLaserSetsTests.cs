using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Tests;

public sealed class ArcLaserSetsTests
{
    private static readonly ArcDamageModel s_model = ArcDamageCalculatorTests.Wasp;

    private static readonly ArcLaser s_laser = new(0, "Laser", [0], 1, "/Game/CSM.CSM_C", 1.5, 1.5, 1, 0, 4, "/Game/GA.GA_C", 10, 10000, 0, true, false, "/Game/GE.GE_C",
        [new ArcAttackDamage(ArcDamageType.Blunt, 10)], 0.1, true, [new ArcMuzzle(0, "Muzzle", new Transform(Quaternion.Identity, default, Vector3D.One))]);

    [Fact]
    public void Lasers_are_found_by_class()
    {
        ArcLaserSets lasers = Build(s_model.ArcClass, s_laser);
        Assert.Same(s_laser, Assert.Single(lasers.ByClass[s_model.ArcClass].Lasers));
        Assert.Single(lasers.All);
    }

    [Fact]
    public void Empty_laser_sets_have_no_entries()
    {
        ArcDamageModels damage = new SyntheticGameData().With(content => content with { ArcDamageModels = [s_model] }).Build().ArcDamage;
        ArcLaserSets lasers = new([], damage);
        Assert.Empty(lasers.ByClass);
        Assert.Empty(lasers.All);
    }

    [RealDataFact]
    public void The_queen_has_three()
    {
        if (!RealGameData.Data.ArcLasers.ByClass.TryGetValue(Arcs.Queen.Class.Class, out ArcLaserSet? set))
        {
            Assert.Skip("The game data was extracted before it had lasers");
            return;
        }

        Assert.Equal(QueenLasers.All.Select(laser => (int)laser.CapabilityId), set.Lasers.Select(laser => laser.CapabilityId));
        Assert.All(set.Lasers, laser => Assert.Equal((19, 1.0, true), (Assert.Single(laser.PartIds), laser.RequiredIntactness, laser.DamageOnTouch)));

        ArcLaser tracking = set.Lasers[0];
        Assert.Equal((1.5, 4.0, 1.5), (tracking.WindUpSeconds, tracking.BeamSeconds, tracking.WindDownSeconds));
        Assert.Equal(new ArcLaserChase(500, 3000, 500, 9000, 18000), tracking.Chase);
        Assert.Equal((new ArcAttackDamage(ArcDamageType.Blunt, 10), 0.1), (Assert.Single(tracking.Damage), Math.Round(tracking.DamageGapSeconds, 3)));

        ArcLaser swipe = set.Lasers[1];
        Assert.Equal((1.5, 2.0, 1.0), (swipe.WindUpSeconds, swipe.BeamSeconds, swipe.WindDownSeconds));
        Assert.Equal([new ArcLaserSwipeLeg(-1000, -200, 0.8), new ArcLaserSwipeLeg(-200, 2000, 2.5)], swipe.Swipe!);
        Assert.All([tracking, swipe], laser => Assert.Equal((BurningEffects.LaserScorch.Definition.EffectClass, 400.0, 5.0), (laser.Scorch!.Effect, laser.Scorch.Radius, laser.Scorch.Seconds)));

        ArcLaser focused = set.Lasers[2];
        Assert.Equal((3.0, 8, 0.2, 0.1, 1.0), (focused.WindUpSeconds, focused.Beams, Math.Round(focused.BeamGapSeconds, 3), Math.Round(focused.BeamSeconds, 3), focused.WindDownSeconds));
        Assert.Equal((new ArcAttackDamage(ArcDamageType.Thermal, 20), true, null), (Assert.Single(focused.Damage), focused.OncePerBeam, focused.Scorch));
    }

    [Theory]
    [InlineData("class")]
    [InlineData("none")]
    [InlineData("twice")]
    [InlineData("id")]
    [InlineData("part")]
    [InlineData("muzzle")]
    [InlineData("intactness")]
    [InlineData("time")]
    [InlineData("no beam")]
    [InlineData("overlap")]
    [InlineData("radius")]
    [InlineData("no damage")]
    [InlineData("damage")]
    [InlineData("chase")]
    [InlineData("both ways")]
    [InlineData("sweep")]
    [InlineData("scorch")]
    [InlineData("multi target count")]
    [InlineData("multi target timing")]
    [InlineData("multi target cone")]
    [InlineData("pattern kind")]
    [InlineData("pattern duration")]
    [InlineData("pattern randomness")]
    [InlineData("pattern burst type")]
    public void Lasers_that_cannot_belong_to_their_arc_are_refused(string fault)
    {
        ArcLaserChase chase = new(500, 0, 500, 0, 18000);
        ArcLaserMultiTarget deadEye = new(9, null, 0.25, 0.8, 0.15, null, null, null, null);
        ArcActivationPattern procedural = new(ArcActivationPatternKind.Procedural, 8, 0.3, 0.05, 1.25, true, ArcProceduralBurstType.Mixed);
        ArcLaser[] faulty = fault switch
        {
            "none" => [],
            "twice" => [s_laser, s_laser],
            "id" => [s_laser with { CapabilityId = 256 }],
            "part" => [s_laser with { PartIds = [s_model.Parts.Count] }],
            "muzzle" => [s_laser with { Muzzles = [] }],
            "intactness" => [s_laser with { RequiredIntactness = 1.1 }],
            "time" => [s_laser with { WindUpSeconds = double.NaN }],
            "no beam" => [s_laser with { Beams = 0 }],
            "overlap" => [s_laser with { Beams = 2, BeamGapSeconds = 0.1 }],
            "radius" => [s_laser with { Radius = 0 }],
            "no damage" => [s_laser with { Damage = [] }],
            "damage" => [s_laser with { Damage = [new ArcAttackDamage(ArcDamageType.Blunt, -1)] }],
            "chase" => [s_laser with { Chase = chase with { NearSpeed = 0 } }],
            "both ways" => [s_laser with { Chase = chase, Swipe = [new ArcLaserSwipeLeg(0, 1, 1)] }],
            "sweep" => [s_laser with { Swipe = [] }],
            "scorch" => [s_laser with { Scorch = new ArcLaserScorch("/Game/BP.BP_C", "/Game/GE.GE_C", 0, 5, 45) }],
            "multi target count" => [s_laser with { MultiTarget = deadEye with { MaxNumTargets = 0 } }],
            "multi target timing" => [s_laser with { MultiTarget = deadEye with { TimeBetweenShots = -0.05 } }],
            "multi target cone" => [s_laser with { MultiTarget = deadEye with { TargetConeAngleDegrees = double.NaN } }],
            "pattern kind" => [s_laser with { Pattern = procedural with { Kind = ArcActivationPatternKind.Burst } }],
            "pattern duration" => [s_laser with { Pattern = procedural with { DesiredPatternDuration = 0 } }],
            "pattern randomness" => [s_laser with { Pattern = procedural with { TimeBetweenActivationsRandomness = -0.01 } }],
            "pattern burst type" => [s_laser with { Pattern = procedural with { BurstType = (ArcProceduralBurstType)99 } }],
            _ => [s_laser],
        };
        Assert.Throws<GameDataException>(() => Build(fault == "class" ? "/Game/Other.Other_C" : s_model.ArcClass, faulty));
    }

    [Fact]
    public void A_multi_target_laser_keeps_unset_fields_null()
    {
        ArcLaserMultiTarget deadEye = new(9, null, 0.25, 0.8, 0.15, null, null, null, null);
        ArcLaserSets lasers = Build(s_model.ArcClass, s_laser with { BeamSeconds = 0.1, MultiTarget = deadEye });
        Assert.Equal(deadEye, Assert.Single(lasers.ByClass[s_model.ArcClass].Lasers).MultiTarget);
    }

    [Fact]
    public void A_procedural_laser_is_accepted()
    {
        ArcActivationPattern procedural = new(ArcActivationPatternKind.Procedural, 8, 0.3, 0.05, 1.25, true, ArcProceduralBurstType.Mixed);
        ArcLaser laser = s_laser with { Beams = 8, BeamGapSeconds = 0.3, BeamSeconds = 0.1, Pattern = procedural };
        ArcLaserSets lasers = Build(s_model.ArcClass, laser);
        Assert.Equal(procedural, Assert.Single(lasers.ByClass[s_model.ArcClass].Lasers).Pattern);
    }

    private static ArcLaserSets Build(string arc, params ArcLaser[] lasers) =>
        new([new ArcLaserSet(arc, lasers)], new SyntheticGameData().With(content => content with { ArcDamageModels = [s_model] }).Build().ArcDamage);
}
