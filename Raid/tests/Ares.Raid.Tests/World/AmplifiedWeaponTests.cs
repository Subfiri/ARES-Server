using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using static Ares.Raid.Tests.World.FirearmRig;

namespace Ares.Raid.Tests.World;

/// <summary>
/// What each kind of upgrade of the amplified weapons does in a raid, next to the plain gun. Burning rounds are in
/// <see cref="ShotEffectsTests"/>, charged bursts in <see cref="ChargedBurstTests"/>, marking rounds in
/// <see cref="TrackerRoundsTests"/> and the beam's growing damage in <see cref="BeamRifleTests"/>.
/// </summary>
public sealed class AmplifiedWeaponTests
{
    private const long VictimId = 43;
    private const uint Press = Drawn + 60;
    private const double Precision = 1e-6;

    private const string Kettle = "DA_Item_AssaultRifle_Pneumatic_01";
    private const string Bettina = "DA_Item_AssaultRifle_Heavy_01";
    private const string Rattler = "DA_Item_AssaultRifle_LowTier_01";
    private const string Tempest = "DA_Item_BattleRifle_EnergyBurst_01";
    private const string Ferro = "DA_Item_BattleRifle_LeverAction_01";
    private const string Anvil = "DA_Item_HandCannon_SingleAction_01";
    private const string Hullcracker = "DA_Item_Launcher_AntiArc_Medium_01";
    private const string SingleLauncher = "DA_Item_Launcher_AntiArc_SingleShot_01";
    private const string Pistol = "DA_Item_Pistol_01";
    private const string SilencedPistol = "DA_Item_Pistol_Silenced_01";
    private const string Smg = "DA_Item_SMG_Medium_01";
    private const string Shotgun = "DA_Item_Shotgun_PumpAction_01";
    private const string Osprey = "DA_Item_SniperRifle_BoltAction_Medium_01";
    private const string Beam = "DA_Item_Special_BeamRifle_01";
    private const string Railgun = "DA_Item_Special_Railgun_01";

    private static readonly ArcDamageModel s_bastion = TestGameData.Arc(Arcs.All.Single(arc => arc.Name == "bastion")).DamageModel;

    [Fact]
    public void Anti_shield_rounds_drain_a_shield_faster_and_spare_the_health_behind_it()
    {
        PlayerDamageOutcome plain = HitShielded(Kettle);
        PlayerDamageOutcome amplified = HitShielded(Kettle + "_AntiShield");

        Assert.True(plain.HealthDealt > 0);
        Assert.Equal(0, amplified.HealthDealt);
        // From this close, a shot does 1.2 times its damage; what only the shield takes stays the same at any distance.
        Assert.Equal(8.5 * 1.2, plain.PreviousShieldHealth - plain.CurrentShieldHealth, Precision);
        Assert.Equal(6.5 * (1.2 + 1.5), amplified.PreviousShieldHealth - amplified.CurrentShieldHealth, Precision);
    }

    [Theory]
    [InlineData(Osprey)]
    [InlineData(Beam)]
    public void Anti_weak_point_rounds_add_the_whole_damage_again_on_a_weak_point_only(string gun)
    {
        ShotDamage plain = Shot(gun).Damage;
        ShotDamage amplified = Shot(gun + "_AntiWeakPoint").Damage;

        double before = plain.Damage.AiWeakSpotMultiplier;
        Assert.Equal(Taken(plain, ArcResistanceGroup.WeakPoint) * (before + 1) / before, Taken(amplified, ArcResistanceGroup.WeakPoint), Precision);
        Assert.True(Taken(amplified, ArcResistanceGroup.Armor) <= Taken(plain, ArcResistanceGroup.Armor));
    }

