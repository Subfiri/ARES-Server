using Ares.Common.Game.Players;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Journeys;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;

namespace Ares.Raid.Tests.World;

/// <summary>The items that restore stamina (the Adrenaline Shot and fruit).</summary>
public sealed class StaminaItemTests
{
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Hold = Allowed | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Press = Hold | (1UL << WeaponProtocol.FirePressedBit);

    // The item is drawn by this frame; the use starts on it.
    private const uint Start = 76;

    private const float AtOnce = 150;
    private const float EveryPeriod = 0.5f;
    private const int Periods = 101;

    [Fact]
    public void A_use_gives_stamina_at_once_and_every_period_until_its_effect_ends()
    {
        (_, PlayerHealing healing, PlayerHealingLog log) = PlayerHealingTests.Healing(InventoryTests.StandardLoadout());
        Use(healing, 100);

        Assert.Equal(AtOnce + EveryPeriod, healing.TakeStamina());
        Assert.Equal(0, healing.TakeStamina());
        StaminaOverTimeRun run = Assert.Single(healing.StaminaOverTime);
        Assert.Equal((Periods, 1, 100U), (run.Executions, run.Executed, run.StartFrame));

        healing.Advance(100 + PlayerHealingTests.Frames(1));
        Assert.Equal(10 * EveryPeriod, healing.TakeStamina(), EveryPeriod);
        healing.Advance(100 + PlayerHealingTests.Frames(9.5));
        Assert.Single(healing.StaminaOverTime);
        healing.Advance(100 + PlayerHealingTests.Frames(20));
        Assert.Empty(healing.StaminaOverTime);
        Assert.Equal((Periods, Periods), (run.Executed, run.Executions));
        healing.TakeStamina();
        healing.Advance(100 + PlayerHealingTests.Frames(30));
        Assert.Equal(0, healing.TakeStamina());
        Assert.Collection(log.Events,
            used => Assert.StartsWith("player 7 used DA_Item_Test (stamina over time): applied 150 ", used),
            ended => Assert.StartsWith("player 7 stamina over time of DA_Item_Test ended (done): applied 50.5 in 101 steps ", ended));
    }

    [Fact]
    public void Two_uses_run_side_by_side_and_damage_ends_neither()
    {
        (PlayerVitals vitals, PlayerHealing healing, _) = PlayerHealingTests.Healing(InventoryTests.StandardLoadout());
        Use(healing, 100);
        Use(healing, 100 + PlayerHealingTests.Frames(5));
        vitals.ApplyDamage(new PlayerHit(ArcDamageType.Thermal, 5, ArmorZone.Body));

        Assert.Equal(2, healing.StaminaOverTime.Count);
        healing.Advance(100 + PlayerHealingTests.Frames(11));
        Assert.Single(healing.StaminaOverTime);
        healing.Advance(100 + PlayerHealingTests.Frames(16));
        Assert.Empty(healing.StaminaOverTime);
        Assert.Equal(2 * (AtOnce + (Periods * EveryPeriod)), healing.TakeStamina(), 1e-3f);
    }

    [Fact]
    public void An_effect_that_does_not_run_as_it_is_applied_gives_stamina_one_period_later()
    {
        (_, PlayerHealing healing, _) = PlayerHealingTests.Healing(InventoryTests.StandardLoadout());
        HealingItemDefinition item = Shot(false);
        healing.Complete(new CompletedUse(item, Guid.Empty, 100), 10, default);

        Assert.Equal(AtOnce, healing.TakeStamina());
        Assert.Equal(Periods - 1, Assert.Single(healing.StaminaOverTime).Executions);
        healing.Advance(100 + PlayerHealingTests.Frames(0.15));
        Assert.Equal(EveryPeriod, healing.TakeStamina());
    }

    [Fact]
    public void Going_down_ends_the_stamina_and_what_was_not_taken_yet_is_gone()
    {
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage, new RaidInventory(TestGameData.Items, InventoryTests.StandardLoadout()),
            TestGameData.Data.PlayerDowned);
        PlayerHealingLog log = new();
        PlayerHealing healing = new(7, vitals, TestGameData.Data.Items, log);
        Use(healing, 100);
        Assert.True(vitals.Down());

