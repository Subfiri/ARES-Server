using Ares.Common.Game.Content;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Tests;

public sealed class ArcFlameTests
{
    [Fact]
    public void The_firefly_flies_and_burns_and_has_no_gun()
    {
        ArcProfile firefly = ShippedContent.Value.ArcProfiles[Arcs.Firefly];
        ArcFlameProfile profile = firefly.Flame!;
        Assert.Equal((3.0, 3.5, 1200.0, 0.0), (profile.FirstDelayMinSeconds, profile.FirstDelayMaxSeconds, profile.MaxDistance, profile.ShieldBypass));
        Assert.Null(firefly.Shooting);
        Assert.Equal(327, firefly.Flight!.CruiseSpeed);
    }

    [RealDataFact]
    public void Its_flamethrower_is_read_whole_and_costs_what_a_wasp_does()
    {
        GameDataSet data = RealGameData.Data;
        ArcFlame flame = Assert.Single(data.ArcFlames.ByClass[Arcs.Firefly.Class.Class].Flames);
        Assert.Equal(Arcs.Firefly.Flamethrower!.StateMachineClass, flame.StateMachineClass);
        Assert.Equal(Arcs.Firefly.Flamethrower.AbilityClass, flame.AbilityClass);
        Assert.Equal([3.2, 4.9], flame.Patterns.Select(pattern => Math.Round(pattern.DesiredPatternDuration, 3)));
        Assert.Equal((1.0, 1.5, 4.0), (flame.WindUpSeconds, flame.WindDownSeconds, flame.DurationSeconds));
        Assert.Equal((1200.0, 45.0, 1.0, 0.25), (flame.Range, flame.Radius, flame.StartRadius, flame.GravityScale));
        Assert.Equal(data.ArcSpawnCosts[Arcs.Wasp.Class.Class], data.ArcSpawnCosts[Arcs.Firefly.Class.Class]);
    }

    [Fact]
    public void Only_the_fireball_leaves_fire_on_the_ground()
    {
        AresContent content = ShippedContent.Value;
        ArcGroundFireProfile fire = Assert.IsType<ArcGroundFireProfile>(content.ArcProfiles[Arcs.Fireball].Flame!.GroundFire);
        Assert.True(fire.BallRadius > 0 && fire.MinPitchDegrees < fire.MaxPitchDegrees);
        Assert.Null(content.ArcProfiles[Arcs.Firefly].Flame!.GroundFire);
    }

    [RealDataFact]
    public void The_fireball_throws_a_single_flame_that_ends_when_its_target_leaves()
    {
        ArcFlame flame = Assert.Single(RealGameData.Data.ArcFlames.ByClass[Arcs.Fireball.Class.Class].Flames);
        Assert.Equal((Arcs.Fireball.Flamethrower!.StateMachineClass, Arcs.Fireball.Flamethrower.AbilityClass), (flame.StateMachineClass, flame.AbilityClass));
        Assert.Equal(GameNames.BurningEffects.Fire, flame.DamageEffect);
        Assert.Empty(flame.Patterns);
        Assert.Equal((1.0, 0.5, 20.0, true), (flame.WindUpSeconds, flame.WindDownSeconds, flame.DurationSeconds, flame.EndsOutOfRange));
        Assert.Equal((600.0, 150.0, 150.0, 2000.0, 1), (flame.Range, flame.Radius, flame.StartRadius, flame.TravelSpeed, flame.MaxTraces));
        Assert.Contains(FireballArc.LeftArmPartId, flame.PartIds);
        Assert.False(Assert.Single(RealGameData.Data.ArcFlames.ByClass[Arcs.Firefly.Class.Class].Flames).EndsOutOfRange);
    }

    [Fact]
    public void A_flame_out_of_range_or_of_an_unknown_part_is_refused()
    {
        ArcFlame flame = new(0, "Primary", [1], 0.5, true, "/Game/CSM.CSM_C", 1, 1.5, [new ArcActivationPattern(ArcActivationPatternKind.Procedural, 3, 1.2, 0.2, 3.2, true, default)],
            "/Game/GA.GA_C", "/Game/GE.GE_C", 4, 0.7, 0.9, false, 1200, 45, 1, 0.8, 0.25, 1200, 4, -50, [new ArcMuzzle(1, "Barrel", new Transform(Quaternion.Identity, new Vector3D(50, 0, -35), Vector3D.One))]);
        ArcDamageModel arc = ArcDamageCalculatorTests.Wasp;
        ArcDamageModels damage = new SyntheticGameData().With(content => content with { ArcDamageModels = [arc] }).Build().ArcDamage;

        Assert.Same(flame, new ArcFlameSets([new ArcFlameSet(arc.ArcClass, [flame])], damage).ByClass[arc.ArcClass].Flames[0]);
        // One without a pattern throws a single flame.
        ArcFlame single = flame with { Patterns = [] };
        Assert.Same(single, new ArcFlameSets([new ArcFlameSet(arc.ArcClass, [single])], damage).ByClass[arc.ArcClass].Flames[0]);
        Assert.All(
            (ArcFlame[])[flame with { PartIds = [2] }, flame with { Range = 80 }, flame with { TravelSpeed = 0 }, flame with { MaxTraces = 0 }, flame with { MinGapSeconds = 1 }],
            wrong => Assert.Throws<GameDataException>(() => new ArcFlameSets([new ArcFlameSet(arc.ArcClass, [wrong])], damage)));
    }

    [Fact]
    public void Empty_flame_sets_have_no_entries_by_class()
    {
        ArcDamageModels damage = new SyntheticGameData().With(content => content with { ArcDamageModels = [ArcDamageCalculatorTests.Wasp] }).Build().ArcDamage;
        Assert.Empty(new ArcFlameSets([], damage).ByClass);
    }
}