    [Theory]
    [InlineData(Kettle, "_XRounds", -4)]
    [InlineData(Bettina, "_SemiAuto_XRounds", -4)]
    [InlineData(Anvil, "_XRounds", 0)]
    public void X_rounds_hit_harder_and_go_through_armor(string gun, string upgrades, int rounds)
    {
        ShotDamage plain = Shot(gun).Damage;
        ShotDamage amplified = Shot(gun + upgrades).Damage;

        Assert.True(amplified.Damage.Physical > plain.Damage.Physical);
        Assert.True(amplified.Damage.AiArmorMultiplier > plain.Damage.AiArmorMultiplier);
        Assert.True(Taken(amplified, ArcResistanceGroup.Armor) > Taken(plain, ArcResistanceGroup.Armor) * amplified.Damage.Physical / plain.Damage.Physical);
        Assert.Equal(StatsOf(gun).ClipSize + rounds, StatsOf(gun + upgrades).ClipSize);
    }

    [Fact]
    public void A_splitting_shot_costs_one_round_and_all_four_of_its_projectiles_hit()
    {
        const string Splitter = Anvil + "_ProjectileSplitter";
        (RaidInventory inventory, RaidWeapons weapons, ContainerItem gun) = Armed(Splitter, 20);
        weapons.Apply(new WeaponInput(Press, Fire | Pressed, 0, 0));
        Assert.Equal(1, weapons.ShotsFired);
        Assert.Equal(StatsOf(Splitter).ClipSize - 1, Loaded(inventory, gun).AmmoInClip);

        FiredShot shot = Shot(Splitter);
        FiredShots shots = new();
        shots.Add(shot, Press);
        Assert.All(Enumerable.Range(shot.FirstProjectile, 4), projectile => Assert.Same(shot, shots.Report(projectile, Press + 5)));
        Assert.Null(shots.Report(shot.FirstProjectile + 4, Press + 5));
        Assert.Equal(40 * 0.3, shot.Damage.Damage.Physical, Precision);
    }

    [Theory]
    [InlineData("_SlugRounds")]
    [InlineData("_MoreReload_SlugRounds")]
    public void Slug_rounds_make_one_heavy_projectile_of_the_shotguns_nine(string upgrades)
    {
        FiredShot plain = Shot(Shotgun);
        FiredShot slug = Shot(Shotgun + upgrades);

        Assert.Equal((9, 1), (plain.Stats.Firearm.ProjectilesPerShot, slug.Stats.Firearm.ProjectilesPerShot));
        Assert.Equal(plain.Damage.Damage.Physical * 10, slug.Damage.Damage.Physical, Precision);
        Assert.True(Taken(slug.Damage, ArcResistanceGroup.Armor) > 9 * Taken(plain.Damage, ArcResistanceGroup.Armor));
    }

    [Theory]
    [InlineData(Kettle, "", false)]
    [InlineData(Kettle, "_FullAuto", true)]
    [InlineData(Kettle, "_AntiShield_FullAuto", true)]
    [InlineData(Pistol, "", false)]
    [InlineData(Pistol, "_FullAuto", true)]
    [InlineData(Bettina, "", true)]
    [InlineData(Bettina, "_SemiAuto", false)]
    [InlineData(Bettina, "_SemiAuto_XRounds", false)]
    public void A_held_trigger_keeps_only_an_automatic_gun_firing(string gun, string upgrades, bool automatic)
    {
        int shots = Held(gun + upgrades, seconds: 1);

        Assert.True(automatic ? shots > 3 : shots == 1, $"{shots} shots");
    }

    [Theory]
    [InlineData(Pistol, "_Burst", 3)]
    [InlineData(Pistol, "_Burst_IncreasedBurst", 5)]
    [InlineData(Tempest, "", 2)]
    public void One_press_fires_the_whole_burst(string gun, string upgrades, int burst)
    {
        Assert.Equal(burst, Held(gun + upgrades, seconds: 0.5));
    }

    [Theory]
    [InlineData(SilencedPistol, "_SemiAuto", 0.6)]
    [InlineData(Osprey, "_StraightBolt", 1.4)]
    public void A_gun_that_works_its_own_bolt_is_ready_for_the_next_press_sooner(string gun, string upgrades, double seconds)
    {
        Assert.Equal(1, PressedTwice(gun, seconds));
        Assert.Equal(2, PressedTwice(gun + upgrades, seconds));
    }