        Assert.Empty(healing.StaminaOverTime);
        Assert.Equal(0, healing.TakeStamina());
        Assert.Contains("ended (downed)", log.Events[^1], StringComparison.Ordinal);
    }

    /// <summary>A new client counts its frames from anywhere: the stamina goes on where it was, neither stuck nor all at once.</summary>
    [Theory]
    [InlineData(5U)]
    [InlineData(9000U)]
    public void The_stamina_goes_on_where_it_was_when_the_player_connects_again(uint from)
    {
        (_, PlayerHealing healing, _) = PlayerHealingTests.Healing(InventoryTests.StandardLoadout());
        Use(healing, 500);
        healing.Advance(500 + PlayerHealingTests.Frames(2.5));
        StaminaOverTimeRun run = Assert.Single(healing.StaminaOverTime);
        int before = run.Executed;
        Assert.InRange(before, 25, 26);

        healing.Rebase();
        healing.Advance(from);
        Assert.Equal(before, run.Executed);
        healing.Advance(from + PlayerHealingTests.Frames(1));
        Assert.InRange(run.Executed, before + 9, before + 11);
    }

    [Fact]
    public void The_games_item_is_drawn_held_and_used_up_in_a_raid_and_fills_the_stamina()
    {
        HealingItemDefinition? item = TestGameData.Data.Items.HealingItems.FirstOrDefault(candidate => candidate.Kind == HealingEffectKind.Stamina);
        Assert.SkipWhen(item is null, "The game data was extracted before it held the items that restore stamina.");
        Assert.Equal((AtOnce, true, 10.0, 1.0, false, true), (item.Amount, item.OverTime, item.Duration, item.HoldDuration, item.StopWhenAtMax, item.BlockUseWhileStaminaRechargeBlocked));

        (ScriptedPlayer session, Guid id, ulong itemObject) = PlayerHealingTests.Session(item);
        double now = PlayerHealingTests.Draw(session, itemObject);
        uint completion = Start + PlayerHealingTests.Frames(item.HoldDuration);
        // Gas leaves the raider short of stamina, without a run on fumes.
        session.Member.Gas.Breathe(session.Raid.WorldSeconds(now));
        now = PlayerHealingTests.Run(session, Start, completion, now, 1, latest => latest == Start ? Press : Hold);
        Assert.Equal(new ItemUseState(id, true, null), session.Member.Weapons.UseState);
        StaminaState before = session.Channels.SimulatedCharacter!.Value.Stamina;
        Assert.InRange(before.Stamina, 0, before.Maximum - 10);

        now = PlayerHealingTests.Run(session, completion + 1, completion + 5, now, 1, _ => Allowed);
        Assert.Equal(new ItemUseState(id, false, ItemEndUseReason.Finished), session.Member.Weapons.UseState);
        Assert.Equal(before.Maximum, session.Channels.SimulatedCharacter!.Value.Stamina.Stamina);
        Assert.Equal(2, session.Member.Inventory.Containers[session.Member.Inventory.Belt].Items[0]!.Amount);

        // The effect that lasts follows those of the spawn-in and the gas in the active effect keys.
        StaminaOverTimeRun run = Assert.Single(session.Member.Healing.StaminaOverTime);
        ulong effect = PlayerHealingTests.EffectDefault(session, WorldState.EffectClass(run.Effect.EffectClass));
        (_, ActiveEffectKeys afterAdd, int[] ids) = Assert.Single(Enumerable.Range(1, 6).Select(changes => new ActiveEffectKeys(ActiveEffectKeys.Initial.Key + changes, true, 2))
            .Select(keys => session.Raid.State.SelfEffectsAdded(session.Player, [new SelfEffect(effect, 10, (float)run.Effect.Period)], run.StartedAt, keys)),
            entry => PlayerHealingTests.Count(session, entry.Content) == 1);

        PlayerHealingTests.Run(session, completion + 8, completion + PlayerHealingTests.Frames(10) + 9, now, 3, _ => Allowed);
        Assert.Empty(session.Member.Healing.StaminaOverTime);
        Assert.Equal(1, PlayerHealingTests.Count(session, session.Raid.State.EffectsRemoved(session.Player, ids, afterAdd).Content));
    }

    [Theory]
    [InlineData("DA_Item_Consumable_Apricot")]
    [InlineData("DA_Item_Consumable_Lemon")]
    [InlineData("DA_Item_Consumable_Olives")]
    [InlineData("DA_Item_Consumable_PricklyPear")]
    public void A_fruit_is_eaten_in_a_raid_and_gives_its_stamina_at_once(string name)
    {
        HealingItemDefinition item = Fruit(name);
        (ScriptedPlayer eats, Guid id, float fed) = Gassed(item, Hold);
        (ScriptedPlayer waits, _, float hungry) = Gassed(item, Allowed);

        Assert.Equal(new ItemUseState(id, false, ItemEndUseReason.Finished), eats.Member.Weapons.UseState);
        Assert.Equal((2, 3), (Left(eats), Left(waits)));
        Assert.Equal(item.Amount, fed - hungry, 1e-3);
        Assert.Empty(eats.Member.Healing.StaminaOverTime);
    }

    // A raider in gas, which leaves them short of stamina, with these controls for as long as a use takes: what is left of it afterwards.
    private static (ScriptedPlayer Session, Guid Id, float Stamina) Gassed(HealingItemDefinition item, ulong controls)
    {
        (ScriptedPlayer session, Guid id, ulong itemObject) = PlayerHealingTests.Session(item);
        double now = PlayerHealingTests.Draw(session, itemObject);
        session.Member.Gas.Breathe(session.Raid.WorldSeconds(now));
        // It is not used with full stamina: the gas takes some first.
        const uint Pressed = Start + 10;
        uint completion = Pressed + PlayerHealingTests.Frames(item.HoldDuration);
        now = PlayerHealingTests.Run(session, Start, Pressed - 1, now, 1, _ => Allowed);
        now = PlayerHealingTests.Run(session, Pressed, completion, now, 1, latest => latest == Pressed && controls == Hold ? Press : controls);
        PlayerHealingTests.Run(session, completion + 1, completion + 5, now, 1, _ => Allowed);
        return (session, id, session.Channels.SimulatedCharacter!.Value.Stamina.Stamina);
    }

    [Fact]
    public void A_fruit_is_not_eaten_with_full_stamina()
    {
        HealingItemDefinition item = Fruit("DA_Item_Consumable_Apricot");
        (ScriptedPlayer session, _, ulong itemObject) = PlayerHealingTests.Session(item);
        double now = PlayerHealingTests.Draw(session, itemObject);
        PlayerHealingTests.Run(session, Start, Start + PlayerHealingTests.Frames(item.HoldDuration) + 5, now, 1, latest => latest == Start ? Press : Hold);

        Assert.Null(session.Member.Weapons.UseState);
        Assert.Equal(3, Left(session));
    }

    [Fact]
    public void Fruit_mix_is_eaten_in_a_raid_and_heals_too()
    {
        HealingItemDefinition item = Fruit("DA_Item_Consumable_FruitMix");
        ScriptedPlayer session = UsedAt(item, 50);

        Assert.Equal(50 + item.Health, session.Member.Vitals.Health);
        Assert.Equal(2, Left(session));
        Assert.Empty(session.Raid.PlayerDamage.Events);
        Assert.Contains("used DA_Item_Consumable_FruitMix (stamina): applied 50 health 50 -> 75 ", Assert.Single(session.Raid.HealingLog.Events), StringComparison.Ordinal);
    }

    [Fact]
    public void Expired_pasta_is_eaten_in_a_raid_and_heals_at_once()
    {
        HealingItemDefinition item = Fruit("DA_Item_Salvage_Mat_Junk_2");
        ScriptedPlayer session = UsedAt(item, 50);

        Assert.True(item.Amount > 0);
        Assert.Equal(50 + item.Amount, session.Member.Vitals.Health);
        Assert.Equal(2, Left(session));
        Assert.Empty(session.Member.Healing.StaminaOverTime);
        Assert.StartsWith("player ", Assert.Single(session.Raid.HealingLog.Events), StringComparison.Ordinal);
    }

    [Fact]
    public void Agave_juice_costs_health_past_the_shield_and_gives_stamina_for_a_while()
    {
        HealingItemDefinition item = Fruit("DA_Item_Consumable_AgaveJuice");
        ScriptedPlayer session = UsedAt(item, 50);

        Assert.Equal(50 - item.Damage, session.Member.Vitals.Health);
        Assert.Equal(session.Member.Vitals.Shield.MaxHealth, session.Member.Vitals.Shield.Health);
        Assert.Equal(2, Left(session));
        Assert.Equal((item.Duration, 63), Assert.Single(session.Member.Healing.StaminaOverTime.Select(run => (run.Duration, run.Executions))));
        Assert.Contains("hit by DA_Item_Consumable_AgaveJuice", Assert.Single(session.Raid.PlayerDamage.Events), StringComparison.Ordinal);
    }

    [Fact]
    public void Agave_juice_downs_a_raider_with_too_little_health_left()
    {
        HealingItemDefinition item = Fruit("DA_Item_Consumable_AgaveJuice");
        ScriptedPlayer session = UsedAt(item, item.Damage - 1);

        Assert.Equal(PlayerStateStatus.Dbno, session.Member.Vitals.Status);
        Assert.Empty(session.Member.Healing.StaminaOverTime);

        // The end of the round tells them that they downed themselves, and with what.
        JourneyHit hit = Assert.Single(session.Member.Journey.Hits);
        Assert.Equal((session.Member.Id, session.Member.Id, TestGameData.Data.Items.ByTechnicalName[item.TechnicalName].AssetId), (hit.By!.Value, hit.Victim, hit.ItemAssetId));
        Assert.Equal(hit, session.Member.Journey.DownedBy);
    }

    // A raider with this much health who used the item, with full stamina.
    private static ScriptedPlayer UsedAt(HealingItemDefinition item, double health)
    {
        (ScriptedPlayer session, _, ulong itemObject) = PlayerHealingTests.Session(item);
        double now = PlayerHealingTests.Draw(session, itemObject);
        session.Member.Vitals.SetHealth(health);
        PlayerHealingTests.Run(session, Start, Start + PlayerHealingTests.Frames(item.HoldDuration) + 2, now, 1, latest => latest == Start ? Press : Hold);
        return session;
    }

    private static HealingItemDefinition Fruit(string name)
    {
        HealingItemDefinition? item = TestGameData.Data.Items.HealingItems.FirstOrDefault(candidate => candidate.TechnicalName == name);
        Assert.SkipWhen(item is null, "The game data was extracted before it held the fruit.");
        return item;
    }

    private static long Left(ScriptedPlayer session) => session.Member.Inventory.Containers[session.Member.Inventory.Belt].Items[0]!.Amount;

    private static void Use(PlayerHealing healing, uint frame) => healing.Complete(new CompletedUse(Shot(true), Guid.Empty, frame), 10, default);

    // An item like the game's, for game data that does not hold it. Its technical name is not looked up.
    private static HealingItemDefinition Shot(bool runsAsApplied) => new("DA_Item_Test", "/Game/Test/BP_Test.BP_Test_C", HealingEffectKind.Stamina, AtOnce, true, 10, null, 1, 300, 0,
        false, true, false, false, false, false, true, "/Game/Test/GE_Once.GE_Once_C", null, HealingItemDefaults.FinishUseEffectSource)
    {
        StaminaEffects =
        [
            Effect("/Game/Test/GE_Once.GE_Once_C", GameplayEffectDurationPolicy.Instant, null, AtOnce, true),
            Effect("/Game/Test/GE_Lasting.GE_Lasting_C", GameplayEffectDurationPolicy.HasDuration, 10, EveryPeriod, runsAsApplied),
        ],
    };

    // The period is the number the game holds: a tenth of a second, rounded to a float.
    private static GameplayEffectDefinition Effect(string path, GameplayEffectDurationPolicy policy, double? duration, double stamina, bool runsAsApplied) =>
        new(path, policy, duration, 0.1f, runsAsApplied, GameplayPeriodInhibitionPolicy.NeverReset,
            [
                new GameplayEffectModifier(PropertyNames.Stamina, GameplayModifierOperation.AddBase, GameplayMagnitudeKind.ScalableFloat, stamina, 0, 0, null,
                    GameplayAttributeSource.Source, false),
            ],
            [], [], [], [], []);
}
