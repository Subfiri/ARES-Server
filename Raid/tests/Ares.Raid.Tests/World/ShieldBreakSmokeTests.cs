using Ares.Common.Game.Players;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

public sealed class ShieldBreakSmokeTests
{
    [Fact]
    public void Triggers_on_shield_break_respecting_cooldown()
    {
        double[] clock = [10];
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage with { Lethal = true },
            new RaidInventory(TestGameData.Items, ShieldTests.WithShield()), TestGameData.Data.PlayerDowned, PlayerDownedSettings.Default, () => clock[0]);
        ShieldBreakSmoke smoke = new(vitals, new AugmentSkillRules(1, 1, 1, 1, EmergencySmokeCooldownSeconds: 5, 1, 1, 1, 1, 1, 1));

        Assert.False(smoke.Take());

        // Non-breaking hit does not trigger.
        PlayerDamageOutcome chip = vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, 1, ArmorZone.Body));
        Assert.False(chip.ShieldBroke);
        Assert.False(smoke.Take());

        // Breaking the shield fires once and consumes the trigger.
        double fullShield = vitals.Shield.MaxHealth;
        PlayerDamageOutcome firstBreak = vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, fullShield, ArmorZone.Body));
        Assert.True(firstBreak.ShieldBroke);
        Assert.True(smoke.Take());
        Assert.False(smoke.Take());

        // Second break during cooldown is ignored.
        vitals.Heal(vitals.MaxHealth);
        Assert.True(vitals.SetShieldHealth(fullShield));
        clock[0] = 14.9;
        Assert.True(vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, fullShield, ArmorZone.Body)).ShieldBroke);
        Assert.False(smoke.Take());

        // Break after cooldown fires again.
        vitals.Heal(vitals.MaxHealth);
        Assert.True(vitals.SetShieldHealth(fullShield));
        clock[0] = 15;
        Assert.True(vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, fullShield, ArmorZone.Body)).ShieldBroke);
        Assert.True(smoke.Take());
    }

    [Fact]
    public void Triggers_when_the_breaking_hit_downs_or_kills_the_player()
    {
        double[] clock = [10];
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage with { Lethal = true },
            new RaidInventory(TestGameData.Items, ShieldTests.WithShield()), TestGameData.Data.PlayerDowned, PlayerDownedSettings.Default, () => clock[0]);
        ShieldBreakSmoke smoke = new(vitals, new AugmentSkillRules(1, 1, 1, 1, EmergencySmokeCooldownSeconds: 5, 1, 1, 1, 1, 1, 1));

        PlayerDamageOutcome lethalBreak = vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, 1000, ArmorZone.Body));
        Assert.True(lethalBreak.ShieldBroke);
        Assert.True(vitals.IsDead || vitals.IsDbno);
        Assert.True(smoke.Take());
    }
}
