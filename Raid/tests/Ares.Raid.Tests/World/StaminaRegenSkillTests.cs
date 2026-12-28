using Ares.Common.Game.Players;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Skills;

namespace Ares.Raid.Tests.World;

/// <summary>Stamina regeneration multiplier skill that boosts recharge while a heal over time is running (Good As New).</summary>
public sealed class StaminaRegenSkillTests
{
    [Fact]
    public void Good_as_new_loads_and_is_applied()
    {
        CharacterSkillDefinition skill = PlayerSkillTests.Skill(GameNames.SkillTags.HealingStaminaRegenMultiplier);
        Assert.Equal(GameNames.SkillTags.HealingStaminaRegenMultiplier, skill.LevelTag);
        Assert.Equal(1.25, skill.LevelValues[^1], 5);
        Assert.Contains(GameNames.SkillTags.HealingStaminaRegenMultiplier, AppliedSkills.Tags);
        Assert.True(TestGameData.Raid.Skills.Contains(skill));
    }

    [Fact]
    public void StaminaRechargeMultiplier_applies_good_as_new_only_while_healing()
    {
        CharacterSkills none = new(TestGameData.Data, TestGameData.Raid.Skills, []);
        Assert.Equal(1, SkilledCharacter.StaminaRechargeMultiplier(none, healing: true));

        CharacterSkillDefinition skill = PlayerSkillTests.Skill(GameNames.SkillTags.HealingStaminaRegenMultiplier);
        CharacterSkills equipped = new(TestGameData.Data, TestGameData.Raid.Skills, [PlayerSkillTests.Highest(skill)]);
        Assert.Equal(1, SkilledCharacter.StaminaRechargeMultiplier(equipped, healing: false));
        Assert.Equal(skill.LevelValues[^1], SkilledCharacter.StaminaRechargeMultiplier(equipped, healing: true), 5);
    }

    [Fact]
    public void Good_as_new_raises_recharge_rate_while_heal_over_time_runs()
    {
        CharacterSkillDefinition skill = PlayerSkillTests.Skill(GameNames.SkillTags.HealingStaminaRegenMultiplier);
        double expectedMultiplier = skill.LevelValues[^1];
        HealingItemDefinition bandage = TestGameData.Data.Items.HealingItems
            .First(item => item is { Kind: HealingEffectKind.Health, OverTime: true });

        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout() with { Skills = [PlayerSkillTests.Highest(skill)] });
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);

        const double baseRate = StaminaParameters.StillRechargeRate;
        Assert.Equal(baseRate, session.Channels.SimulatedCharacter!.Value.Stamina.RechargeRate, 3);

        session.Member.Vitals.ApplyDamage(new PlayerHit(ArcDamageType.ArmorBypass, 40, ArmorZone.Body));
        CompletedUse use = new(bandage, Guid.NewGuid(), frame);
        session.Member.Healing.Complete(use, session.Raid.WorldSeconds(at), DateTime.UtcNow);
        Assert.NotEmpty(session.Member.Healing.HealsOverTime);

        session.Service(at);
        session.Input(frame, frame + 3, position: session.Member.Spawn.Location);
        session.Service(at + 0.1);
        Assert.Equal(baseRate * expectedMultiplier, session.Channels.SimulatedCharacter!.Value.Stamina.RechargeRate, 3);
    }
}
