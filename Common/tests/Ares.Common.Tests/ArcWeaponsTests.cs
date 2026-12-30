using System.Text.Json;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

/// <summary>
/// The ARC weapon table: its JSON form, the checks against the damage models on made-up data, and the extracted Wasp rifle
/// (<see cref="RealGameData.DirectoryVariable"/>).
/// </summary>
public sealed class ArcWeaponsTests
{
    private static readonly ArcDamageModel s_model = ArcDamageCalculatorTests.Wasp;

    private static readonly ArcWeaponSet s_set = new(s_model.ArcClass,
    [
        new ArcWeapon(0, "Gun", [9, 10], 0.5, true, "/Game/Enemies/CSM_Gun.CSM_Gun_C", 2, 1, true,
            new ArcActivationPattern(ArcActivationPatternKind.Procedural, 1, 0.05, 0.01, 1.5, true, ArcProceduralBurstType.Long),
            new ArcProjectileAbility("/Game/Enemies/GA_Gun.GA_Gun_C", "/Game/Enemies/BP_Bullet.BP_Bullet_C", ["/Game/Enemies/GE_Hit.GE_Hit_C"],
                30000, 3, 0.5, true, 0.8, false, 7, 4, "Muzzle"),
            new ArcAttackDamage(ArcDamageType.Blunt, 4),
            [Muzzle(9, -20), Muzzle(10, 20)]),
    ]);

    private static ArcMortar Mortar { get; } = new(new BlastArea("/Game/Enemies/TT_Blast.TT_Blast_C", 350, [], true), true, ArcMortarDefaults.ShellRadius, ArcMortarDefaults.Angles,
        ArcMortarDefaults.MaxDegrees, ArcMortarDefaults.RaisesForHeight, ArcMortarDefaults.Traces, ArcMortarDefaults.AimsGun, ArcMortarDefaults.UsesLastKnown);

    private static ArcBarrage Barrage { get; } = new(new BlastArea("/Game/Enemies/TT_Blast.TT_Blast_C", 350, [], true), true, 4, 4, 1600, 0.1, 1500, 500, 0.25, 1.75, 0.35, 0.5,
        ArcBarrageDefaults.Players);

    private static ArcLob Lob { get; } = new(ArcLobDefaults.Angles(ArcLobDefaults.MinDegreesIndoors, ArcLobDefaults.MaxDegrees, ArcLobDefaults.AngleCount), 50, ArcLobDefaults.LeadSpeed, 1500, 1500);

    private static ArcScatter Scatter { get; } = new(1, 7, 2000, 8, 500, 4, 20, 10, new ArcGrenade("/Game/Enemies/BP_Grenade.BP_Grenade_C", 2.5, 3, 0.75, new Vector3D(0, 0, 1000), 0.2, 1, 7000, 1300));

    /// <summary>A made-up ARC gun dealing 4 blunt damage per bullet.</summary>
    internal static ArcWeapon Gun => s_set.Weapons[0];