    [Theory]
    [InlineData(Osprey, "_StraightBolt")]
    [InlineData(Osprey, "_TrackerRounds_StraightBolt")]
    [InlineData(Railgun, "_StraightBolt")]
    [InlineData(Railgun, "_Scoped_StraightBolt")]
    public void A_straight_bolt_needs_no_bolt_cycle(string gun, string upgrades)
    {
        Assert.Equal((FiringMode.BoltAction, FiringMode.Single), (StatsOf(gun).FiringMode, StatsOf(gun + upgrades).FiringMode));
    }

    [Theory]
    [InlineData(Bettina, "_BiggerMag", 15)]
    [InlineData(Tempest, "_BiggerMag", 6)]
    [InlineData(Beam, "_BiggerMag", 30)]
    [InlineData(Railgun, "_BiggerMag", 5)]
    [InlineData(Rattler, "_MoreReload_DrumMag", 40)]
    public void A_bigger_magazine_is_loaded_in_full_at_the_start(string gun, string upgrades, int rounds)
    {
        // Next to the amplified gun without the upgrade, whose level already adds rounds of its own.
        (RaidInventory inventory, _, ContainerItem item) = Armed(gun + upgrades, Stack(gun));

        Assert.Equal(StatsOf(gun + "_Ascended").ClipSize + rounds, Loaded(inventory, item).AmmoInClip);
    }

    [Theory]
    [InlineData(Rattler, "", 2)]
    [InlineData(Rattler, "_MoreReload", 4)]
    [InlineData(Ferro, "", 1)]
    [InlineData(Ferro, "_MoreReload", 2)]
    [InlineData(Shotgun, "", 1)]
    [InlineData(Shotgun, "_MoreReload", 2)]
    [InlineData(Hullcracker, "", 1)]
    [InlineData(Hullcracker, "_MagReload", 5)]
    [InlineData(Hullcracker, "_IncendiaryRounds_MagReload", 5)]
    public void A_reload_puts_in_as_many_rounds_at_once_as_the_gun_takes(string gun, string upgrades, int rounds)
    {
        (RaidInventory inventory, RaidWeapons weapons, ContainerItem item) = Armed(gun + upgrades, 60);
        uint frame = Press;
        for (; Loaded(inventory, item).AmmoInClip > 0; frame++)
        {
            Assert.True(frame < Press + 6000, "it never ran empty");
            weapons.Apply(new WeaponInput(frame, frame % 2 == 0 ? Fire | Pressed : 0, 0, 0));
        }

        weapons.Apply(new WeaponInput(frame + 120, Reload, 0, 0));
        for (frame += 121; Loaded(inventory, item).AmmoInClip == 0; frame++)
        {
            Assert.True(frame < Press + 9000, "it never reloaded");
            weapons.Apply(new WeaponInput(frame, 0, 0, 0));
        }

        Assert.Equal(rounds, Loaded(inventory, item).AmmoInClip);
    }

    [Theory]
    [InlineData(Pistol, "", true)]
    [InlineData(Pistol, "_SprintShooting", false)]
    [InlineData(Pistol, "_FullAuto_SprintShooting", false)]
    [InlineData(SilencedPistol, "_SemiAuto_SprintShooting", false)]
    [InlineData(SingleLauncher, "", true)]
    [InlineData(SingleLauncher, "_SprintShooting", false)]
    public void Firing_ends_a_sprint_unless_the_gun_shoots_from_one(string gun, string upgrades, bool blocked)
    {
        (_, RaidWeapons weapons, _) = Armed(gun + upgrades, 20);

        Assert.Equal(blocked, (Read(weapons, WeaponProtocol.WeaponFlagsField, Drawn) & WeaponProtocol.BlockSprintMask) != 0);
        Assert.Equal(blocked, weapons.HeldItem.Item.BlockSprintDuringPrimaryUse);
    }

    [Theory]
    [InlineData(SingleLauncher, "_HighVelocity", 2)]
    [InlineData(SingleLauncher, "_IncendiaryRounds", 0.85)]
    [InlineData(Hullcracker, "_IncendiaryRounds", 0.5)]
    public void A_launchers_round_leaves_as_fast_as_its_upgrades_say(string gun, string upgrades, double factor)
    {
        Assert.Equal(StatsOf(gun).LaunchSpeed * factor, StatsOf(gun + upgrades).LaunchSpeed, Precision);
    }

