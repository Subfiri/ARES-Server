using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Common.Game.Skills;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Skills;

namespace Ares.Raid.Tests.World;

/// <summary>The character skills that come with augments, verified against the extracted game data.</summary>
public sealed class AugmentSkillTests
{
    private const double Start = 10;
    private const double Quiet = CriticalHealthRegeneration.CooldownAfterDamageSeconds;

    [Theory]
    [InlineData("DA_CharacterSkill_HealthRegen1", 1693686894L, GameNames.SkillTags.HealthRegenerationBasic, 1.0)]
    [InlineData("DA_CharacterSkill_HealthRegen2", -468568924L, GameNames.SkillTags.HealthRegenerationAdvanced, 2.0)]
    public void Levelable_augment_health_regen_skills_load_and_are_applied(string name, long assetId, string levelTag, double expectedValue)
    {
        CharacterSkillDefinition? skill = TestGameData.Data.Skills.Find(assetId);
        Assert.NotNull(skill);
        Assert.Equal(name, skill.Name);
        Assert.Equal(levelTag, skill.LevelTag);
        Assert.Equal([expectedValue], skill.LevelValues);
        Assert.Contains(levelTag, AppliedSkills.Tags);
        Assert.True(TestGameData.Raid.Skills.Contains(skill));
    }

    [Theory]
    [InlineData("DA_CharacterSkill_MobileRepair", -1383736721L, "CharacterSkillEffect.MobileRepair")]
    public void Switched_augment_skills_load_with_expected_tags_and_remain_unapplied(string name, long assetId, string grantedTag)
    {
        CharacterSkillDefinition? skill = TestGameData.Data.Skills.Find(assetId);
        Assert.NotNull(skill);
        Assert.Equal(name, skill.Name);
        Assert.Null(skill.LevelTag);
        Assert.Equal([grantedTag], skill.Effect.GrantedTags);
        Assert.False(TestGameData.Raid.Skills.Contains(skill));
    }

    [Fact]
    public void Health_regeneration_of_an_augment_goes_on_to_full_health()
    {
        double[] clock = [Start];
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage with { Lethal = true },
            new RaidInventory(TestGameData.Items, InventoryTests.StandardLoadout()), TestGameData.Data.PlayerDowned, PlayerDownedSettings.Default, () => clock[0]);
        HealthRegeneration regeneration = new(vitals, 2, AugmentHealthRegeneration.PeriodSeconds, vitals.MaxHealth);
        double full = vitals.MaxHealth;

        vitals.ApplyDamage(new PlayerHit(ArcDamageType.ArmorBypass, 5, ArmorZone.Body));
        regeneration.Advance(Start + Quiet - 0.01);
        Assert.Equal((full - 5, false), (vitals.Health, regeneration.IsRunning));

