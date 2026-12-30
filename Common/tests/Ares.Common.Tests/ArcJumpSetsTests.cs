using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

public sealed class ArcJumpSetsTests
{
    private static readonly ArcDamageModel s_model = ArcDamageCalculatorTests.Wasp;

    private static readonly ArcJump s_jump = new(0, "Jump", [0], 1, "/Game/CSM.CSM_C", 0.2, 0, 6.2, "/Game/GA.GA_C", false, 350, 300, [], 75, 5000, [Key(500, 1.2f), Key(4000, 2.6f)], [], 6.2, 10,
        ["/Game/GE.GE_C"], [new ArcAttackDamage(ArcDamageType.Blunt, 50)], new BlastArea("/Game/GA.GA_C", 450, [], true));

    [Fact]
    public void Jumps_are_found_by_class() => Assert.Same(s_jump, Assert.Single(Build(s_model.ArcClass, s_jump).ByClass[s_model.ArcClass].Jumps));

    [Fact]
    public void Empty_jump_sets_have_no_entries()
    {
        ArcDamageModels damage = new SyntheticGameData().With(content => content with { ArcDamageModels = [s_model] }).Build().ArcDamage;
        Assert.Empty(new ArcJumpSets([], damage).ByClass);
    }

    [RealDataFact]
    public void The_leaper_jumps_at_its_target_and_to_get_free()
    {
        IReadOnlyList<ArcJump> jumps = RealGameData.Data.ArcJumps.ByClass[Arcs.Leaper.Class.Class].Jumps;
        Assert.Equal([(0, false), (4, true)], jumps.Select(jump => (jump.CapabilityId, jump.Frees)));
        ArcJump attack = jumps[0];
        Assert.Equal((0.2, 6.2, 350.0, 300.0), (attack.WindUpSeconds, attack.WindDownSeconds, attack.HeightAboveTarget, attack.TargetOffset));
        Assert.Equal((6.2, 450.0), (Math.Round(attack.FallFactor, 3), attack.Area.Radius));
        Assert.InRange(FloatCurve.Evaluate(attack.Airtime, 2073, 0), 1.4, 1.41);
        Assert.Equal(1.75, FloatCurve.Evaluate(attack.Prediction, 2, 0), 3);
        Assert.Equal(0.4, FloatCurve.Evaluate(attack.Area.Falloff, 0.9, 0), 3);
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Blunt, 85), Assert.Single(attack.Damage));
    }

    [RealDataFact]
    public void The_leaper_lets_out_shockwaves_and_the_last_one_destroys_it()
    {
        IReadOnlyList<ArcExplosion> waves = RealGameData.Data.ArcExplosions.ByClass[Arcs.Leaper.Class.Class].Explosions;
        Assert.Equal([(1, 1300.0, 2.5), (2, 2500.0, 5.0)], waves.Select(wave => (wave.CapabilityId, wave.Area.Radius, wave.WindUpSeconds)));
        Assert.All(waves, wave => Assert.Equal(150, wave.RaisedBy));
        Assert.Empty(waves[0].DestroyedPartIds);
        Assert.Contains(RealGameData.Data.ArcDamage.ByClass[Arcs.Leaper.Class.Class].FramePartId, waves[1].DestroyedPartIds);
    }

    [Theory]
    [InlineData("class")]
    [InlineData("none")]
    [InlineData("twice")]
    [InlineData("id")]
    [InlineData("part")]
    [InlineData("time")]
    [InlineData("angle")]
    [InlineData("airtime")]
    [InlineData("order")]
    [InlineData("radius")]
    [InlineData("damage")]
    public void Jumps_that_cannot_belong_to_their_arc_are_refused(string fault)
    {
        ArcJump[] faulty = fault switch
        {
            "none" => [],
            "twice" => [s_jump, s_jump],
            "id" => [s_jump with { CapabilityId = 256 }],
            "part" => [s_jump with { PartIds = [s_model.Parts.Count] }],
            "time" => [s_jump with { WindUpSeconds = double.NaN }],
            "angle" => [s_jump with { MaxLaunchAngle = 91 }],
            "airtime" => [s_jump with { Airtime = [Key(0, 0)] }],
            "order" => [s_jump with { Airtime = [Key(1, 1), Key(0, 1)] }],
            "radius" => [s_jump with { Area = s_jump.Area with { Radius = 0 } }],
            "damage" => [s_jump with { Damage = [new ArcAttackDamage(ArcDamageType.Blunt, -1)] }],
            _ => [s_jump],
        };
        Assert.Throws<GameDataException>(() => Build(fault == "class" ? "/Game/Other.Other_C" : s_model.ArcClass, faulty));
    }

    private static FloatCurveKey Key(float time, float value) => new(time, value, CurveInterpolation.Linear, 0, 0);

    private static ArcJumpSets Build(string arc, params ArcJump[] jumps) =>
        new([new ArcJumpSet(arc, jumps)], new SyntheticGameData().With(content => content with { ArcDamageModels = [s_model] }).Build().ArcDamage);
}