    [Fact]
    public void A_scope_takes_longer_to_aim_and_a_carbine_longer_to_draw()
    {
        Assert.Equal(0.8, StatsOf(Ferro).ZoomSeconds, Precision);
        Assert.Equal(1, StatsOf(Ferro + "_Scoped").ZoomSeconds, Precision);

        FirearmStats carbine = StatsOf(Smg + "_Carbine");
        Assert.Equal(1.2, carbine.EquipSeconds(1), Precision);
        Assert.Equal(StatsOf(Smg).FireRate * 0.9, carbine.FireRate, Precision);
        Assert.Equal(0.5, carbine.Apply(WeaponStat.ZoomRecoilGainMultiplier, 1), Precision);
    }

    // One stack of the gun's own ammunition.
    private static int Stack(string gun) =>
        TestGameData.Items.MaxAmount(checked((ushort)TestGameData.Items.Traits.Of(TestGameData.Data.Items.ByTechnicalName[gun].UsableIndex).Ammunition!.Value));

    private static FiredShot Shot(string gun) => InHand(Armed(gun, Stack(gun)).Inventory)!;

    private static FirearmStats StatsOf(string gun) => Shot(gun).Stats;

    // What a part of the bastion that no weaker shot breaks takes from close by.
    private static double Taken(ShotDamage shot, ArcResistanceGroup group)
    {
        ArcDamagePart part = s_bastion.Parts.Where(part => part.ResistanceGroup == group && part.PartId != s_bastion.FramePartId).MaxBy(part => part.MaxHealth)!;
        return ArcDamageCalculator.Shoot(TestGameData.Raid.ArcDamage, s_bastion, ArcDamageCalculator.FullHealth(s_bastion), part.PartId, shot, 100).TakenDamage;
    }

    // Shots of one press held so long.
    private static int Held(string gun, double seconds)
    {
        (_, RaidWeapons weapons, _) = Armed(gun, Stack(gun));
        weapons.Apply(new WeaponInput(Press, Fire | Pressed, 0, 0));
        Run(weapons, Press + 1, Press + Frames(seconds), Fire);
        return weapons.ShotsFired;
    }

    // Shots of two short presses so far apart.
    private static int PressedTwice(string gun, double seconds)
    {
        (_, RaidWeapons weapons, _) = Armed(gun, Stack(gun));
        for (int press = 0; press < 2; press++)
        {
            uint frame = Press + ((uint)press * Frames(seconds));
            weapons.Apply(new WeaponInput(frame, Fire | Pressed, 0, 0));
            Run(weapons, frame + 1, frame + Frames(seconds) - 1, 0);
        }

        return weapons.ShotsFired;
    }

    private static uint Frames(double seconds) => (uint)Math.Round(seconds / PawnBlackboard.TickSeconds);

    // A shot into the chest of a raider with a light shield, from close by.
    private static PlayerDamageOutcome HitShielded(string gun)
    {
        ScriptedPlayer shooter = new(loadout: Loadout(gun, 60));
        shooter.Possess();
        ScriptedPlayer victim = new(shooter, VictimId, loadout: ShieldTests.WithShield() with { UserId = VictimId });
        victim.Possess();
        Vector3D at = victim.Member.Spawn.Location;
        HitResult result = new()
        {
            BlockingHit = true,
            Location = at,
            ImpactPoint = at,
            TraceStart = at with { X = at.X - 300 },
            TraceEnd = at with { X = at.X + 1000 },
            BoneName = new NetworkName("spine_03", 0),
        };
        return victim.Raid.ApplyPlayerBullet(new BulletHit(shooter.Member.Id, FunctionNames.ServerHandleClientHitOnPawn, 1, BulletHitTarget.Player,
            victim.Player.Pawn, null, result, 19000, at, 0, VictimId).FromHand(victim.Raid))!;
    }
}
