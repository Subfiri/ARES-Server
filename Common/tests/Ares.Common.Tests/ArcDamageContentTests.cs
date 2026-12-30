using Ares.Common.Game.Content;
using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Tests;

/// <summary>
/// <c>arc-damage.json</c> and the ARC files' damage in a content folder, and the ARC damage tables of the extracted game data, which the real-data
/// tests need (<see cref="RealGameData.DirectoryVariable"/>).
/// </summary>
public sealed class ArcDamageContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-arc-damage-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_rules_load_with_a_profile_for_every_arc()
    {
        Assert.Contains(AresContent.ArcDamageFile, AresContent.FileNames);
        ArcDamageRules rules = ShippedContent.Value.ArcDamage;
        IReadOnlyDictionary<ArcClass, ArcProfile> profiles = ShippedContent.Value.ArcProfiles;
        Assert.Equal(Arcs.All.OrderBy(arc => arc.Name, StringComparer.Ordinal), profiles.Keys.OrderBy(arc => arc.Name, StringComparer.Ordinal));
        Assert.Equal(-0.2, rules.Resistance(ArcResistanceGroup.Fragile, ArcDamageType.Blunt));
        Assert.Equal(1 - ((1 - (0.6 * 0.4)) * 1.6), rules.Resistance(ArcResistanceGroup.Armor, ArcDamageType.Explosive), 1e-12);
        Assert.Equal(new ArcPropagation(0, 0.4), rules.PropagationOf(ArcResistanceGroup.Armor, preferParent: true));
        Assert.Equal(new ArcPropagation(0.5, 1), rules.PropagationOf(ArcResistanceGroup.Fragile, preferParent: true));
        ArcDamageProfile wasp = profiles[Arcs.Wasp].Damage;
        Assert.Equal((5.0, 15.0), (wasp.StuckSelfDestructSeconds, wasp.UpsideDownSelfDestructSeconds));
        Assert.Equal(10, wasp.CollisionDamage[ArcCollisionType.Small]);
    }

    [Fact]
    public void Every_arc_profile_has_positive_self_destruct_timers()
    {
        Assert.All(ShippedContent.Value.ArcProfiles.Values, profile =>
        {
            Assert.True(profile.Damage.StuckSelfDestructSeconds > 0);
            Assert.True(profile.Damage.UpsideDownSelfDestructSeconds > 0);
        });
    }

    [Theory]
    [InlineData("\"physical\": -0.2", "\"physical\": 1.5", "resistances")]
    [InlineData("\"physical\": -0.2", "\"physical\": 1e999", "")]
    [InlineData("\"frame\": 0.5", "\"frame\": -1", "preferParentPropagation")]
    [InlineData("\"ineffectiveShare\": 0.3", "\"ineffectiveShare\": 2", "ineffectiveShare")]
    [InlineData("\"maxFalloff\": 2", "\"maxFalloff\": 0", "maxFalloff")]
    [InlineData("\"largeArcBlastShare\": 0.7", "\"largeArcBlastShare\": 1.1", "largeArcBlastShare")]
    [InlineData("\"meleeFrameShare\": 1", "\"meleeFrameShare\": -1", "meleeFrameShare")]
    public void Rules_out_of_range_are_refused(string original, string replacement, string named) =>
        Refused(AresContent.ArcDamageFile, original, replacement, named);

    [Theory]
    [InlineData("\"small\": 10", "\"small\": -10")]
    [InlineData("\"stuckSelfDestructSeconds\": 5", "\"stuckSelfDestructSeconds\": 0")]
    public void An_arc_s_damage_out_of_range_is_refused(string original, string replacement) =>
        Refused(AresContent.ArcFile(Arcs.Wasp), original, replacement, "wasp");

    [RealDataFact]
    public void The_extracted_wasp_flies_and_the_pop_does_not()
    {
        Assert.True(RealGameData.Data.ArcDamage.ByClass[Arcs.Wasp.Class.Class].CanFly);
        Assert.False(RealGameData.Data.ArcDamage.ByClass[Arcs.Pop.Class.Class].CanFly);
    }

    [RealDataFact]
    public void The_extracted_wasp_model_has_its_parts_health_and_groups()
    {
        ArcDamageModel wasp = RealGameData.Data.ArcDamage.ByClass[Arcs.Wasp.Class.Class];
        Assert.Equal(0, wasp.FramePartId);
        Assert.Equal(
        [
            ("Frame_01", ArcResistanceGroup.Normal, 110.0),
            ("Armor_Side_L_01", ArcResistanceGroup.Normal, 100.0),
            ("Armor_Side_R_01", ArcResistanceGroup.Normal, 100.0),
            ("Core_01", ArcResistanceGroup.Critical, 1300.0),
            ("Head_01", ArcResistanceGroup.Fragile, 1000.0),
            ("Thruster_L_01", ArcResistanceGroup.Fragile, 30.0),
            ("Thruster_L_02", ArcResistanceGroup.Fragile, 30.0),
            ("Thruster_R_01", ArcResistanceGroup.Fragile, 30.0),
            ("Thruster_R_02", ArcResistanceGroup.Fragile, 30.0),
            ("Weapon_LightRifle_L_01", ArcResistanceGroup.Sturdy, 1000.0),
            ("Weapon_LightRifle_R_01", ArcResistanceGroup.Sturdy, 1000.0),
        ], wasp.Parts.Select(part => (part.Bone, part.ResistanceGroup, part.MaxHealth)));
        Assert.All(wasp.Parts.Skip(1), part => Assert.Equal(0, part.ParentPartId));
        Assert.Equal([5, 6, 7, 8], wasp.Parts.Where(part => part.Thruster).Select(part => part.PartId));
        Assert.Equal([9, 10], wasp.Parts.Where(part => part.Indestructible).Select(part => part.PartId));
        Assert.Equal([3], wasp.Parts.Where(part => part.Critical).Select(part => part.PartId));
        Assert.Equal([[0], [5], [7], [6], [8], [9, 10]], wasp.HealthGroups.Select(group => group.PartIds.ToArray()));
        Assert.Equal([-1, 0, 0, 0, 0, 0], wasp.HealthGroups.Select(group => group.ParentGroupId));
        Assert.Equal(
            [(ArcCollisionType.VerySmall, 20.0), (ArcCollisionType.Small, 100.0), (ArcCollisionType.Medium, 300.0), (ArcCollisionType.VeryHeavy, 800.0)],
            wasp.Collisions.Select(collision => (collision.Type, collision.Threshold)));
        Assert.All(wasp.Collisions, collision => Assert.True(collision is { SelfDamage: true, Effect: not null }));
    }

    [RealDataFact]
    public void The_extracted_ferro_damage_matches_the_worked_numbers()
    {
        ShotDamage ferro = FirearmStats.Of(RealGameData.Data.Names.FerroIFirearm, 0, []).Damage;
        Assert.Equal((40.0, 1.5, 1.0, 1.0), (ferro.Damage.Physical, ferro.Damage.AiArmorMultiplier, ferro.Damage.AiArmorPropagation, ferro.Damage.AiWeakSpotMultiplier));
        Assert.Equal(ArcDamageCalculatorTests.FerroI.Damage.Falloff, ferro.Damage.Falloff);

        ArcDamageModel wasp = RealGameData.Data.ArcDamage.ByClass[Arcs.Wasp.Class.Class];
        double[] health = ArcDamageCalculator.FullHealth(wasp);
        ArcDamageOutcome hit = ArcDamageCalculator.Shoot(ShippedContent.Value.ArcDamage, wasp, health, 5, ferro, 300);
        Assert.Equal(57.6, hit.TakenDamage, 1e-5);
        Assert.Equal(110 - 57.6, hit.Changes[1].Health, 1e-5);
        Assert.Equal(GameNames.Items.FerroI, RealGameData.Data.Names.FerroI.TechnicalName);
    }

    private void Refused(string file, string original, string replacement, string named)
    {
        ShippedContent.CopyTo(_directory);
        string path = Path.Combine(_directory, file);
        string text = File.ReadAllText(path);
        Assert.Contains(original, text, StringComparison.Ordinal);
        File.WriteAllText(path, text.Replace(original, replacement, StringComparison.Ordinal));
        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(file, error.Message, StringComparison.Ordinal);
        Assert.Contains(named, error.Message, StringComparison.Ordinal);
    }
}
