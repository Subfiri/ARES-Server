using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Tests;

public sealed class ArcShrapnelSetsTests
{
    private static readonly ArcDamageModel s_model = ArcDamageCalculatorTests.Wasp;

    [Fact]
    public void Empty_shrapnel_sets_have_no_entries()
    {
        ArcDamageModels damage = new SyntheticGameData().With(content => content with { ArcDamageModels = [s_model] }).Build().ArcDamage;
        Assert.Empty(new ArcShrapnelSets([], damage).ByClass);
    }

    [RealDataFact]
    public void The_shredder_throws_four_waves_of_eight_fragments()
    {
        ArcShrapnel blast = Shredder;
        ArcDamageModel model = RealGameData.Data.ArcDamage.ByClass[Arcs.Shredder.Class.Class];
        Assert.Equal(Arcs.Shredder.Shrapnel!.CapabilityId, blast.Weapon.CapabilityId);
        Assert.Equal((ShredderArc.WeaponPartId, "Weapon_01"), (Assert.Single(blast.Weapon.PartIds), model.Parts[ShredderArc.WeaponPartId].Bone));
        Assert.Equal((1.5, 0.0, 0.0, 1.5), (blast.Weapon.WindUpSeconds, blast.ReadySeconds, blast.DelaySeconds, blast.Weapon.WindDownSeconds));
        Assert.Equal((4, 0.2, 8), (blast.Weapon.Pattern.NumberOfActivations, blast.Weapon.Pattern.TimeBetweenActivations, blast.FragmentsPerWave));
        Assert.Equal((1000.0, 2000.0, 1.5, 26.0, 3, 20.0), (blast.MinRange, blast.MaxRange, blast.TravelFactor, blast.DegreesPerFragment, blast.AimedPerTarget, blast.TargetShrinkage));
        Assert.Equal((15000.0, 1.0), (blast.Weapon.Ability.MuzzleSpeed, blast.Weapon.Ability.GravityScale));
        Assert.Equal((300.0, true, true), (blast.Shockwave.Radius, blast.Shockwave.Occluded, blast.Shockwave.ByExposure));
        Assert.Equal((new ArcAttackDamage(ArcDamageType.Blunt, 25), new ArcAttackDamage(ArcDamageType.Blunt, 25)), (blast.Weapon.Damage, blast.ShockwaveDamage));
        Assert.Equal((ShredderArc.FramePartId, "Body_01"), (model.FramePartId, model.Parts[ShredderArc.FramePartId].Bone));
        Assert.All(Arcs.Shredder.Pieces, piece => Assert.Matches("^(Armor|Hatch)_", model.Parts[piece.PartId].Bone));
    }

    [RealDataTheory]
    [InlineData("class")]
    [InlineData("none")]
    [InlineData("twice")]
    [InlineData("id")]
    [InlineData("part")]
    [InlineData("waves")]
    [InlineData("fragments")]
    [InlineData("time")]
    [InlineData("range")]
    [InlineData("travel")]
    [InlineData("angle")]
    [InlineData("shockwave")]
    [InlineData("damage")]
    public void Blasts_that_cannot_belong_to_their_arc_are_refused(string fault)
    {
        ArcShrapnel blast = Shredder with { Weapon = Shredder.Weapon with { PartIds = [0], Muzzles = [Shredder.Weapon.Muzzles[0] with { PartId = 0 }] } };
        Assert.Same(blast, Assert.Single(Build(s_model.ArcClass, blast).ByClass[s_model.ArcClass].Blasts));
        ArcShrapnel[] faulty = fault switch
        {
            "none" => [],
            "twice" => [blast, blast],
            "id" => [blast with { Weapon = blast.Weapon with { CapabilityId = 256 } }],
            "part" => [blast with { Weapon = blast.Weapon with { PartIds = [s_model.Parts.Count] } }],
            "waves" => [blast with { Weapon = blast.Weapon with { Pattern = blast.Weapon.Pattern with { NumberOfActivations = 0 } } }],
            "fragments" => [blast with { FragmentsPerWave = 0 }],
            "time" => [blast with { DelaySeconds = double.NaN }],
            "range" => [blast with { MinRange = blast.MaxRange + 1 }],
            "travel" => [blast with { TravelFactor = 0 }],
            "angle" => [blast with { DegreesPerFragment = 361 }],
            "shockwave" => [blast with { Shockwave = blast.Shockwave with { Radius = -1 } }],
            "damage" => [blast with { ShockwaveDamage = new ArcAttackDamage(ArcDamageType.Blunt, -1) }],
            _ => [blast],
        };
        Assert.Throws<GameDataException>(() => Build(fault == "class" ? "/Game/Other.Other_C" : s_model.ArcClass, faulty));
    }

    private static ArcShrapnel Shredder => Assert.Single(RealGameData.Data.ArcShrapnel.ByClass[Arcs.Shredder.Class.Class].Blasts);

    private static ArcShrapnelSets Build(string arc, params ArcShrapnel[] blasts) =>
        new([new ArcShrapnelSet(arc, blasts)], new SyntheticGameData().With(content => content with { ArcDamageModels = [s_model] }).Build().ArcDamage);
}