        regeneration.Advance(Start + Quiet);
        Assert.Equal((full - 3, true), (vitals.Health, regeneration.IsRunning));
        regeneration.Advance(Start + Quiet + AugmentHealthRegeneration.PeriodSeconds - 0.01);
        Assert.Equal((full - 3, true), (vitals.Health, regeneration.IsRunning));
        regeneration.Advance(Start + Quiet + AugmentHealthRegeneration.PeriodSeconds);
        Assert.Equal((full - 1, true), (vitals.Health, regeneration.IsRunning));
        regeneration.Advance(Start + Quiet + (2 * AugmentHealthRegeneration.PeriodSeconds));
        Assert.Equal((full, false), (vitals.Health, regeneration.IsRunning));
    }

    // Of two augment skills the better one counts; Back On Your Feet works on its own next to it.
    [Theory]
    [InlineData(new[] { GameNames.SkillTags.HealthRegenerationBasic }, 1.0)]
    [InlineData(new[] { GameNames.SkillTags.HealthRegenerationAdvanced }, 2.0)]
    [InlineData(new[] { GameNames.SkillTags.HealthRegenerationBasic, GameNames.SkillTags.HealthRegenerationAdvanced }, 2.0)]
    [InlineData(new[] { GameNames.SkillTags.HealthRegeneration, GameNames.SkillTags.HealthRegenerationAdvanced }, 3.0)]
    public void Raid_gives_health_back_at_the_rate_of_the_skills(string[] skillTags, double expectedRate)
    {
        SkillRank[] skills = [.. skillTags.Select(tag => PlayerSkillTests.Highest(PlayerSkillTests.Skill(tag)))];
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout() with { Skills = skills });
        session.Possess();
        (_, double at) = session.Settle(30, 100);

        double full = session.Member.Vitals.Health;
        session.Raid.Tick(at);
        session.Member.Vitals.ApplyDamage(new PlayerHit(ArcDamageType.ArmorBypass, full - 20, ArmorZone.Body));
        Assert.Equal(20, session.Member.Vitals.Health, 6);

        session.Raid.Tick(at + Quiet - 0.1);
        Assert.Equal(20, session.Member.Vitals.Health, 6);
        session.Raid.Tick(at + Quiet + 0.01);
        Assert.Equal(20 + expectedRate, session.Member.Vitals.Health, 6);
    }

    [Fact]
    public void Emergency_tourniquet_skill_loads_and_is_applied()
    {
        CharacterSkillDefinition? skill = TestGameData.Data.Skills.Find(1582749621L);
        Assert.NotNull(skill);
        Assert.Equal("DA_CharacterSkill_FullBodyTourniquet", skill.Name);
        Assert.Null(skill.LevelTag);
        Assert.Equal([GameNames.SkillTags.FullBodyTourniquet], skill.Effect.GrantedTags);
        Assert.Contains(GameNames.SkillTags.FullBodyTourniquet, AppliedSkills.Tags);
        Assert.True(TestGameData.Raid.Skills.Contains(skill));
    }

    [Fact]
    public void Downed_regeneration_heals_stationary_player_to_75_percent_ceiling_without_reviving()
    {
        double[] clock = [Start];
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage with { Lethal = true },
            new RaidInventory(TestGameData.Items, InventoryTests.StandardLoadout()), TestGameData.Data.PlayerDowned, PlayerDownedSettings.Default, () => clock[0]);
        DownedHealthRegeneration regen = new(vitals);
        double ceiling = vitals.DbnoMaxHealth * FullBodyTourniquet.HealToFraction;

        Assert.True(vitals.Down());
        // Drop DBNO health well below 75% (past downing immunity).
        clock[0] = Start + 10;
        vitals.ApplyDamage(new PlayerHit(ArcDamageType.ArmorBypass, vitals.DbnoMaxHealth - 50, ArmorZone.Body));
        double lowHp = vitals.DbnoHealth;
        Assert.True(lowHp < ceiling);

        regen.Advance(clock[0]);
        Assert.True(regen.IsRunning);

        // One period later: healed by 1 HP, bleed-out paused.
        clock[0] += FullBodyTourniquet.PeriodSeconds;
        vitals.Advance(clock[0]);
        regen.Advance(clock[0]);
        Assert.Equal(lowHp + FullBodyTourniquet.HealthPerSecond, vitals.DbnoHealth, 6);
        Assert.True(vitals.IsDbno);

        // Advance far past the time needed to reach 75%.
        clock[0] += 200;
        vitals.Advance(clock[0]);
        regen.Advance(clock[0]);
        Assert.Equal(ceiling, vitals.DbnoHealth, 6);
        Assert.True(vitals.IsDbno);
        Assert.Equal(0, vitals.Health);
        Assert.False(regen.IsRunning);
    }

    [Fact]
    public void Downed_regeneration_pauses_while_crawling_and_resumes_when_stationary()
    {
        double[] clock = [Start];
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage with { Lethal = true },
            new RaidInventory(TestGameData.Items, InventoryTests.StandardLoadout()), TestGameData.Data.PlayerDowned, PlayerDownedSettings.Default, () => clock[0]);
        DownedHealthRegeneration regen = new(vitals);

        Assert.True(vitals.Down());
        clock[0] = Start + 10;
        vitals.ApplyDamage(new PlayerHit(ArcDamageType.ArmorBypass, vitals.DbnoMaxHealth - 60, ArmorZone.Body));
        double startHp = vitals.DbnoHealth;

        regen.Advance(clock[0]);
        Assert.True(regen.IsRunning);

        // Start crawling: regen stops and bleed resumes.
        vitals.SetCrawling(true);
        clock[0] += 2;
        vitals.Advance(clock[0]);
        regen.Advance(clock[0]);
        Assert.False(regen.IsRunning);
        Assert.True(vitals.DbnoHealth < startHp);

        // Stop crawling: regen resumes and heals up.
        double hpAfterCrawl = vitals.DbnoHealth;
        vitals.SetCrawling(false);
        regen.Advance(clock[0]);
        Assert.True(regen.IsRunning);
        clock[0] += 1;
        vitals.Advance(clock[0]);
        regen.Advance(clock[0]);
        Assert.Equal(hpAfterCrawl + FullBodyTourniquet.HealthPerSecond, vitals.DbnoHealth, 6);
    }

    [Fact]
    public void Downed_regeneration_does_not_trigger_when_alive_or_dead()
    {
        double[] clock = [Start];
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage with { Lethal = true },
            new RaidInventory(TestGameData.Items, InventoryTests.StandardLoadout()), TestGameData.Data.PlayerDowned, PlayerDownedSettings.Default, () => clock[0]);
        DownedHealthRegeneration regen = new(vitals);

        regen.Advance(clock[0]);
        Assert.False(regen.IsRunning);

        Assert.True(vitals.Kill());
        clock[0] += 5;
        regen.Advance(clock[0]);
        Assert.False(regen.IsRunning);
        Assert.True(vitals.IsDead);
        Assert.Equal(0, vitals.DbnoHealth);
    }

    [Fact]
    public void Raid_applies_downed_regeneration_only_when_skill_is_equipped()
    {
        ScriptedPlayer withoutSkill = new(loadout: InventoryTests.StandardLoadout());
        withoutSkill.Possess();
        Assert.Null(withoutSkill.Member.DownedRegeneration);

        SkillRank[] skills = [PlayerSkillTests.Highest(PlayerSkillTests.Skill(GameNames.SkillTags.FullBodyTourniquet))];
        ScriptedPlayer withSkill = new(loadout: InventoryTests.StandardLoadout() with { Skills = skills });
        withSkill.Possess();
        Assert.NotNull(withSkill.Member.DownedRegeneration);
    }

    [Fact]
    public void CombineSkills_adds_attached_augment_skills_without_duplicating_tree_skills()
    {
        AugmentDefinition augment = TestGameData.Data.Items.Augments[0];
        const long AttachedId = 1693686894L; // DA_CharacterSkill_HealthRegen1
        const long ExistingId = -468568924L; // DA_CharacterSkill_HealthRegen2

        Dictionary<long, AugmentDefinition> augments = new()
        {
            [augment.AssetId] = augment with { AttachedSkillAssetIds = [AttachedId, ExistingId] },
        };

        PlayerLoadout loadout = InventoryTests.StandardLoadout(augmentAssetId: augment.AssetId) with
        {
            Skills = [new SkillRank(ExistingId, 1)],
        };
        IReadOnlyList<SkillRank> combined = RaidPlayer.CombineSkills(loadout, TestGameData.Items.Definitions, augments);

        Assert.Equal(2, combined.Count);
        Assert.Contains(new SkillRank(ExistingId, 1), combined);
        Assert.Contains(new SkillRank(AttachedId, 1), combined);

        PlayerLoadout noAugment = InventoryTests.StandardLoadout() with { Skills = [new SkillRank(ExistingId, 1)] };
        Assert.Same(noAugment.Skills, RaidPlayer.CombineSkills(noAugment, TestGameData.Items.Definitions, augments));
    }

    [Fact]
    public void Anti_tick_field_skill_loads_and_is_applied()
    {
        CharacterSkillDefinition? skill = TestGameData.Data.Skills.Find(888005088L);
        Assert.NotNull(skill);
        Assert.Equal("DA_CharacterSkill_AntiTickField", skill.Name);
        Assert.Null(skill.LevelTag);
        Assert.Equal([GameNames.SkillTags.AutomaticTickDetach], skill.Effect.GrantedTags);
        Assert.Contains(GameNames.SkillTags.AutomaticTickDetach, AppliedSkills.Tags);
        Assert.True(TestGameData.Raid.Skills.Contains(skill));
    }

    [Fact]
    public void Anti_tick_field_detaches_grabbers_after_delay_and_grants_release_immunity()
    {
        double[] clock = [Start];
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage with { Lethal = true },
            new RaidInventory(TestGameData.Items, InventoryTests.StandardLoadout()), TestGameData.Data.PlayerDowned, PlayerDownedSettings.Default, () => clock[0]);
        PlayerGrabs grabs = new(vitals, TestGameData.Raid.AugmentSkills.AntiTickDetachDelaySeconds);

        Assert.True(grabs.Grab(1, Start));
        Assert.True(grabs.Grab(2, Start + 0.1));
        Assert.Equal(GrabbedPhase.Held, grabs.PhaseAt(Start + 0.1));

        grabs.Advance(Start + TestGameData.Raid.AugmentSkills.AntiTickDetachDelaySeconds - 0.01);
        Assert.Equal(GrabbedPhase.Held, grabs.PhaseAt(Start + TestGameData.Raid.AugmentSkills.AntiTickDetachDelaySeconds - 0.01));

        double detachAt = Start + TestGameData.Raid.AugmentSkills.AntiTickDetachDelaySeconds;
        grabs.Advance(detachAt);
        Assert.Equal(GrabbedPhase.Released, grabs.PhaseAt(detachAt));
        Assert.False(grabs.HeldBy(1));
        Assert.False(grabs.HeldBy(2));
        Assert.False(grabs.Grab(3, detachAt + 0.1));
    }

    [Fact]
    public void Grabs_do_not_auto_detach_without_anti_tick_field()
    {
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage with { Lethal = true },
            new RaidInventory(TestGameData.Items, InventoryTests.StandardLoadout()), TestGameData.Data.PlayerDowned, PlayerDownedSettings.Default, () => Start);
        PlayerGrabs grabs = new(vitals);

        Assert.True(grabs.Grab(1, Start));
        grabs.Advance(Start + 10);
        Assert.Equal(GrabbedPhase.Held, grabs.PhaseAt(Start + 10));
        Assert.True(grabs.HeldBy(1));
    }

    [Fact]
    public void Raid_applies_anti_tick_field_only_when_skill_is_equipped()
    {
        ScriptedPlayer withoutSkill = new(loadout: InventoryTests.StandardLoadout());
        withoutSkill.Possess();
        (_, double atWithout) = withoutSkill.Settle(30, 100);
        double worldAtWithout = withoutSkill.Raid.WorldSeconds(atWithout);
        Assert.True(withoutSkill.Member.Grabs.Grab(1, worldAtWithout));
        withoutSkill.Raid.Tick(atWithout + TestGameData.Raid.AugmentSkills.AntiTickDetachDelaySeconds + 1);
        Assert.Equal(GrabbedPhase.Held, withoutSkill.Member.Grabs.PhaseAt(withoutSkill.Raid.WorldSeconds(atWithout + TestGameData.Raid.AugmentSkills.AntiTickDetachDelaySeconds + 1)));

        SkillRank[] skills = [PlayerSkillTests.Highest(PlayerSkillTests.Skill(GameNames.SkillTags.AutomaticTickDetach))];
        ScriptedPlayer withSkill = new(loadout: InventoryTests.StandardLoadout() with { Skills = skills });
        withSkill.Possess();
        (_, double atWith) = withSkill.Settle(30, 100);
        double worldAt = withSkill.Raid.WorldSeconds(atWith);
        Assert.True(withSkill.Member.Grabs.Grab(1, worldAt));
        withSkill.Raid.Tick(atWith + TestGameData.Raid.AugmentSkills.AntiTickDetachDelaySeconds + 0.05);
        Assert.NotEqual(GrabbedPhase.Held, withSkill.Member.Grabs.PhaseAt(withSkill.Raid.WorldSeconds(atWith + TestGameData.Raid.AugmentSkills.AntiTickDetachDelaySeconds + 0.05)));
    }

    [Fact]
    public void Emergency_adrenaline_skill_loads_and_is_applied()
    {
        CharacterSkillDefinition? skill = TestGameData.Data.Skills.Find(1105715491L);
        Assert.NotNull(skill);
        Assert.Equal("DA_CharacterSkill_EmergencyADDS", skill.Name);
        Assert.Null(skill.LevelTag);
        Assert.Equal([GameNames.SkillTags.ArmorBreakAdrenalineShot], skill.Effect.GrantedTags);
        Assert.Contains(GameNames.SkillTags.ArmorBreakAdrenalineShot, AppliedSkills.Tags);
        Assert.True(TestGameData.Raid.Skills.Contains(skill));
    }

    [Fact]
    public void Shield_break_boost_triggers_on_break_and_respects_cooldown()
    {
        double[] clock = [Start];
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage with { Lethal = true },
            new RaidInventory(TestGameData.Items, ShieldTests.WithShield()), TestGameData.Data.PlayerDowned, PlayerDownedSettings.Default, () => clock[0]);
        AugmentSkillRules rules = new(1, 25.5, 5, 15, 3, 3.1, 15, 0.1, 150, 45);
        ShieldBreakStaminaBoost boost = new(vitals, rules);

        // Non-breaking hit does not trigger.
        PlayerDamageOutcome chip = vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, 1, ArmorZone.Body));
        Assert.False(chip.ShieldBroke);
        Assert.Equal(0, boost.Take(Start));

        // The first break gives a little at once and the rest over the next seconds.
        double fullShield = vitals.Shield.MaxHealth;
        PlayerDamageOutcome firstBreak = vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, fullShield, ArmorZone.Body));
        Assert.True(firstBreak.ShieldBroke);
        Assert.Equal(0.5f, boost.Take(Start), 1e-4f);
        Assert.Equal(0, boost.Take(Start + 0.05));
        Assert.Equal(5, boost.Take(Start + 1), 1e-4f);
        Assert.Equal(20, boost.Take(Start + 10), 1e-4f);
        Assert.Equal(0, boost.Take(Start + 11));

        // Second break during cooldown is ignored.
        vitals.Heal(vitals.MaxHealth);
        Assert.True(vitals.SetShieldHealth(fullShield));
        clock[0] = Start + rules.EmergencyAdrenalineCooldownSeconds - 0.1;
        Assert.True(vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, fullShield, ArmorZone.Body)).ShieldBroke);
        Assert.Equal(0, boost.Take(clock[0]));

        // Break after cooldown fires again.
        vitals.Heal(vitals.MaxHealth);
        Assert.True(vitals.SetShieldHealth(fullShield));
        clock[0] = Start + rules.EmergencyAdrenalineCooldownSeconds;
        Assert.True(vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, fullShield, ArmorZone.Body)).ShieldBroke);
        Assert.True(boost.Take(clock[0]) > 0);

        // Going down ends it.
        Assert.True(vitals.Down());
        Assert.Equal(0, boost.Take(clock[0] + 5));
    }

    [Fact]
    public void Shield_break_boost_is_skipped_and_stays_ready_when_blocked()
    {
        double[] clock = [Start];
        bool[] fumes = [true];
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage with { Lethal = true },
            new RaidInventory(TestGameData.Items, ShieldTests.WithShield()), TestGameData.Data.PlayerDowned, PlayerDownedSettings.Default, () => clock[0]);
        ShieldBreakStaminaBoost boost = new(vitals, TestGameData.Raid.AugmentSkills, () => fumes[0]);

        double fullShield = vitals.Shield.MaxHealth;
        Assert.True(vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, fullShield, ArmorZone.Body)).ShieldBroke);
        Assert.Equal(0, boost.Take(Start));

        // Once unblocked, the very next break fires immediately without cooldown.
        fumes[0] = false;
        vitals.Heal(vitals.MaxHealth);
        Assert.True(vitals.SetShieldHealth(fullShield));
        clock[0] = Start + 1;
        Assert.True(vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, fullShield, ArmorZone.Body)).ShieldBroke);
        Assert.True(boost.Take(clock[0]) > 0);
    }

    [Fact]
    public void Raid_applies_emergency_adrenaline_only_when_skill_is_equipped()
    {
        ScriptedPlayer withoutSkill = new(loadout: InventoryTests.StandardLoadout());
        withoutSkill.Possess();
        Assert.Null(withoutSkill.Member.ShieldBreakBoost);

        SkillRank[] skills = [PlayerSkillTests.Highest(PlayerSkillTests.Skill(GameNames.SkillTags.ArmorBreakAdrenalineShot))];
        ScriptedPlayer withSkill = new(loadout: InventoryTests.StandardLoadout() with { Skills = skills });
        withSkill.Possess();
        Assert.NotNull(withSkill.Member.ShieldBreakBoost);
    }

    [Fact]
    public void Quickdraw_skill_loads_and_is_applied()
    {
        CharacterSkillDefinition? skill = TestGameData.Data.Skills.Find(-1803869487L);
        Assert.NotNull(skill);
        Assert.Equal("DA_CharacterSkill_Quickdraw", skill.Name);
        Assert.Null(skill.LevelTag);
        Assert.Equal([GameNames.SkillTags.Quickdraw], skill.Effect.GrantedTags);
        Assert.Contains(GameNames.SkillTags.Quickdraw, AppliedSkills.Tags);
        Assert.True(TestGameData.Raid.Skills.Contains(skill));
    }

    [Theory]
    [InlineData("DA_Item_Pistol_01", true)]
    [InlineData("DA_Item_HandCannon_SingleAction_01", true)]
    [InlineData("DA_Item_BattleRifle_BreachAction_01", false)]
    public void Quickdraw_applies_only_to_pistol_and_hand_cannon_equip_time(string weaponName, bool expectsQuickdraw)
    {
        ItemDefinition gun = TestGameData.Data.Items.ByTechnicalName[weaponName];
        long assetId = gun.QualityAssetIds.Count > 0 ? gun.QualityAssetIds[0] : gun.AssetId;

        RaidWeapons normal = new(new RaidInventory(TestGameData.Items, WeaponTests.WithWeapons(weapon: assetId)), TestGameData.Data);
        RaidWeapons quickdraw = new(new RaidInventory(TestGameData.Items, WeaponTests.WithWeapons(weapon: assetId)), TestGameData.Data)
        {
            EquipTimeMultiplier = RaidWeapons.DefaultQuickdrawEquipMultiplier,
        };

        ulong normalEquip = ReadField(normal, WeaponProtocol.WeaponEquipTimeField);
        ulong quickdrawEquip = ReadField(quickdraw, WeaponProtocol.WeaponEquipTimeField);
        if (expectsQuickdraw)
        {
            Assert.True(quickdrawEquip < normalEquip);
            Assert.Equal((ulong)Math.Round(normalEquip * RaidWeapons.DefaultQuickdrawEquipMultiplier), quickdrawEquip);
        }
        else
        {
            Assert.Equal(normalEquip, quickdrawEquip);
        }

        Assert.Equal(
            ReadField(normal, WeaponProtocol.WeaponOffhandEquipTimeField),
            ReadField(quickdraw, WeaponProtocol.WeaponOffhandEquipTimeField));
        Assert.Equal(
            ReadField(normal, WeaponProtocol.WeaponUnequipTimeField),
            ReadField(quickdraw, WeaponProtocol.WeaponUnequipTimeField));
        return;

        ulong ReadField(RaidWeapons weapons, int field)
        {
            weapons.Apply(new WeaponInput(30, 0, 0, 0));
            PendulumVariable node = weapons.Variables(30).Single(item => item.Slot == WeaponProtocol.FirstWeaponSlot);
            byte[] bytes = PendulumCodec.Default.Value(node.DescriptorId, node.Values);
            return PendulumCodec.Integer(PendulumRegistry.Descriptors[node.DescriptorId].Fields[field], bytes);
        }
    }

    [Fact]
    public void Raid_applies_quickdraw_only_when_skill_is_equipped()
    {
        ScriptedPlayer withoutSkill = new(loadout: InventoryTests.StandardLoadout());
        withoutSkill.Possess();
        Assert.Equal(1, withoutSkill.Member.Weapons.EquipTimeMultiplier);

        SkillRank[] skills = [PlayerSkillTests.Highest(PlayerSkillTests.Skill(GameNames.SkillTags.Quickdraw))];
        ScriptedPlayer withSkill = new(loadout: InventoryTests.StandardLoadout() with { Skills = skills });
        withSkill.Possess();
        Assert.Equal(RaidWeapons.DefaultQuickdrawEquipMultiplier, withSkill.Member.Weapons.EquipTimeMultiplier);
    }

    [Fact]
    public void Emergency_smoke_skill_loads_and_is_applied()
    {
        CharacterSkillDefinition? skill = TestGameData.Data.Skills.Find(-726496223L);
        Assert.NotNull(skill);
        Assert.Equal("DA_CharacterSkill_EmergencySmoke", skill.Name);
        Assert.Null(skill.LevelTag);
        Assert.Equal([GameNames.SkillTags.EmergencySmoke], skill.Effect.GrantedTags);
        Assert.Contains(GameNames.SkillTags.EmergencySmoke, AppliedSkills.Tags);
        Assert.True(TestGameData.Raid.Skills.Contains(skill));
    }

    [Fact]
    public void Revival_top_up_skill_loads_and_is_applied()
    {
        CharacterSkillDefinition? skill = TestGameData.Data.Skills.Find(157122774L);
        Assert.NotNull(skill);
        Assert.Equal("DA_CharacterSkill_RevivalTopUp", skill.Name);
        Assert.Null(skill.LevelTag);
        Assert.Equal([GameNames.SkillTags.RevivalTopUp], skill.Effect.GrantedTags);
        Assert.Contains(GameNames.SkillTags.RevivalTopUp, AppliedSkills.Tags);
        Assert.True(TestGameData.Raid.Skills.Contains(skill));
    }

    [Fact]
    public void Emergency_smoke_spreads_a_smoke_cloud_on_shield_break_in_raid()
    {
        SkillRank[] skills = [PlayerSkillTests.Highest(PlayerSkillTests.Skill(GameNames.SkillTags.EmergencySmoke))];
        ScriptedPlayer session = new(loadout: ShieldTests.WithShield() with { Skills = skills });
        session.Possess();
        (_, double at) = session.Settle(30, 100);

        Assert.NotNull(session.Member.ShieldBreakSmoke);
        Assert.Empty(session.Raid.Gas.Live);

        session.Raid.Tick(at);
        session.Member.Vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, 200, ArmorZone.Body));
        Assert.True(session.Member.Vitals.Shield.Health <= 0);

        session.Raid.Tick(at + 0.05);
        Ares.Raid.World.Actors.RaidGasCloud cloud = Assert.Single(session.Raid.Gas.Live);
        Assert.Equal(Ares.Structs.Game.World.GasClouds.EmergencySmoke, cloud.Kind);
        Assert.Equal(6, cloud.Kind.Seconds);
        Assert.Null(cloud.Kind.Effect);
    }

    [Fact]
    public void Revival_healing_cloud_restores_45_hp_over_3s_with_45s_cooldown_at_fixed_position()
    {
        double[] clock = [Start];
        Vector3D origin = new(1000, 2000, 50);
        Vector3D[] position = [origin];
        PlayerVitals target = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage with { Lethal = true },
            new RaidInventory(TestGameData.Items, InventoryTests.StandardLoadout()), TestGameData.Data.PlayerDowned, PlayerDownedSettings.Default, () => clock[0]);
        AugmentSkillRules rules = new(1, 25.5, 5, 15, 3, 3.1, 15, 0.1, 150, 45);
        RevivalHealingCloud cloud = new(rules);

        Assert.True(target.Down());
        Assert.True(target.DefibRevive(30));
        Assert.True(cloud.Trigger(target, Start, origin, () => position[0]));
        Assert.True(cloud.IsActive);
        Assert.Equal(origin, cloud.Center);
        Assert.Equal(rules.RevivalTopUpMaxEffectDurationSeconds, cloud.TakeEffectDuration());
        Assert.Null(cloud.TakeEffectDuration());

        cloud.Advance(Start + 0.05);
        Assert.Equal(30, target.Health, 6);

        cloud.Advance(Start + 0.1);
        Assert.Equal(31.5, target.Health, 6);

        cloud.Advance(Start + 1.0);
        Assert.Equal(45, target.Health, 6);

        cloud.Advance(Start + 3.0);
        Assert.Equal(75, target.Health, 6);
        Assert.False(cloud.IsActive);

        // Second revive during the 45 s cooldown does not deploy a cloud.
        Assert.True(target.Down());
        Assert.True(target.DefibRevive(30));
        Assert.False(cloud.Trigger(target, Start + 44.9, origin, () => position[0]));
        Assert.False(cloud.IsActive);
        Assert.Null(cloud.TakeEffectDuration());

        // Revive at 45 s deploys a cloud fixed at its spawn location (does not follow player outside 150 cm).
        Assert.True(cloud.Trigger(target, Start + 45.0, origin, () => position[0]));
        Assert.True(cloud.IsActive);
        position[0] = origin with { X = origin.X + 151 };
        cloud.Advance(Start + 46.0);
        Assert.Equal(30, target.Health, 6);
        Assert.True(cloud.IsActive);

        // Stepping back inside the 150 cm cloud resumes healing for the remaining ticks (20 ticks x 1.5 = 30 HP).
        position[0] = origin with { X = origin.X + 149 };
        cloud.Advance(Start + 48.0);
        Assert.Equal(60, target.Health, 6);
        Assert.False(cloud.IsActive);

        // Going down ends an active cloud early.
        Assert.True(target.Down());
        Assert.True(target.DefibRevive(30));
        Assert.True(cloud.Trigger(target, Start + 90.0, origin, () => origin));
        Assert.True(cloud.IsActive);
        Assert.True(target.Down());
        cloud.Advance(Start + 90.1);
        Assert.False(cloud.IsActive);
    }

    [Fact]
    public void Raid_applies_revival_top_up_only_when_equipped()
    {
        ScriptedPlayer withoutSkill = new(loadout: InventoryTests.StandardLoadout());
        withoutSkill.Possess();
        Assert.Null(withoutSkill.Member.RevivalCloud);

        SkillRank[] skills = [PlayerSkillTests.Highest(PlayerSkillTests.Skill(GameNames.SkillTags.RevivalTopUp))];
        ScriptedPlayer withSkill = new(loadout: InventoryTests.StandardLoadout() with { Skills = skills });
        withSkill.Possess();
        Assert.NotNull(withSkill.Member.RevivalCloud);
    }
}
