using Ares.Common.GameData;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Registry;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Tests;

/// <summary>
/// The explosion of an ARC whose parts are a root, a frame and a hull: a turret state machine winds it up, its ability has
/// a timer, and the explode service of its parent class names the damage effect, the sphere and the part it breaks. The
/// same ARC can ram instead: a state machine that is no turret winds it up, and its damage goes by its speed. Or it throws
/// shrapnel, whose damage is its part's. Or it lobs a shell, which explodes by a component of its own Blueprint. Or it lets out
/// a shockwave, stomps or jumps, whose ability holds all of it.
/// </summary>
public sealed class ArcExplosionReaderTests
{
    /// <summary>How the damage component of a shell names the effect it applies.</summary>
    public enum ShellEffect
    {
        /// <summary>One in its set, and none in place of the script's own.</summary>
        Own,

        /// <summary>The same one in its set and in place of the script's own.</summary>
        Repeated,

        /// <summary>One in its set, beside the script's own.</summary>
        BesideDefault,

        /// <summary>One in its set and another in place of the script's own.</summary>
        Two,

        /// <summary>One in its set that does not count, because the ability that fires it gives it one.</summary>
        FromAbility,

        /// <summary>One in its set, and 70 explosive damage of the shell's own.</summary>
        Armed,

        /// <summary>One in its set, and 70 fire damage of the shell's own.</summary>
        ArmedWithFire,

        /// <summary>One in its set, and an effect that multiplies the damage the shell has itself.</summary>
        Multiplied,
    }

    private const string Script = "/Script/Angelscript.";
    private const string MachineScript = Script + "CapabilityStateMachine";
    private const string AbilityScript = Script + "ExplodeAbility";
    private const string ServiceScript = Script + "PioneerConstructableExplodeService";
    private const string SphereScript = Script + "PioneerSphereTargetType";
    private const string ArcScript = Script + "NuConstructable";
    private const string RamScript = Script + "MoveToAbilityAsRam";
    private const string ShrapnelScript = Script + "PioneerShrapnelBlastProjectileAbility";
    private const string MortarScript = Script + "MortarProjectileAbility";
    private const string DamageScript = Script + "DamageWorldItemComponent";
    private const string ShellScript = Script + "WorldItem";
    private const string ScatterShellScript = Script + "TarragonScatterWorldItem";
    private const string ScatterScript = Script + "ScatterWorldItemComponent";
    private const string GrenadeScript = Script + "TarragonBouncingGrenadeWorldItem";
    private const string ShockwaveScript = Script + "ShockwaveAbility";
    private const string StompScript = Script + "GaitStompAbility";
    private const string JumpScript = Script + "MultiStagedRocketJumpAbility";
    private const string EffectScript = GameplayEffectSchemas.GameplayEffectClass;
    private const string SpeedScript = Script + "PioneerVelocityDamageModMagnitudeCalculation";
    private const string CurveScript = "/Script/Engine.CurveFloat";
    private const string CalculationScript = Script + "PioneerDamageCalculation";
    private const string GeneratedClass = "/Script/SMSystem.SMBlueprintGeneratedClass";
    private const string GraphStruct = "/Script/SMSystem.SMStateMachine";
    private const string TrackingStruct = Script + "TurretDelayedTrackingConfig";
    private const string FrameTag = "Part.Decorator.ID.Frame";
    private const string None = "None";
    private const string DoubleProperty = "DoubleProperty";
    private const string BoolProperty = "BoolProperty";
    private const string StructProperty = "StructProperty";

    private const string Arc = "/Game/Arc";
    private const string ArcBase = "/Game/ArcBase";
    private const string Ability = "/Game/GA_Explode";
    private const string Ram = "/Game/GA_Ram";
    private const string Shrapnel = "/Game/GA_Shrapnel";
    private const string Mortar = "/Game/GA_Mortar";
    private const string Shell = "/Game/BP_Shell";
    private const string Grenade = "/Game/BP_Grenade";
    private const string Shockwave = "/Game/GA_Shockwave";
    private const string Stomp = "/Game/GA_Stomp";
    private const string Jump = "/Game/GA_Jump";
    private const string Effect = "/Game/GE_Blast";
    private const string Arming = "/Game/GE_Arming";
    private const string Sphere = "/Game/GETT_Blast";
    private const string Curve = "/Game/Curve_Blast";
    private const string Turret = "/Game/SM_Turret";
    private const string Graph = "/Game/CSM_Explode";

    // Chain indices: a graph node's template name and root flag, and an effect's executions.
    private const int TemplateNameMember = 8;
    private const int RootMember = 12;
    private const int ExecutionsMember = 7;

    private static readonly string[] s_turretMembers = [TurretStateMachineReader.WindUpTime, TurretStateMachineReader.WindDownTime, TurretStateMachineReader.LockBeforeActivation];
    private static readonly string[] s_preparedMembers =
    [
        TurretStateMachineReader.PreparingTime, TurretStateMachineReader.CoolingDownTime, TurretStateMachineReader.ReadyTime, TurretStateMachineReader.ReadyTrackingMode,
    ];
    private static readonly string[] s_plainMembers = [TurretStateMachineReader.WindUpTime, TurretStateMachineReader.WindDownTime, TurretStateMachineReader.ReadyTime];