    [Fact]
    public void A_weapon_set_reads_back_from_its_json_and_computes_its_range()
    {
        string json = JsonSerializer.Serialize(s_set, GameDataJsonContext.Default.ArcWeaponSet);

        ArcWeaponSet read = JsonSerializer.Deserialize(json, GameDataJsonContext.Default.ArcWeaponSet)!;

        ArcWeapon weapon = Assert.Single(read.Weapons);
        Assert.Equal([9, 10], weapon.PartIds);
        Assert.Equal(s_set.Weapons[0].Pattern, weapon.Pattern);
        Assert.Equal(["/Game/Enemies/GE_Hit.GE_Hit_C"], weapon.Ability.DamageEffects);
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Blunt, 4), weapon.Damage);
        Assert.Equal(90000, weapon.Ability.Range);
        Assert.Equal(s_set.Weapons[0].Muzzles, weapon.Muzzles);
        Assert.DoesNotContain("\"range\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void A_weapon_stored_without_its_ballistics_uses_the_simple_ones()
    {
        ArcWeaponSet complex = With(Gun with { Ability = Gun.Ability with { UseComplexBallistics = true } });
        string json = JsonSerializer.Serialize(complex, GameDataJsonContext.Default.ArcWeaponSet);
        string without = json.Replace(",\"useComplexBallistics\":true", "", StringComparison.Ordinal);

        Assert.NotEqual(json, without);
        Assert.True(JsonSerializer.Deserialize(json, GameDataJsonContext.Default.ArcWeaponSet)!.Weapons[0].Ability.UseComplexBallistics);
        Assert.False(JsonSerializer.Deserialize(without, GameDataJsonContext.Default.ArcWeaponSet)!.Weapons[0].Ability.UseComplexBallistics);
    }

    [Fact]
    public void Only_a_weapon_that_fires_missiles_stores_what_their_explosion_reaches()
    {
        ArcMissile missile = new(new BlastArea("/Game/Enemies/TT_Blast.TT_Blast_C", 350, [], true));
        string json = JsonSerializer.Serialize(With(Gun with { Missile = missile }), GameDataJsonContext.Default.ArcWeaponSet);

        ArcMissile read = JsonSerializer.Deserialize(json, GameDataJsonContext.Default.ArcWeaponSet)!.Weapons[0].Missile!;

        Assert.Equal((350.0, true), (read.Area.Radius, read.Area.Occluded));
        Assert.DoesNotContain("missile", JsonSerializer.Serialize(s_set, GameDataJsonContext.Default.ArcWeaponSet), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Only_a_mortar_stores_how_it_aims_its_shells()
    {
        string json = JsonSerializer.Serialize(With(Gun with { Mortar = Mortar with { Scatter = Scatter } }), GameDataJsonContext.Default.ArcWeaponSet);

        ArcWeapon read = JsonSerializer.Deserialize(json, GameDataJsonContext.Default.ArcWeaponSet)!.Weapons[0];

        Assert.Equal((true, 350.0, 5.0, 85.0, 3), (read.Mortar!.HurtsOwner, read.Mortar.Area.Radius, read.Mortar.ShellRadius, read.Mortar.MaxDegrees, read.Mortar.Traces));
        Assert.Equal(ArcMortarDefaults.Angles, read.Mortar.Angles);
        Assert.Equal(Scatter, read.Mortar.Scatter);
        Assert.Equal((true, true, false), (read.Mortar.RaisesForHeight, read.Mortar.AimsGun, read.Mortar.UsesLastKnown));
        Assert.Equal((true, false), (read.FiresMissiles, Gun.FiresMissiles));
        Assert.DoesNotContain("firesMissiles", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("mortar", JsonSerializer.Serialize(s_set, GameDataJsonContext.Default.ArcWeaponSet), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_barrage_comes_from_other_parts_than_those_that_find_its_places()
    {
        ArcWeaponSet set = With(Gun with { PartIds = [3], Barrage = Barrage });
        string json = JsonSerializer.Serialize(set, GameDataJsonContext.Default.ArcWeaponSet);

        ArcWeapon read = Build(JsonSerializer.Deserialize(json, GameDataJsonContext.Default.ArcWeaponSet)!).ArcWeapons.All[0].Weapons[0];

        Assert.Equal([3], read.PartIds);
        Assert.Equal([9, 10], read.Muzzles.Select(muzzle => muzzle.PartId));
        Assert.Equal((4, 1.75, Barrage.Players), (read.Barrage!.Rows, read.Barrage.WarningSeconds, read.Barrage.Players));
        Assert.True(read.FiresMissiles);
        Assert.DoesNotContain("barrage", JsonSerializer.Serialize(s_set, GameDataJsonContext.Default.ArcWeaponSet), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Weapons_load_by_class_next_to_their_damage_model()
    {
        GameDataSet data = Build(s_set);

        Assert.Same(data.ArcWeapons.All[0], data.ArcWeapons.ByClass[s_model.ArcClass]);
        Assert.Equal(0.05, data.ArcWeapons.ByClass[s_model.ArcClass].Weapons[0].Pattern.TimeBetweenActivations);
    }

    [Theory]
    [InlineData("class")]
    [InlineData("part")]
    [InlineData("muzzle")]
    [InlineData("id")]
    [InlineData("intactness")]
    [InlineData("pattern")]
    [InlineData("speed")]
    [InlineData("nearer")]
    [InlineData("missile")]
    [InlineData("mortar area")]
    [InlineData("mortar angles")]
    [InlineData("mortar steepest")]
    [InlineData("mortar traces")]
    [InlineData("scatter count")]
    [InlineData("scatter angles")]
    [InlineData("scatter grenade")]
    [InlineData("lob angles")]
    [InlineData("lob lead")]
    [InlineData("crowd")]
    [InlineData("homing sockets")]
    [InlineData("homing part")]
    [InlineData("homing tilt")]
    [InlineData("homing speed")]
    [InlineData("barrage muzzle")]
    [InlineData("barrage rows")]
    [InlineData("barrage players")]
    [InlineData("damage")]
    public void Weapons_that_do_not_fit_their_model_or_hold_values_out_of_range_are_refused(string fault)
    {
        ArcWeapon weapon = s_set.Weapons[0];
        ArcWeaponSet set = fault switch
        {
            "class" => s_set with { ArcClass = "/Game/Enemies/C_Other.C_Other_C" },
            "part" => With(weapon with { PartIds = [9, 11], Muzzles = [Muzzle(9, -20), Muzzle(11, 20)] }),
            "muzzle" => With(weapon with { Muzzles = [Muzzle(10, 20), Muzzle(9, -20)] }),
            "id" => s_set with { Weapons = [weapon, weapon] },
            "intactness" => With(weapon with { RequiredIntactness = 1.5 }),
            "pattern" => With(weapon with { Pattern = weapon.Pattern with { TimeBetweenActivations = 0 } }),
            "speed" => With(weapon with { Ability = weapon.Ability with { MuzzleSpeed = double.NaN } }),
            "nearer" => With(weapon with { Nearer = [new ArcRangeMode(2000, 1, 1, weapon.Pattern), new ArcRangeMode(1200, 1, 1, weapon.Pattern)] }),
            "missile" => With(weapon with { Missile = new ArcMissile(new BlastArea("/Game/Enemies/TT_Blast.TT_Blast_C", 0, [], true)) }),
            "mortar area" => With(weapon with { Mortar = Mortar with { Area = Mortar.Area with { Radius = 0 } } }),
            "mortar angles" => With(weapon with { Mortar = Mortar with { Angles = [] } }),
            "mortar steepest" => With(weapon with { Mortar = Mortar with { MaxDegrees = 90 } }),
            "scatter count" => With(weapon with { Mortar = Mortar with { Scatter = Scatter with { Count = 0 } } }),
            "scatter angles" => With(weapon with { Mortar = Mortar with { Scatter = Scatter with { MinDegrees = 21 } } }),
            "scatter grenade" => With(weapon with { Mortar = Mortar with { Scatter = Scatter with { Grenade = Scatter.Grenade with { MinKeptSpeed = 2 } } } }),
            "lob angles" => With(weapon with { Mortar = Mortar with { Lob = Lob with { IndoorAngles = [90] } } }),
            "lob lead" => With(weapon with { Mortar = Mortar with { Lob = Lob with { LeadSpeed = 0 } } }),
            "crowd" => With(weapon with { Crowded = new ArcCrowdMode(1, 1, 1, weapon.Pattern) }),
            "homing sockets" => With(weapon with { Missile = Missile(Homing with { Muzzles = [] }) }),
            "homing part" => With(weapon with { Missile = Missile(Homing with { Muzzles = [Muzzle(11, 20)] }) }),
            "homing tilt" => With(weapon with { Missile = Missile(Homing with { TiltDegrees = 90 }) }),
            "homing speed" => With(weapon with { Missile = Missile(Homing with { LockSpeed = double.NaN }) }),
            "mortar traces" => With(weapon with { Mortar = Mortar with { Traces = -1 } }),
            "barrage muzzle" => With(weapon with { Barrage = Barrage, Muzzles = [Muzzle(11, 20)] }),
            "barrage rows" => With(weapon with { Barrage = Barrage with { Rows = 0 } }),
            "barrage players" => With(weapon with { Barrage = Barrage with { Players = Barrage.Players with { MinDownDegrees = 90 } } }),
            _ => With(weapon with { Damage = new ArcAttackDamage(ArcDamageType.Blunt, -1) }),
        };

        GameDataException error = Assert.Throws<GameDataException>(() => Build(set));

        Assert.Contains("ARC weapon", error.Message, StringComparison.Ordinal);
    }

    [RealDataFact]
    public void The_extracted_wasp_rifle_has_its_cooked_settings()
    {
        (int capabilityId, string name, IReadOnlyList<int> partIds, double requiredIntactness, bool requireTargetToStart, _, double windUpSeconds,
            double windDownSeconds, bool lockBeforeActivation, ArcActivationPattern pattern, ArcProjectileAbility ability, ArcAttackDamage damage,
            IReadOnlyList<ArcMuzzle> muzzles) =
            Assert.Single(RealGameData.Data.ArcWeapons.ByClass[Arcs.Wasp.Class.Class].Weapons);
        ArcDamageModel wasp = RealGameData.Data.ArcDamage.ByClass[Arcs.Wasp.Class.Class];

        Assert.Equal((0, "Rifle", 0.5, true), (capabilityId, name, requiredIntactness, requireTargetToStart));
        Assert.Equal(["Weapon_LightRifle_L_01", "Weapon_LightRifle_R_01"], partIds.Select(part => wasp.Parts[part].Bone));
        Assert.Equal((3.0, 3.0, true), (windUpSeconds, windDownSeconds, lockBeforeActivation));
        Assert.Equal(new ArcActivationPattern(ArcActivationPatternKind.Procedural, 1, 0.06, 0, 2, false, ArcProceduralBurstType.Mixed), pattern with
        {
            TimeBetweenActivations = Math.Round(pattern.TimeBetweenActivations, 6),
        });
        Assert.EndsWith(".BP_Projectile_DroneBullets_C", ability.ProjectileClass, StringComparison.Ordinal);
        Assert.Equal((40000.0, 80000.0, 1.0), (ability.MuzzleSpeed, ability.Range, ability.GravityScale));
        Assert.Equal((true, true, 10.0), (ability.PredictTargetMovement, ability.OnlyPredictMovementWithSight, ability.MaxMuzzleDeviationDegrees));
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Blunt, 2.5), damage);
        Assert.Equal([9, 10], muzzles.Select(muzzle => muzzle.PartId));
        Assert.All(muzzles, muzzle => Assert.True(muzzle.Transform.Translation.X > 0, "a muzzle is in front of the frame"));
        Assert.Equal(-muzzles[0].Transform.Translation.Y, muzzles[1].Transform.Translation.Y, 1e-3);
    }

    [RealDataFact]
    public void The_extracted_skulker_gun_fires_slower_at_farther_targets()
    {
        ArcWeapon gun = Assert.Single(RealGameData.Data.ArcWeapons.ByClass[Arcs.Skulker.Class.Class].Weapons);
        ArcDamageModel skulker = RealGameData.Data.ArcDamage.ByClass[Arcs.Skulker.Class.Class];
        Assert.Equal((SkulkerGun.CapabilityId, SkulkerGun.StateMachineClass), (gun.CapabilityId, gun.StateMachineClass));
        Assert.Equal((SkulkerArc.GunPartId, "Barrel_01"), (Assert.Single(gun.PartIds), skulker.Parts[SkulkerArc.GunPartId].Bone));
        Assert.Equal([(1200.0, 0.32, 2.4), (2000.0, 0.48, 2.95)], gun.Nearer!.Select(mode => (mode.Within, mode.Pattern.TimeBetweenActivations, mode.Pattern.DesiredPatternDuration)));
        Assert.Equal((0.64, 3.45, ArcProceduralBurstType.Short), (gun.Pattern.TimeBetweenActivations, gun.Pattern.DesiredPatternDuration, gun.Pattern.BurstType));
        Assert.Equal((0.7, 0.4), (gun.WindUpSeconds, gun.WindDownSeconds));
        Assert.All(gun.Nearer!, mode => Assert.Equal((0.7, 0.4), (mode.WindUpSeconds, mode.WindDownSeconds)));
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Blunt, 12), gun.Damage);
        Assert.Equal("Arm_01", skulker.Parts[SkulkerArc.ArmPartId].Bone);
        Assert.Matches("^Frame", skulker.Parts[SkulkerArc.FramePartId].Bone);
        Assert.All(Arcs.Skulker.Pieces.Where(piece => piece.Body is null), piece => Assert.Matches("^(Hatch|BodyArmor|LegLower|LegArmor|Thruster)_", skulker.Parts[piece.PartId].Bone));
    }

    [Fact]
    public void Missiles_that_find_their_target_are_taken()
    {
        _ = Build(With(s_set.Weapons[0] with { Missile = Missile(Homing) }));
    }

    [Fact]
    public void Empty_weapon_set_round_trips_through_json_without_weapons()
    {
        ArcWeaponSet empty = s_set with { Weapons = [] };
        string json = JsonSerializer.Serialize(empty, GameDataJsonContext.Default.ArcWeaponSet);
        ArcWeaponSet read = JsonSerializer.Deserialize(json, GameDataJsonContext.Default.ArcWeaponSet)!;

        Assert.Equal(empty.ArcClass, read.ArcClass);
        Assert.Empty(read.Weapons);
    }

    [RealDataFact]
    public void The_extracted_matriarch_fires_homing_missiles()
    {
        ArcWeapon? weapon = RealGameData.Data.ArcWeapons.ByClass.GetValueOrDefault(Arcs.Matriarch.Class.Class) is { Weapons: [{ } first, ..] } ? first : null;
        Assert.SkipWhen(weapon is null, "The game data was extracted before it had the Matriarch's missiles");
        Assert.Equal((MatriarchMissiles.CapabilityId, MatriarchMissiles.StateMachineClass), (weapon.CapabilityId, weapon.StateMachineClass));
        Assert.Equal((2.0, 5.0, 3, 0.75), (weapon.WindUpSeconds, weapon.WindDownSeconds, weapon.Pattern.NumberOfActivations, weapon.Pattern.TimeBetweenActivations));
        Assert.Equal((4, 3.0, 5.0, 6, 0.75), (weapon.Crowded!.Targets, weapon.Crowded.WindUpSeconds, weapon.Crowded.WindDownSeconds, weapon.Crowded.Pattern.NumberOfActivations,
            weapon.Crowded.Pattern.TimeBetweenActivations));
        Assert.Equal((12000.0, 2.0, 150.0), (weapon.Ability.MuzzleSpeed, weapon.Ability.GravityScale, weapon.Ability.SpawnLocationOutOffset));
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Explosive, 50), weapon.Damage);
        Assert.Equal((350.0, true), (weapon.Missile!.Area.Radius, weapon.Missile.Area.Occluded));
        ArcHoming homing = weapon.Missile.Homing!;
        Assert.Equal(["Head_Dispenser_1", "Head_Dispenser_2", "Head_Dispenser_3", "Head_Dispenser_4", "Weapon_Launcher_Socket"], homing.Muzzles.Select(muzzle => muzzle.Socket));
        Assert.Equal((25.0, 5.0, true, 15000.0, 500.0), (homing.TiltDegrees, homing.SpreadDegrees, homing.NeedsOpenSky, homing.Acceleration, homing.ReachedDistance));
        Assert.Equal((0.2, 10000.0, 8000.0, 1.0), (homing.LockSeconds, homing.LockSpeed, homing.LockAcceleration, homing.FinalSeconds));
    }

    [RealDataFact]
    public void The_extracted_queen_lobs_grenades_from_the_launcher_on_its_head()
    {
        ArcWeapon? rain = RealGameData.Data.ArcWeapons.ByClass.GetValueOrDefault(Arcs.Queen.Class.Class) is { Weapons: [{ } first, ..] } ? first : null;
        Assert.SkipWhen(rain is null, "The game data was extracted before it had what the Queen fires");
        ArcDamageModel queen = RealGameData.Data.ArcDamage.ByClass[Arcs.Queen.Class.Class];
        Assert.Equal((QueenGrenades.CapabilityId, QueenGrenades.StateMachineClass, "Weapon_Launcher_01"),
            (rain.CapabilityId, rain.StateMachineClass, queen.Parts[Assert.Single(rain.PartIds)].Bone));
        Assert.Equal((2.0, 10.0, 3, 0.5), (rain.WindUpSeconds, rain.WindDownSeconds, rain.Pattern.NumberOfActivations, rain.Pattern.TimeBetweenActivations));
        Assert.Equal((4, 2.0, 10.0, 6, 0.5), (rain.Crowded!.Targets, rain.Crowded.WindUpSeconds, rain.Crowded.WindDownSeconds, rain.Crowded.Pattern.NumberOfActivations,
            rain.Crowded.Pattern.TimeBetweenActivations));
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Explosive, 100), rain.Damage);
        Assert.Equal((30000.0, 2.0, 150.0), (rain.Ability.MuzzleSpeed, rain.Ability.GravityScale, rain.Ability.SpawnLocationOutOffset));
        ArcMortar mortar = rain.Mortar!;
        Assert.Equal((400.0, true, 50.0, 80.0), (mortar.Area.Radius, mortar.HurtsOwner, mortar.ShellRadius, mortar.MaxDegrees));
        Assert.Equal([60, 70, 80], mortar.Angles);
        Assert.Equal([30, 55, 80], mortar.Lob!.IndoorAngles);
        Assert.Equal((50.0, 1500.0, 1500.0), (mortar.Lob.FlightBias, mortar.Lob.DispersionPerShot, mortar.Lob.MinDistance));
    }

    private static ArcHoming Homing { get; } = new([Muzzle(9, -20)], 25, 5, true, 15000, 500, 0.2, 10000, 8000, 1200, 1200, 1);

    private static ArcMissile Missile(ArcHoming homing) => new(new BlastArea("/Game/Enemies/TT_Blast.TT_Blast_C", 350, [], true)) { Homing = homing };

    private static ArcWeaponSet With(ArcWeapon weapon) => s_set with { Weapons = [weapon] };

    private static ArcMuzzle Muzzle(int part, double y) => new(part, "Muzzle_" + part, new Transform(Quaternion.Identity, new Vector3D(50, y, -35), Vector3D.One));

    private static GameDataSet Build(ArcWeaponSet set) =>
        new SyntheticGameData().With(content => content with { ArcDamageModels = [s_model], ArcWeapons = [set] }).Build();
}
