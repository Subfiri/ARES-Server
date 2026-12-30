using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

public sealed class ArcRamSetsTests
{
    private static readonly ArcDamageModel s_model = ArcDamageCalculatorTests.Wasp;

    private static readonly ArcRam s_ram = new(1, "RamMove", [0], 1, "/Game/CSM.CSM_C", 1.5, 0, 30, "/Game/GA.GA_C", 2000, 1.5, 0, 60, true, 75, 0.015, ForceMagnitude.Small, 250,
        "/Game/GE.GE_C", [new ArcAttackDamage(ArcDamageType.Blunt, 40)], true);

    [Fact]
    public void Rams_are_found_by_class()
    {
        ArcRamSets rams = Build(s_model.ArcClass, s_ram);
        Assert.Same(s_ram, Assert.Single(rams.ByClass[s_model.ArcClass].Rams));
        Assert.Single(rams.All);
    }

    [Fact]
    public void Empty_ram_sets_have_no_entries()
    {
        ArcDamageModels damage = new SyntheticGameData().With(content => content with { ArcDamageModels = [s_model] }).Build().ArcDamage;
        ArcRamSets rams = new([], damage);
        Assert.Empty(rams.ByClass);
        Assert.Empty(rams.All);
    }

    [RealDataFact]
    public void The_comet_charges_once_every_half_minute()
    {
        ArcRam ram = Assert.Single(RealGameData.Data.ArcRams.ByClass[Arcs.Comet.Class.Class].Rams);
        Assert.Equal((Arcs.Comet.Ram!.CapabilityId, CometArc.CenterAxisPartId), (ram.CapabilityId, Assert.Single(ram.PartIds)));
        Assert.Equal((1.5, 0.0, 30.0, 1.5), (ram.WindUpSeconds, ram.ReadySeconds, ram.WindDownSeconds, ram.MaxSeconds));
        Assert.Equal((2000.0, 0.0, 60.0, 75.0, 250.0), (ram.Overshoot, ram.TrackingSpeed, ram.MaxTurnDegrees, ram.Reach, ram.MinSpeed));
        Assert.Equal((new ArcAttackDamage(ArcDamageType.Blunt, 40), true, ForceMagnitude.Small), (Assert.Single(ram.Damage), ram.DamageBySpeed, ram.Force));
    }

    [RealDataFact]
    public void The_surveyor_charges_every_ten_seconds_as_long_as_its_core_is_whole()
    {
        ArcRam ram = Assert.Single(RealGameData.Data.ArcRams.ByClass[Arcs.Surveyor.Class.Class].Rams);
        ArcDamageModel model = RealGameData.Data.ArcDamage.ByClass[Arcs.Surveyor.Class.Class];
        Assert.Equal((Arcs.Surveyor.Ram!.CapabilityId, "Core"), (ram.CapabilityId, model.Parts[Assert.Single(ram.PartIds)].Bone));
        Assert.Equal((1.5, 0.0, 10.0, 7.0), (ram.WindUpSeconds, ram.ReadySeconds, ram.WindDownSeconds, ram.MaxSeconds));
        Assert.Equal((new ArcAttackDamage(ArcDamageType.Blunt, 40), true, ForceMagnitude.Medium), (Assert.Single(ram.Damage), ram.DamageBySpeed, ram.Force));
        Assert.Equal((SurveyorArc.FramePartId, "CenterAxis"), (model.FramePartId, model.Parts[SurveyorArc.CenterAxisPartId].Bone));
        Assert.All(Arcs.Surveyor.Pieces, piece => Assert.StartsWith("Armor_", model.Parts[piece.PartId].Bone, StringComparison.Ordinal));
    }

    [RealDataFact]
    public void The_bully_hits_nobody_by_charging_and_burns_those_near_it()
    {
        if (!RealGameData.Data.ArcRams.ByClass.TryGetValue(Arcs.Bully.Class.Class, out ArcRamSet? rams))
        {
            Assert.Skip("The game data was extracted before it had the Bully's charge");
            return;
        }

        ArcRam ram = Assert.Single(rams.Rams);
        Assert.Equal((Arcs.Bully.Ram!.CapabilityId, false), (ram.CapabilityId, ram.Hits));
        Assert.Equal((1.0, 2.0, 10.0), (ram.WindUpSeconds, ram.WindDownSeconds, ram.MaxSeconds));
        Assert.Equal((2000.0, 10000.0, 80.0), (ram.Overshoot, ram.TrackingSpeed, ram.MaxTurnDegrees));
        Assert.Equal(new ArcRamBurn(500, BurningEffects.BullyCharge.Definition.EffectClass), ram.Burn);
        Assert.Empty(ram.Damage);
    }

    [Fact]
    public void A_ram_that_hits_nothing_needs_no_damage() =>
        Assert.Single(Build(s_model.ArcClass, s_ram with { Hits = false, Damage = [], DamageEffect = "", Burn = new ArcRamBurn(500, "/Game/GE.GE_C") }).All);

    [RealDataFact]
    public void The_blast_of_the_comet_starts_from_a_ball()
    {
        ArcExplosion explosion = Assert.Single(RealGameData.Data.ArcExplosions.ByClass[Arcs.Comet.Class.Class].Explosions);
        Assert.Equal(CometAbilities.SelfDestructStateMachineClass, explosion.StateMachineClass);
        Assert.Equal((1.0, 0.5, 0.1), (explosion.WindUpSeconds, explosion.ReadySeconds, Math.Round(explosion.TimerSeconds, 3)));
        Assert.Equal((1200.0, new BlastSource(50, 1, 1, 0.9)), (explosion.Area.Radius, explosion.Area.Source));
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Explosive, 75), Assert.Single(explosion.Damage));
    }

    [Theory]
    [InlineData("class")]
    [InlineData("none")]
    [InlineData("twice")]
    [InlineData("id")]
    [InlineData("part")]
    [InlineData("intactness")]
    [InlineData("time")]
    [InlineData("no time")]
    [InlineData("reach")]
    [InlineData("force")]
    [InlineData("no damage")]
    [InlineData("damage")]
    [InlineData("burn")]
    public void Rams_that_cannot_belong_to_their_arc_are_refused(string fault)
    {
        ArcRam[] faulty = fault switch
        {
            "none" => [],
            "twice" => [s_ram, s_ram],
            "id" => [s_ram with { CapabilityId = 256 }],
            "part" => [s_ram with { PartIds = [s_model.Parts.Count] }],
            "intactness" => [s_ram with { RequiredIntactness = 1.1 }],
            "time" => [s_ram with { WindUpSeconds = double.NaN }],
            "no time" => [s_ram with { MaxSeconds = 0 }],
            "reach" => [s_ram with { Reach = -1 }],
            "force" => [s_ram with { Force = (ForceMagnitude)99 }],
            "no damage" => [s_ram with { Damage = [] }],
            "damage" => [s_ram with { Damage = [new ArcAttackDamage(ArcDamageType.Blunt, -1)] }],
            "burn" => [s_ram with { Burn = new ArcRamBurn(0, "/Game/GE.GE_C") }],
            _ => [s_ram],
        };
        Assert.Throws<GameDataException>(() => Build(fault == "class" ? "/Game/Other.Other_C" : s_model.ArcClass, faulty));
    }

    private static ArcRamSets Build(string arc, params ArcRam[] rams) =>
        new([new ArcRamSet(arc, rams)], new SyntheticGameData().With(content => content with { ArcDamageModels = [s_model] }).Build().ArcDamage);
}