    [Fact]
    public void An_explosion_takes_its_values_from_the_state_machine_the_ability_and_the_explode_service()
    {
        ArcExplosion explosion = Read();

        Assert.Equal((0, "Explode", 0.5, 0.25), (explosion.CapabilityId, explosion.Name, explosion.WindUpSeconds, explosion.TimerSeconds));
        Assert.Equal([1], explosion.PartIds);
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Explosive, 60), Assert.Single(explosion.Damage));
        Assert.Equal($"{Effect}.GE_Blast_C", explosion.DamageEffect);
        Assert.Equal((300.0, true), (explosion.Area.Radius, explosion.Area.Occluded));
        Assert.Null(explosion.Area.Source);
        Assert.Equal(0, explosion.ReadySeconds);
        Assert.Equal([1], explosion.DestroyedPartIds);
        Assert.Equal(
            [new FloatCurveKey(0, 1, CurveInterpolation.Linear, 0, 0), new FloatCurveKey(0.8f, 1, CurveInterpolation.Cubic, 0.5f, 0.5f), new FloatCurveKey(1, 0.8f, CurveInterpolation.Cubic, -2, -2)],
            explosion.Area.Falloff);
    }

    [Theory]
    [InlineData("PhysicalDamage", ArcDamageType.Blunt)]
    [InlineData("FireDamage", ArcDamageType.Thermal)]
    [InlineData("ElectricDamage", ArcDamageType.Shock)]
    public void The_captured_attribute_gives_the_damage_type(string attribute, ArcDamageType type) =>
        Assert.Equal(new ArcAttackDamage(type, 60), Assert.Single(Read(attribute: attribute).Damage));

    [Fact]
    public void An_effect_that_changes_another_attribute_or_multiplies_is_not_supported()
    {
        Assert.Contains("no known damage", Assert.Throws<UnsupportedCapabilityException>(() => Read(attribute: "Health")).Message, StringComparison.Ordinal);
        Assert.Contains("fixed amount", Assert.Throws<UnsupportedCapabilityException>(() => Read(operation: GameplayModifierOperation.MultiplyAdditive)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_sphere_that_spares_a_team_is_not_supported() =>
        Assert.Contains("team", Assert.Throws<UnsupportedCapabilityException>(() => Read(checksTeam: true)).Message, StringComparison.Ordinal);

    [Fact]
    public void A_state_machine_that_is_no_turret_can_wait_before_it_activates()
    {
        ArcExplosion explosion = Read(plain: true);
        Assert.Equal((0.5, 0.75), (explosion.WindUpSeconds, explosion.ReadySeconds));
    }

    [Fact]
    public void A_blast_can_start_from_a_ball() =>
        Assert.Equal(new BlastSource(100, 1, 1, 1) { Lines = new BlastLines(0.5, 0.4, 0.1) }, Read(fromBall: true).Area.Source);

    [Fact]
    public void A_ram_takes_its_values_from_the_state_machine_and_the_ability()
    {
        ArcRam ram = ReadRam();

        Assert.Equal((0, "Ram", 0.5, 0.75), (ram.CapabilityId, ram.Name, ram.WindUpSeconds, ram.ReadySeconds));
        Assert.Equal([1], ram.PartIds);
        Assert.Equal((2000.0, 5.0, 1000.0, 45.0), (ram.Overshoot, ram.MaxSeconds, ram.TrackingSpeed, ram.MaxTurnDegrees));
        Assert.Equal((false, 100.0, 0.035, ForceMagnitude.Medium, 420.0), (ram.Hits, ram.Reach, ram.LookAheadSeconds, ram.Force, ram.MinSpeed));
        Assert.Equal($"{Effect}.GE_Blast_C", ram.DamageEffect);
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Blunt, 60), Assert.Single(ram.Damage));
        Assert.False(ram.DamageBySpeed);
    }

    [Fact]
    public void The_damage_of_a_ram_can_go_by_its_speed()
    {
        ArcRam ram = ReadRam(bySpeed: true);
        Assert.Equal((new ArcAttackDamage(ArcDamageType.Blunt, 40), true), (Assert.Single(ram.Damage), ram.DamageBySpeed));
    }

    [Fact]
    public void An_explosion_whose_damage_goes_by_speed_is_not_supported() =>
        Assert.Contains("speed", Assert.Throws<UnsupportedCapabilityException>(() => Read(bySpeed: true)).Message, StringComparison.Ordinal);

    [Fact]
    public void A_ram_that_starts_in_a_turret_is_not_supported() =>
        Assert.Contains("turret", Assert.Throws<UnsupportedCapabilityException>(() => ReadRam(plain: false, turretPattern: true)).Message, StringComparison.Ordinal);

    [Fact]
    public void A_shrapnel_blast_takes_its_values_from_the_state_machine_and_the_ability_and_its_damage_from_its_part()
    {
        ArcShrapnel blast = ReadShrapnel(ArcDamageType.Blunt);

        Assert.Equal((3, "Shrapnel", 0.5, 0.75), (blast.Weapon.CapabilityId, blast.Weapon.Name, blast.Weapon.WindUpSeconds, blast.ReadySeconds));
        ArcActivationPattern waves = blast.Weapon.Pattern;
        Assert.Equal((ArcActivationPatternKind.Burst, 4, 0.2), (waves.Kind, waves.NumberOfActivations, waves.TimeBetweenActivations));
        Assert.Equal((8, 1000.0, 1500.0, 1.5, 26.0, 3, 20.0),
            (blast.FragmentsPerWave, blast.MinRange, blast.MaxRange, blast.TravelFactor, blast.DegreesPerFragment, blast.AimedPerTarget, blast.TargetShrinkage));
        Assert.Equal((15000.0, 2250.0), (blast.Weapon.Ability.MuzzleSpeed, blast.Weapon.Ability.Range));
        Assert.Equal((300.0, true, true), (blast.Shockwave.Radius, blast.Shockwave.Occluded, blast.Shockwave.ByExposure));
        Assert.Equal($"{Effect}.GE_Blast_C", blast.ShockwaveEffect);
        Assert.Equal((300.0, ForceMagnitude.Medium), (blast.Push!.Radius, blast.Push.At(300)));
        Assert.Equal((new ArcAttackDamage(ArcDamageType.Blunt, 25), new ArcAttackDamage(ArcDamageType.Blunt, 25)), (blast.Weapon.Damage, blast.ShockwaveDamage));
    }

    [Fact]
    public void The_shockwave_of_a_blast_can_multiply_the_damage_of_its_part()
    {
        ArcShrapnel blast = ReadShrapnel(ArcDamageType.Explosive);
        Assert.Equal((25.0, 1500.0), (blast.Weapon.Damage.Amount, blast.ShockwaveDamage.Amount));
    }

    [Fact]
    public void A_shockwave_that_deals_damage_of_its_own_is_not_supported() =>
        Assert.Contains("multiply", Assert.Throws<UnsupportedCapabilityException>(() => ReadShrapnel(ArcDamageType.Blunt, GameplayModifierOperation.Override)).Message,
            StringComparison.Ordinal);

    [Fact]
    public void A_mortar_takes_its_aim_from_its_ability_and_its_blast_from_the_damage_component_of_its_shell()
    {
        ArcWeapon weapon = ReadMortar();

        Assert.Equal((4, "Mortar", 0.5, 0.0), (weapon.CapabilityId, weapon.Name, weapon.WindUpSeconds, weapon.WindDownSeconds));
        Assert.Equal((6000.0, ArcMortarDefaults.GravityScale, 50.0, 20.0), (weapon.Ability.MuzzleSpeed, weapon.Ability.GravityScale, weapon.Ability.SpawnLocationOutOffset,
            weapon.Ability.MaxMuzzleDeviationDegrees));
        Assert.Equal(($"{Shell}.BP_Shell_C", $"{Effect}.GE_Blast_C"), (weapon.Ability.ProjectileClass, Assert.Single(weapon.Ability.DamageEffects)));
        ArcMortar mortar = weapon.Mortar!;
        Assert.Null(weapon.Missile);
        Assert.Equal([35, 10], mortar.Angles);
        Assert.Equal((75.0, ArcMortarDefaults.ShellRadius, 5, false, true, true),
            (mortar.MaxDegrees, mortar.ShellRadius, mortar.Traces, mortar.AimsGun, mortar.UsesLastKnown, mortar.HurtsOwner));
        Assert.Equal((300.0, 3), (mortar.Area.Radius, mortar.Area.Falloff.Count));

        // The effect multiplies the part's damage by sixty.
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Explosive, 1500), weapon.Damage);
    }

    [Theory]
    [InlineData(ShellEffect.Repeated)]
    [InlineData(ShellEffect.FromAbility)]
    public void A_shell_hits_once_with_the_effect_it_names_or_the_one_its_ability_gives_it(ShellEffect effect)
    {
        ArcWeapon weapon = ReadMortar(effect: effect);

        Assert.Equal(($"{Effect}.GE_Blast_C", new ArcAttackDamage(ArcDamageType.Explosive, 1500)), (Assert.Single(weapon.Ability.DamageEffects), weapon.Damage));
    }

    [Theory]
    [InlineData(ShellEffect.BesideDefault, false, "script's own")]
    [InlineData(ShellEffect.Two, false, "2 effects")]
    [InlineData(ShellEffect.FromAbility, true, "came from a shell")]
    public void A_shell_that_hits_more_than_once_or_a_grenade_that_leaves_its_effect_to_others_is_not_supported(ShellEffect effect, bool scatters, string reason) =>
        Assert.Contains(reason, Assert.Throws<UnsupportedCapabilityException>(() => ReadMortar(scatters: scatters, effect: effect)).Message, StringComparison.Ordinal);

    [Fact]
    public void A_shell_that_is_to_scatter_but_does_not_say_how_is_not_supported() =>
        Assert.Contains("way of its own", Assert.Throws<UnsupportedCapabilityException>(() => ReadMortar(shellScript: ScatterShellScript)).Message, StringComparison.Ordinal);

    [Fact]
    public void A_shell_that_scatters_takes_its_blast_from_its_grenades_and_its_turret_may_prepare_and_cool_down()
    {
        ArcWeapon weapon = ReadMortar(scatters: true);

        Assert.Equal((1.5, 6.0, false, 1), (weapon.WindUpSeconds, weapon.WindDownSeconds, weapon.LockBeforeActivation, weapon.Pattern.NumberOfActivations));
        Assert.Equal([$"{Shell}.BP_Shell_C", $"{Grenade}.BP_Grenade_C"], weapon.ProjectileClasses);
        Assert.Equal((300.0, true), (weapon.Mortar!.Area.Radius, weapon.Mortar.HurtsOwner));
        Assert.Equal($"{Effect}.GE_Blast_C", Assert.Single(weapon.Ability.DamageEffects));
        ArcScatter scatter = weapon.Mortar.Scatter!;
        Assert.Equal((ArcScatterDefaults.MinSeconds, ArcScatterDefaults.MaxSeconds, ArcScatterDefaults.Distance), (scatter.MinSeconds, scatter.MaxSeconds, scatter.Distance));
        Assert.Equal((8, ArcScatterDefaults.MinSpeed, 5.0, 20.0, 10.0), (scatter.Count, scatter.MinSpeed, scatter.MinDegrees, scatter.MaxDegrees, scatter.StartOffset));
        Assert.Equal(new ArcGrenade($"{Grenade}.BP_Grenade_C", 2.5, 4, 0.75, new Vector3D(0, 0, 1000), 0.2, 1, ArcScatterDefaults.RepelForce, ArcScatterDefaults.RepelDistance), scatter.Grenade);
    }

    [Theory]
    [InlineData(ShellEffect.Armed, 0, ArcDamageType.Explosive, 70)]
    [InlineData(ShellEffect.Armed, 25, ArcDamageType.Explosive, 1570)]
    [InlineData(ShellEffect.ArmedWithFire, 0, ArcDamageType.Thermal, 70)]
    public void The_damage_a_grenade_has_itself_is_added_to_what_its_effect_makes_of_the_parts(ShellEffect effect, double part, ArcDamageType type, double amount) =>
        Assert.Equal(new ArcAttackDamage(type, amount), ReadMortar(scatters: true, effect: effect, part: part).Damage);

    [Theory]
    [InlineData(ShellEffect.Own, 0, "no damage")]
    [InlineData(ShellEffect.ArmedWithFire, 25, "two types")]
    [InlineData(ShellEffect.Multiplied, 25, "fixed amount")]
    public void A_shell_without_any_damage_or_with_more_than_one_amount_is_not_supported(ShellEffect effect, double part, string reason) =>
        Assert.Contains(reason, Assert.Throws<UnsupportedCapabilityException>(() => ReadMortar(effect: effect, part: part)).Message, StringComparison.Ordinal);

    [Fact]
    public void A_shell_that_scatters_all_over_is_not_supported() =>
        Assert.Contains("ring", Assert.Throws<UnsupportedCapabilityException>(() => ReadMortar(scatters: true, pattern: 0)).Message, StringComparison.Ordinal);

    [Fact]
    public void A_mortar_that_neither_turns_its_gun_nor_fires_at_any_pitch_is_not_supported() =>
        Assert.Contains("pitch", Assert.Throws<UnsupportedCapabilityException>(() => ReadMortar(freeInPitch: false)).Message, StringComparison.Ordinal);

    private static ArcWeapon ReadMortar(bool freeInPitch = true, bool scatters = false, byte pattern = 1, ShellEffect effect = ShellEffect.Own, string shellScript = ShellScript,
        double part = 25)
    {
        (ItemSources sources, Dictionary<string, CookedPackage> packages) = Sources("ExplosiveDamage", GameplayModifierOperation.MultiplyAdditive, false, false, false, false,
            freeInPitch, scatters ? pattern : null, effect, shellScript);
        ArcCapability capability = new($"{Arc}.Arc_C", 4, "Mortar", [1], 1, 1, true, Class(packages[Graph]), Class(packages[Mortar]), "UMortarProjectileAbility");
        MortarReader reader = new(sources);
        Assert.True(reader.Reads(capability));
        return reader.Weapon(capability, new ArcAttackDamage(ArcDamageType.Explosive, part), _ => []);
    }

    [Fact]
    public void A_shockwave_takes_its_values_from_the_state_machine_and_the_ability()
    {
        (ItemSources sources, Dictionary<string, CookedPackage> packages) = Sources("ExplosiveDamage", GameplayModifierOperation.Override, false, false, true, false);
        ArcCapability capability = new($"{Arc}.Arc_C", 2, "Self Destruct", [1], 1, 1, true, Class(packages[Graph]), Class(packages[Shockwave]), "UShockwaveAbility");
        ArcExplosion wave = new ArcExplosionReader(sources).Explosion(capability, Model());

        Assert.Equal((2, 0.5, 0.75, 0.0), (wave.CapabilityId, wave.WindUpSeconds, wave.ReadySeconds, wave.TimerSeconds));
        Assert.Equal((2500.0, true, 150.0), (wave.Area.Radius, wave.Area.Occluded, wave.RaisedBy));
        Assert.All(wave.Area.Falloff, key => Assert.Equal(1, key.Value));
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Explosive, 60), Assert.Single(wave.Damage));
        Assert.Equal([1], wave.DestroyedPartIds);
        // Its parameters do not launch characters.
        Assert.Null(wave.Push);
    }

    [Fact]
    public void A_stomp_takes_its_values_from_the_state_machine_and_the_ability_and_the_rest_from_its_script()
    {
        (ItemSources sources, Dictionary<string, CookedPackage> packages) = Sources("PhysicalDamage", GameplayModifierOperation.MultiplyAdditive, false, false, true, false);
        ArcCapability capability = new($"{Arc}.Arc_C", 1, "Stomp", [1], 1, 1, true, Class(packages[Graph]), Class(packages[Stomp]), "UGaitStompAbility");
        ArcExplosion blow = new ArcExplosionReader(sources).Explosion(capability, Model());

        Assert.Equal((1, 0.5, 0.75, 2.0), (blow.CapabilityId, blow.WindUpSeconds, blow.ReadySeconds, blow.TimerSeconds));
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Blunt, 50 * 60), Assert.Single(blow.Damage));
        Assert.Equal(300, blow.Area.Radius);
        Assert.Empty(blow.DestroyedPartIds);
        Assert.Equal((100.0, ArcStompDefaults.HardestPush, ArcStompDefaults.WeakestPush), (blow.Push!.Radius, blow.Push.At(1), blow.Push.At(99)));
        ArcStomp stomp = blow.Stomp!;
        Assert.Equal([1], stomp.LegPartIds);
        Assert.Equal((1.7, ArcStompDefaults.RecoverySeconds, ArcStompDefaults.Origin.Z), (stomp.FollowSeconds, stomp.RecoverySeconds, stomp.OriginHeight));
    }

    [Fact]
    public void A_jump_takes_its_values_from_the_state_machine_and_the_ability_and_the_rest_from_its_script()
    {
        ArcJump jump = ReadJump(GameplayModifierOperation.Override);

        Assert.Equal((0, "Jump", 0.5, 0.75, false), (jump.CapabilityId, jump.Name, jump.WindUpSeconds, jump.ReadySeconds, jump.Frees));
        Assert.Equal((350.0, 6.2, 450.0), (jump.HeightAboveTarget, jump.FallFactor, jump.Area.Radius));
        Assert.Equal((ArcJumpDefaults.MaxLaunchAngle, ArcJumpDefaults.MaxLaunchSpeed, ArcJumpDefaults.Contacts), (jump.MaxLaunchAngle, jump.MaxLaunchSpeed, jump.Contacts));
        Assert.Equal([new FloatCurveKey(500, 1.25f, CurveInterpolation.Linear, 0, 0), new FloatCurveKey(4000, 2.5f, CurveInterpolation.Cubic, 0.5f, 0.5f)], jump.Airtime);
        Assert.Empty(jump.Prediction);
        Assert.Equal([$"{Effect}.GE_Blast_C"], jump.HitEffects);
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Blunt, 60), Assert.Single(jump.Damage));
        BlastPush push = jump.Push!;
        Assert.Equal((450.0, true, ForceMagnitude.VeryHeavy, ForceMagnitude.VerySmall, ForceMagnitude.None), (push.Radius, push.Level, push.At(90), push.At(91), push.At(451)));
    }

    [Fact]
    public void A_jump_whose_effect_multiplies_damage_deals_that_much_of_its_parts_own() =>
        Assert.Equal(new ArcAttackDamage(ArcDamageType.Blunt, 85 * 60), Assert.Single(ReadJump(GameplayModifierOperation.MultiplyAdditive).Damage));

    private static ArcJump ReadJump(GameplayModifierOperation operation)
    {
        (ItemSources sources, Dictionary<string, CookedPackage> packages) = Sources("PhysicalDamage", operation, false, false, true, false);
        ArcCapability capability = new($"{Arc}.Arc_C", 0, "Jump", [1], 1, 1, true, Class(packages[Graph]), Class(packages[Jump]), "UMultiStagedRocketJumpAbility");
        return new ArcJumpReader(sources).Jump(capability, () => new ArcAttackDamage(ArcDamageType.Blunt, 85));
    }

    private static ArcShrapnel ReadShrapnel(ArcDamageType type, GameplayModifierOperation operation = GameplayModifierOperation.MultiplyAdditive)
    {
        (ItemSources sources, Dictionary<string, CookedPackage> packages) = Sources("ExplosiveDamage", operation, false, false, true, false);
        ArcCapability capability = new($"{Arc}.Arc_C", 3, "Shrapnel", [1], 1, 1, true, Class(packages[Graph]), Class(packages[Shrapnel]), "UPioneerShrapnelBlastProjectileAbility");
        return new ArcShrapnelReader(sources).Blast(capability, new ArcAttackDamage(type, 25), []);
    }

    private static ArcRam ReadRam(bool plain = true, bool bySpeed = false, bool turretPattern = false)
    {
        (ItemSources sources, Dictionary<string, CookedPackage> packages) = Sources("PhysicalDamage", GameplayModifierOperation.Override, false, false, plain, bySpeed);
        Assert.Equal(turretPattern, !plain);
        return new ArcRamReader(sources).Ram(new ArcCapability($"{Arc}.Arc_C", 0, "Ram", [1], 1, 1, true, Class(packages[Graph]), Class(packages[Ram]), "UMoveToAbilityAsRam"));
    }

    private static ArcExplosion Read(string attribute = "ExplosiveDamage", GameplayModifierOperation operation = GameplayModifierOperation.Override, bool checksTeam = false,
        bool fromBall = false, bool plain = false, bool bySpeed = false)
    {
        (ItemSources sources, Dictionary<string, CookedPackage> packages) = Sources(attribute, operation, checksTeam, fromBall, plain, bySpeed);
        ArcDamageModel model = Model();
        ArcCapability capability = new(model.ArcClass, 0, "Explode", [1], 1, 1, true, Class(packages[Graph]), Class(packages[Ability]), "UExplodeAbility");
        return new ArcExplosionReader(sources).Explosion(capability, model);
    }

    private static ArcDamageModel Model() => new($"{Arc}.Arc_C", 1, [Part(0, "Root"), Part(1, "Frame", FrameTag), Part(2, "Hull", "Part.Decorator.ID.Hull")], [], [], CanFly: false);

    private static (ItemSources Sources, Dictionary<string, CookedPackage> Packages) Sources(string attribute, GameplayModifierOperation operation, bool checksTeam, bool fromBall,
        bool plain, bool bySpeed, bool freeInPitch = true, byte? scatters = null, ShellEffect effect = ShellEffect.Own, string shellScript = ShellScript)
    {
        string[] sphere = ["Radius", .. fromBall ? new[] { "bUseSphericOcclusionSource", "OcclusionEffectContribution" } : [], "DamageFalloffCurve", .. checksTeam ? new[] { "bCheckTeam" } : []];
        Dictionary<string, CookedPackage> packages = new(StringComparer.Ordinal)
        {
            [Arc] = Blueprint(Arc, "Arc", Import(0, 0), [], [ArcBase]),
            [ArcBase] = Service(),
            [Ability] = Blueprint(Ability, "GA_Explode", Native(AbilityScript), [.. Header(AbilityScript, "ExplosionTimer"), .. BitConverter.GetBytes(0.25), .. Trailer()]),
            [Ram] = Blueprint(Ram, "GA_Ram", Native(RamScript),
                [
                    .. Header(RamScript, "ExtrapolateTargetLocationByMeters", "Effects"), .. BitConverter.GetBytes(20.0),
                    .. BitConverter.GetBytes(2), .. BitConverter.GetBytes(-1), .. BitConverter.GetBytes(-2), .. Trailer(),
                ], [Effect]),
            [Shrapnel] = Blueprint(Shrapnel, "GA_Shrapnel", Native(ShrapnelScript),
                [
                    .. Header(ShrapnelScript, "MuzzleSpeed", "ProjectileClass", "ShockwaveDamageEffect", "ShockwaveRadius"), .. BitConverter.GetBytes(15000.0),
                    .. BitConverter.GetBytes(-2), .. BitConverter.GetBytes(-2), .. BitConverter.GetBytes(300.0), .. Trailer(),
                ], [Effect]),
            [Mortar] = Blueprint(Mortar, "GA_Mortar", Native(MortarScript), MortarSettings(freeInPitch), [Shell, Effect]),
            [Shell] = scatters is { } pattern ? ScatterBlueprint(pattern) : ShellBlueprint(Shell, "BP_Shell", shellScript, [], effect),
            [Grenade] = ShellBlueprint(Grenade, "BP_Grenade", GrenadeScript, [.. Header(GrenadeScript, "ImpactToExplosionDelay"), .. BitConverter.GetBytes(4.0)], effect),
            [Shockwave] = Blueprint(Shockwave, "GA_Shockwave", Native(ShockwaveScript), Wave(), [Effect], extraNames: [FrameTag]),
            [Stomp] = Blueprint(Stomp, "GA_Stomp", Native(StompScript),
                [
                    .. Header(StompScript, "StompAttack", "LegsAllowedToStompQuery", "ShockwaveMaxDamage", "PlayerKnockbackRange", "TargetFollowTime", "ActionTime"),
                    .. PropertyBlocks.Header(0, 1), .. BitConverter.GetBytes(-3), .. BitConverter.GetBytes(-2), .. FrameQuery(3), .. BitConverter.GetBytes(50f),
                    .. BitConverter.GetBytes(100.0), .. BitConverter.GetBytes(1.7), .. BitConverter.GetBytes(2.0), .. Trailer(),
                ], [Effect, Sphere], extraNames: [FrameTag]),
            [Jump] = Blueprint(Jump, "GA_Jump", Native(JumpScript),
                [
                    .. Header(JumpScript, "Stage1_HeightAboveTarget", "DistToTargetToStage1_Airtime", "Stage2_GFactor", "LandingSphereTraceRadius", "HitEffects"),
                    .. BitConverter.GetBytes(350.0), .. OwnCurve(), .. BitConverter.GetBytes(6.2), .. BitConverter.GetBytes(450.0),
                    .. BitConverter.GetBytes(1), .. BitConverter.GetBytes(-2), .. Trailer(),
                ], [Effect]),
            [Effect] = DamageEffect(attribute, operation, bySpeed),
            [Arming] = ArmingEffect(effect),
            [Sphere] = Blueprint(Sphere, "GETT_Blast", Native(SphereScript),
                [
                    .. Header(SphereScript, sphere), .. BitConverter.GetBytes(300f), .. fromBall ? (byte[])[1, .. PropertyBlocks.Vector(0.5, 0.4, 0.1)] : [], .. BitConverter.GetBytes(-2),
                    .. checksTeam ? new byte[] { 1 } : [], .. Trailer(),
                ], [Curve]),
            [Curve] = CookedPackage.Parse(SyntheticArchives.Package(Curve, [("Curve_Blast", PackageObjectIndex.Null, Native(CurveScript), 1, FalloffCurve())])),
            [Turret] = Machine(scatters is not null ? s_preparedMembers : plain ? s_plainMembers : s_turretMembers),
            [Graph] = GraphMachine(),
        };
        string[] scripts =
        [
            MachineScript, AbilityScript, ServiceScript, SphereScript, ArcScript, EffectScript, CurveScript, CalculationScript, SpeedScript,
            RamScript, ShrapnelScript, MortarScript, DamageScript, ShellScript, GrenadeScript, ScatterShellScript, ScatterScript, ShockwaveScript,
            JumpScript, StompScript, GeneratedClass, GraphStruct, TrackingStruct,
        ];
        PackageCache cache = new(packages.GetValueOrDefault, scripts.ToDictionary(PackageObjectIndex.FromScriptPath).GetValueOrDefault);
        return (new ItemSources(cache, AssetRegistry.Parse(SyntheticLootScripts.EmptyRegistry()), ScriptLayouts.Current), packages);
    }

    private static ExportRef Class(CookedPackage package) => new(package, package.Exports[0]);

    private static ArcDamagePart Part(int id, string bone, params string[] tags) =>
        new(id, bone, tags, ArcResistanceGroup.Normal, id - 1, 20, false, false, false, false);

    /// <summary>The parent class of the ARC, whose explode service is a component template of the class.</summary>
    private static CookedPackage Service()
    {
        string[] exports = ["ArcBase_C", "Default__ArcBase_C", "Explode_GEN_VARIABLE"];
        string[] names = [ArcBase, .. exports, FrameTag];
        const string Settings = "DefaultPartExplosionSettings";
        StructSchema settings = Schema(ServiceScript);
        StructSchema members = settings.At(IndexOf(settings, Settings)).Field!.Type.Struct!;
        byte[] service =
        [
            .. Header(ServiceScript, Settings),
            .. PropertyBlocks.Header(IndexOf(members, "ExplosionEffect"), IndexOf(members, "TargetType"), IndexOf(members, "ForceDestroyPartQuery")),
            .. BitConverter.GetBytes(-2), .. BitConverter.GetBytes(-3), .. FrameQuery(Array.IndexOf(names, FrameTag)), .. Trailer(),
        ];
        return CookedPackage.Parse(SyntheticArchives.Package(ArcBase,
            [
                (exports[0], PackageObjectIndex.Null, Native(GeneratedClass), 1, ClassBlock(0, [])),
                (exports[1], PackageObjectIndex.Null, PackageObjectIndex.FromExport(0), 2, [.. PropertyBlocks.Header(), .. Trailer()]),
                (exports[2], PackageObjectIndex.FromExport(0), Native(ServiceScript), 0, service),
            ],
            importedPackages: [Effect, Sphere],
            importedHashes: [1],
            imports: [Native(ArcScript), Import(0, 0), Import(1, 0)],
            extraNames: [FrameTag],
            supers: new Dictionary<int, PackageObjectIndex> { [0] = Native(ArcScript) }));
    }

    /// <summary>The class default of the mortar ability: a launcher that fires at any pitch, but only a little to the side.</summary>
    private static byte[] MortarSettings(bool freeInPitch)
    {
        const string Settings = "Parameters";
        StructSchema schema = Schema(MortarScript);
        StructSchema members = schema.At(IndexOf(schema, Settings)).Field!.Type.Struct!;
        string[] set =
        [
            "ProjectileMaxSpeed", "WorldItemClass", "FiringAnglesSorted", "MaxAllowedAngle", "MuzzleForwardOffset", "bAimWithWeapon", "MaxDegreesFromWeaponForward", "bFreeInPitch",
            "ImpactEffects", "NumAllowedTracesPerTrajectory", "bOverrideLocationWithLastKnown",
        ];
        return
        [
            .. Header(MortarScript, Settings), .. PropertyBlocks.Header([.. set.Select(member => IndexOf(members, member))]),
            .. BitConverter.GetBytes(6000.0), .. BitConverter.GetBytes(-2),
            .. BitConverter.GetBytes(2), .. BitConverter.GetBytes(35.0), .. BitConverter.GetBytes(10.0),
            .. BitConverter.GetBytes(75.0), .. BitConverter.GetBytes(50.0), 0, .. BitConverter.GetBytes(20.0), (byte)(freeInPitch ? 1 : 0),
            .. BitConverter.GetBytes(1), .. PropertyBlocks.Header(1), .. BitConverter.GetBytes(-3),
            .. BitConverter.GetBytes(5), 1, .. Trailer(),
        ];
    }

    /// <summary>The shell, whose damage component is a component template of the class.</summary>
    private static CookedPackage ShellBlueprint(string path, string name, string script, byte[] defaults, ShellEffect effect)
    {
        string[] exports = [$"{name}_C", $"Default__{name}_C", "Damage_GEN_VARIABLE"];
        const int Blast = -2;
        const int Other = -3;
        (int? one, int inSet, bool given) = effect switch
        {
            ShellEffect.Repeated => (Blast, Blast, false),
            ShellEffect.BesideDefault => ((int?)null, Blast, false),
            ShellEffect.Two => (Blast, Other, false),
            ShellEffect.FromAbility => (0, Other, true),
            _ => (0, Blast, false),
        };
        string[] own = one is null ? [] : ["Server_ModifierEffect"];
        bool armed = effect is ShellEffect.Armed or ShellEffect.ArmedWithFire or ShellEffect.Multiplied;
        string[] arming = armed ? ["Server_AttributeInitEffect"] : [];
        // The set names one effect, with none removed.
        byte[] damage =
        [
            .. Header(DamageScript,
                ["Server_TargetType", .. arming, .. own, "Server_ModifierEffects", "Server_InstigatorSource", "bServer_CanDamageInstigator"]),
            .. BitConverter.GetBytes(-3), .. armed ? BitConverter.GetBytes(-4) : [], .. one is { } named ? BitConverter.GetBytes(named) : [],
            .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(1), .. BitConverter.GetBytes(inSet), (byte)(given ? 1 : 0), 1, .. Trailer(),
        ];
        return CookedPackage.Parse(SyntheticArchives.Package(path,
            [
                (exports[0], PackageObjectIndex.Null, Native(GeneratedClass), 1, ClassBlock(0, [])),
                (exports[1], PackageObjectIndex.Null, PackageObjectIndex.FromExport(0), 2, [.. defaults.Length > 0 ? defaults : PropertyBlocks.Header(), .. Trailer()]),
                (exports[2], PackageObjectIndex.FromExport(0), Native(DamageScript), 0, damage),
            ],
            importedPackages: [Effect, Sphere, Arming],
            importedHashes: [1],
            imports: [Native(script), Import(0, 0), Import(1, 0), Import(2, 0)],
            supers: new Dictionary<int, PackageObjectIndex> { [0] = Native(script) }));
    }

    /// <summary>A shell that bursts into grenades instead of exploding.</summary>
    private static CookedPackage ScatterBlueprint(byte pattern)
    {
        string[] exports = ["BP_Shell_C", "Default__BP_Shell_C", "Scatter_GEN_VARIABLE"];
        byte[] scatter =
        [
            .. Header(ScatterScript, "ScatterActorClass", "ScatterAmount", "bInheritSpeedFromOwner", "ScatterPattern", "bFirstScatterInheritDirection", "MaxScatterAngleDegrees",
                "bUniformMaxSpread", "MinScatterAngleDegreesFraction", "Server_InitialSpawnOffset"),
            .. BitConverter.GetBytes(-2), .. BitConverter.GetBytes(8), 1, pattern, 1, .. BitConverter.GetBytes(20.0), 1, .. BitConverter.GetBytes(0.25), .. BitConverter.GetBytes(10),
            .. Trailer(),
        ];
        return CookedPackage.Parse(SyntheticArchives.Package(Shell,
            [
                (exports[0], PackageObjectIndex.Null, Native(GeneratedClass), 1, ClassBlock(0, [])),
                (exports[1], PackageObjectIndex.Null, PackageObjectIndex.FromExport(0), 2, [.. PropertyBlocks.Header(), .. Trailer()]),
                (exports[2], PackageObjectIndex.FromExport(0), Native(ScatterScript), 0, scatter),
            ],
            importedPackages: [Grenade],
            importedHashes: [1],
            imports: [Native(ScatterShellScript), Import(0, 0)],
            supers: new Dictionary<int, PackageObjectIndex> { [0] = Native(ScatterShellScript) }));
    }

    /// <summary>A shockwave of 25 m that destroys the ARC's frame at its end; the name after the package's own is the frame's tag.</summary>
    private static byte[] Wave()
    {
        StructSchema wave = Schema(ShockwaveScript).At(IndexOf(Schema(ShockwaveScript), "Parameters")).Field!.Type.Struct!;
        (string Name, byte[] Value)[] members =
        [
            ("EndRadius", BitConverter.GetBytes(2500.0)),
            ("OcclusionCheckZOffset", BitConverter.GetBytes(150.0)),
            ("HitEffects", [.. BitConverter.GetBytes(1), .. BitConverter.GetBytes(-2)]),
            ("bSelfDestructOnEnd", [1]),
            ("SelfDestructPartQuery", FrameQuery(3)),
        ];
        (int Index, byte[] Value)[] stored = [.. members.Select(member => (IndexOf(wave, member.Name), member.Value)).OrderBy(member => member.Item1)];
        return
        [
            .. Header(ShockwaveScript, "Parameters"),
            .. PropertyBlocks.Header([.. stored.Select(member => member.Index)]), .. stored.SelectMany(member => member.Value), .. Trailer(),
        ];
    }

    /// <summary>A curve an object keeps itself: a linear key, then a cubic one, and no handles.</summary>
    private static byte[] OwnCurve() =>
    [
        .. PropertyBlocks.Header(0), .. PropertyBlocks.Header(0, 4), .. BitConverter.GetBytes(2),
        .. CurveKey(0, 500, 1.25f, 0), .. CurveKey(2, 4000, 2.5f, 0.5f),
    ];

    private static byte[] CurveKey(byte interpolation, float time, float value, float tangent) =>
    [
        interpolation, 0, 0, .. BitConverter.GetBytes(time), .. BitConverter.GetBytes(value), .. BitConverter.GetBytes(tangent), .. BitConverter.GetBytes(0f),
        .. BitConverter.GetBytes(tangent), .. BitConverter.GetBytes(0f),
    ];

    /// <summary>A tag query that matches the tag at <paramref name="name"/> of the name map.</summary>
    private static byte[] FrameQuery(int name)
    {
        byte[] tokens = [0, 1, 1, 1, 0];
        StructSchema query = EngineStructs.GameplayTagQuery;
        return
        [
            .. PropertyBlocks.Header(IndexOf(query, "TagDictionary"), IndexOf(query, "QueryTokenStream")),
            .. BitConverter.GetBytes(1), .. PropertyBlocks.Header(0), .. PropertyBlocks.Name(name),
            .. BitConverter.GetBytes(tokens.Length), .. tokens,
        ];
    }

    /// <summary>An effect whose one execution sets <paramref name="attribute"/> to 60, or to 40 at full speed.</summary>
    private static CookedPackage DamageEffect(string attribute, GameplayModifierOperation operation, bool bySpeed)
    {
        byte[] magnitude = bySpeed
            ? [.. PropertyBlocks.Header(0, 3), (byte)GameplayMagnitudeKind.CustomCalculationClass, .. PropertyBlocks.Header(0, 1), .. BitConverter.GetBytes(-3), .. PropertyBlocks.Header(0), .. BitConverter.GetBytes(40f)]
            : [.. PropertyBlocks.Header(1), .. PropertyBlocks.Header(0), .. BitConverter.GetBytes(60f)];
        byte[] modifier =
        [
            .. PropertyBlocks.Header(0, 3, 4),
            .. PropertyBlocks.Header(0), .. PropertyBlocks.Header(0), .. PropertyBlocks.String(attribute),
            (byte)operation,
            .. magnitude,
        ];
        byte[] execution = [.. PropertyBlocks.Header(0, 2), .. BitConverter.GetBytes(-2), .. BitConverter.GetBytes(1), .. modifier];
        return Blueprint(Effect, "GE_Blast", Native(EffectScript),
            [.. PropertyBlocks.Header(ExecutionsMember), .. BitConverter.GetBytes(1), .. execution, .. Trailer()], calculation: true);
    }

    /// <summary>The effect that gives a shell damage of its own: 70 of a type, or 70 times what it has.</summary>
    private static CookedPackage ArmingEffect(ShellEffect effect) =>
        Blueprint(Arming, "GE_Arming", Native(EffectScript),
            [
                .. PropertyBlocks.Header(IndexOf(GameplayEffectSchemas.GameplayEffect, "Modifiers")), .. BitConverter.GetBytes(1),
                .. PropertyBlocks.Header(0, 1, 2),
                .. PropertyBlocks.Header(0), .. PropertyBlocks.String(effect == ShellEffect.ArmedWithFire ? "FireDamage" : "ExplosiveDamage"),
                (byte)(effect == ShellEffect.Multiplied ? GameplayModifierOperation.MultiplyAdditive : GameplayModifierOperation.AddBase),
                .. PropertyBlocks.Header(1), .. PropertyBlocks.Header(0), .. BitConverter.GetBytes(70f), .. Trailer(),
            ]);

    /// <summary>A falloff curve: full up to 0.8 of the radius, then down to 0.8 of the damage.</summary>
    private static byte[] FalloffCurve() =>
    [
        .. PropertyBlocks.Header(0), .. PropertyBlocks.Header(0), .. BitConverter.GetBytes(3),
        .. CurveKey(0, 0, 1, 0), .. CurveKey(2, 0.8f, 1, 0.5f), .. CurveKey(2, 1, 0.8f, -2), .. Trailer(),
    ];

    /// <summary>A turret state machine, a plain one that waits before it activates, or a turret that prepares and cools down, by the members it declares.</summary>
    private static CookedPackage Machine(string[] declares)
    {
        string[] extra = [DoubleProperty, BoolProperty, StructProperty, None, .. declares];
        string[] names = [Turret, "SM_Turret_C", "Default__SM_Turret_C", .. extra];
        byte[] members =
        [
            .. declares.SelectMany(member => member switch
            {
                TurretStateMachineReader.LockBeforeActivation => [.. Member(names, BoolProperty, member, 1), .. new byte[6]],
                TurretStateMachineReader.ReadyTrackingMode => [.. Member(names, StructProperty, member, 1), .. BitConverter.GetBytes(-2)],
                _ => Member(names, DoubleProperty, member, sizeof(double)),
            }),
        ];
        byte[] defaults = declares == s_plainMembers ? [.. PropertyBlocks.Header(0, 2), .. BitConverter.GetBytes(0.5), .. BitConverter.GetBytes(0.75), .. Trailer()]
            : declares == s_preparedMembers ? [.. PropertyBlocks.Header(0, 1), .. BitConverter.GetBytes(1.5), .. BitConverter.GetBytes(6.0), .. Trailer()]
            : [.. PropertyBlocks.Header(0), .. BitConverter.GetBytes(0.5), .. Trailer()];
        return Blueprint(Turret, "SM_Turret", Native(MachineScript), defaults, declared: (declares.Length, members), extraNames: extra, structure: TrackingStruct);
    }

    /// <summary>The capability's state machine, which starts in the turret.</summary>
    private static CookedPackage GraphMachine()
    {
        const string Template = "Turret_Reference";
        const string Node = "TurretNode";
        string[] exports = ["CSM_Explode_C", "Default__CSM_Explode_C", Template];
        string[] extra = [StructProperty, None, Node];
        string[] names = [Graph, .. exports, .. extra];
        byte[] members = [.. Member(names, StructProperty, Node, 1), .. BitConverter.GetBytes(-2)];
        return CookedPackage.Parse(SyntheticArchives.Package(Graph,
            [
                (exports[0], PackageObjectIndex.Null, Native(GeneratedClass), 1, ClassBlock(1, members)),
                (exports[1], PackageObjectIndex.Null, PackageObjectIndex.FromExport(0), 0,
                    [.. PropertyBlocks.Header(0), .. PropertyBlocks.Header(TemplateNameMember, RootMember), .. PropertyBlocks.Name(Array.IndexOf(names, Template)), 1, .. Trailer()]),
                (exports[2], PackageObjectIndex.FromExport(0), Import(0, 0), 0, [.. PropertyBlocks.Header(), .. Trailer()]),
            ],
            importedPackages: [Turret],
            importedHashes: [1, 2],
            imports: [Native(MachineScript), Native(GraphStruct)],
            extraNames: extra,
            templates: new Dictionary<int, PackageObjectIndex> { [2] = Import(0, 1) },
            supers: new Dictionary<int, PackageObjectIndex> { [0] = Native(MachineScript) }));
    }

    /// <summary>
    /// A Blueprint class deriving from <paramref name="super"/> with class default block <paramref name="defaults"/>. Object
    /// reference -1 is its super class, -2 the first of <paramref name="imported"/>, the script struct
    /// <paramref name="structure"/> or the damage calculation script.
    /// </summary>
    private static CookedPackage Blueprint(string path, string name, PackageObjectIndex super, byte[] defaults, string[]? imported = null,
        (int Count, byte[] Members) declared = default, string[]? extraNames = null, bool calculation = false, string? structure = null)
    {
        return CookedPackage.Parse(SyntheticArchives.Package(path,
            [
                ($"{name}_C", PackageObjectIndex.Null, Native(GeneratedClass), 1, ClassBlock(declared.Count, declared.Members ?? [])),
                ($"Default__{name}_C", PackageObjectIndex.Null, PackageObjectIndex.FromExport(0), 2, defaults.Length > 0 ? defaults : [.. PropertyBlocks.Header(), .. Trailer()]),
            ],
            importedPackages: imported,
            importedHashes: imported is null ? null : [1],
            imports: calculation ? [super, Native(CalculationScript), Native(SpeedScript)]
                : structure is not null ? [super, Native(structure)]
                : [super, .. (imported ?? []).Select((_, package) => Import(package, 0))],
            extraNames: extraNames,
            supers: new Dictionary<int, PackageObjectIndex> { [0] = super }));
    }

    private static PackageObjectIndex Native(string path) => PackageObjectIndex.FromScriptPath(path);

    /// <summary>The import of the export with public export hash number <paramref name="hash"/> of imported package <paramref name="package"/>.</summary>
    private static PackageObjectIndex Import(int package, int hash) => new(((ulong)PackageObjectKind.PackageImport << 62) | ((ulong)package << 32) | (uint)hash);

    private static StructSchema Schema(string script) => ScriptLayouts.Current.Schemas(ItemAssetSchemas.Natives).ForPath(script)!;

    private static int IndexOf(StructSchema schema, string member) => Enumerable.Range(0, schema.ChainLength).First(i => schema.At(i).Field?.Name == member);

    /// <summary>A header listing the members <paramref name="members"/> of a script class, in chain order.</summary>
    private static byte[] Header(string script, params string[] members)
    {
        StructSchema schema = Schema(script);
        return PropertyBlocks.Header([.. members.Select(member => IndexOf(schema, member))]);
    }

    private static byte[] Trailer() => new byte[4];

    /// <summary>A class export: its own properties, the super class (the first import), no children, then its members.</summary>
    private static byte[] ClassBlock(int count, byte[] members) =>
        [.. PropertyBlocks.Header(), 0, 0, 0, 0, .. BitConverter.GetBytes(-1), .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(count), .. members, .. new byte[8]];

    /// <summary>A declared member up to what its type adds.</summary>
    private static byte[] Member(string[] names, string type, string name, int size) =>
    [
        .. PropertyBlocks.Name(Array.IndexOf(names, type)), .. PropertyBlocks.Name(Array.IndexOf(names, name)), .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(1),
        .. BitConverter.GetBytes(size), .. BitConverter.GetBytes(0UL), 0, 0, .. PropertyBlocks.Name(Array.IndexOf(names, None)), 0,
    ];
}
