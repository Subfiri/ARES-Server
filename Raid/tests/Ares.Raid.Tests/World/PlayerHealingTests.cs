using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Raid.World.Healing;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class PlayerHealingTests
{
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Hold = Allowed | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Press = Hold | (1UL << WeaponProtocol.FirePressedBit);

    // The item is drawn by this frame; the use starts on it.
    private const uint Start = 76;

    private const string TargetKey = PropertyNames.OngoingHealOverTimeTargetValue;
    private const string RepairActiveKey = $"{PropertyNames.RepairOverTimeState}.{PropertyNames.IsActive}";

    /// <summary>A new client counts its frames from anywhere: a running heal goes on where it was, neither stuck nor all at once.</summary>
    [Theory]
    [InlineData(5U)]
    [InlineData(9000U)]
    public void A_heal_over_time_goes_on_where_it_was_when_the_player_connects_again(uint from)
    {
        HealingItemDefinition item = Bandage();
        ScriptedPlayer session = Session(item).Session;
        PlayerVitals vitals = session.Member.Vitals;
        PlayerHealing healing = session.Member.Healing;
        double health = vitals.MaxHealth - 50;
        vitals.SetHealth(health);
        healing.Complete(new CompletedUse(item, Guid.NewGuid(), 500), 100, DateTime.UnixEpoch);
        healing.Advance(500 + Frames(2.5));
        HealOverTimeRun run = Assert.Single(healing.HealsOverTime);
        Assert.Equal(3, run.Executed);

        healing.Rebase();
        healing.Advance(from);
        Assert.Equal(3, run.Executed);
        healing.Advance(from + Frames(1));
        Assert.Equal(4, run.Executed);
        healing.Advance(from + Frames(10));
        Assert.Empty(healing.HealsOverTime);
        Assert.Equal(health + item.Amount, vitals.Health, 9);
    }

    [Fact]
    public void A_new_clients_first_item_use_starts_at_its_own_frame_beside_a_heal_that_goes_on()
    {
        HealingItemDefinition item = Bandage();
        ScriptedPlayer session = Session(item).Session;
        PlayerHealing healing = session.Member.Healing;
        session.Member.Vitals.SetHealth(session.Member.Vitals.MaxHealth - 50);
        healing.Complete(new CompletedUse(item, Guid.NewGuid(), 500), 100, DateTime.UnixEpoch);
        healing.Advance(500 + Frames(2.5));

        healing.Rebase();
        healing.Complete(new CompletedUse(item, Guid.NewGuid(), 60), 110, DateTime.UnixEpoch);
        healing.Advance(60 + Frames(1));

        Assert.Equal(2, healing.HealsOverTime.Count);
        Assert.Equal(4, healing.HealsOverTime[0].Executed);
        Assert.InRange(healing.HealsOverTime[1].Executed, 1, 2);
    }

    [Fact]
    public void A_bandage_heals_its_amount_in_eleven_heals_and_shows_its_effect_and_target_until_done()
    {
        HealingItemDefinition item = Bandage();
        Assert.Equal((20.0, 11), (item.Amount, HealingRules.StartHealOverTime(item, 0).Executions));
        (ScriptedPlayer session, Guid id, ulong itemObject) = Session(item);
        PlayerVitals vitals = session.Member.Vitals;
        double health = vitals.MaxHealth - 50;
        vitals.SetHealth(health);
        double now = Draw(session, itemObject);
        uint completion = Start + Frames(item.HoldDuration);
        now = Run(session, Start, completion + 1, now, 1, latest => latest == Start ? Press : Hold);

        Assert.Equal(new ItemUseState(id, false, ItemEndUseReason.Finished), session.Member.Weapons.UseState);
        HealOverTimeRun run = Assert.Single(session.Member.Healing.HealsOverTime);
        Assert.Equal((completion, 0), (run.StartFrame, run.Executed));
        Assert.Equal(health, vitals.Health, 9);
        Assert.Equal(health + item.Amount, session.Member.Healing.HealOverTimeTarget, 9);
        Assert.True(session.Member.Healing.Vitals.HealOverTimeRunning);
        // The first heal falls on the frame after the application.
        now = Run(session, completion + 2, completion + 2, now, 1, _ => Allowed);
        Assert.Equal(1, run.Executed);
        Assert.Equal(health + (item.Amount / 11), vitals.Health, 9);

        // The heal's effect follows the spawn-in effect's addition and removal in the active effect keys.
        ulong effect = EffectDefault(session, WorldState.EffectClass(item.EffectClass!));
        ActiveEffectKeys keys = (ActiveEffectKeys.Initial.Next with { LastId = 1 }).Next;
        (StableSubobjectContent added, ActiveEffectKeys afterAdd, int[] ids) = session.Raid.State.SelfEffectsAdded(session.Player,
            [new SelfEffect(effect, (float)run.Heal.Duration, (float)HealingRules.HealOverTimePeriod)], run.StartedAt, keys);
        Assert.Equal(1, Count(session, added));
        Assert.Equal([health + item.Amount], Targets(session));

        Run(session, completion + 4, completion + 1 + Frames(10) + 6, now, 3, _ => Allowed);

        Assert.Empty(session.Member.Healing.HealsOverTime);
        Assert.Equal(health + item.Amount, vitals.Health, 9);
        // Each heal shows on the health component as a hit reaction and a damage record of negative damage the character
        // dealt itself.
        List<ActorFieldPayload> calls = [.. ShieldTests.ShieldDeliveries(session).Where(content => !content.Content.HasRepLayout)
            .SelectMany(content => HealthComponentCalls.ReadBlock(content.Content))];
        Assert.Equal(22, calls.Count);
        float heal = (float)-(item.Amount / 11);
        HitReactCall react = HitReactCall.Read(calls[0], TestGameData.Raid.Data.GameplayTags.NetIndexBits);
        DamageTakenCall first = DamageTakenCall.Read(calls[1]);
        DamageTakenCall last = DamageTakenCall.Read(calls[^1]);
        Assert.Equal((default((sbyte, sbyte, sbyte)), session.Player.Pawn, (double)heal, (NetGameplayTag?)TestGameData.Raid.Data.Names.PoisonDamageTag, true),
            (react.HitNormal, react.CausedBy.Guid, react.Damage, react.DamageTypeTag, react.SkipLocalCauser));
        Assert.Equal((session.Player.Pawn, session.Player.Pawn, heal, heal, ArcDamageType.Blunt, (float)health, (float)(health + (item.Amount / 11))),
            (first.DamageInstigatorActor.Guid, first.DamageCauserActor.Guid, first.TotalRawDamageDealt, first.PhysicalDamageDealt, first.DamageType,
                first.PreviousHealth, first.CurrentHealth));
        Assert.Equal((float)(health + item.Amount), last.CurrentHealth, 3);
        Assert.Equal(1, Count(session, session.Raid.State.EffectsRemoved(session.Player, ids, afterAdd).Content));
        Assert.Equal([health + item.Amount, 0], Targets(session));
        Assert.Equal("raid_player_heal", PlayerHealingLog.EventName);
        Assert.Collection(session.Raid.HealingLog.Events,
            used => Assert.StartsWith($"player 42 used {item.TechnicalName} (health over time): applied 0 health 50 -> 50", used),
            ended => Assert.StartsWith($"player 42 heal over time of {item.TechnicalName} ended (done): applied 20 in 11 heals health 70", ended));
    }

    [Fact]
    public void Damage_cancels_every_running_heal_over_time()
    {
        (PlayerVitals vitals, PlayerHealing healing, PlayerHealingLog log) = Healing(InventoryTests.StandardLoadout());
        HealingItemDefinition item = Bandage();
        vitals.SetHealth(30);
        healing.Complete(new CompletedUse(item, Guid.Empty, 100), 10, default);
        healing.Complete(new CompletedUse(item, Guid.Empty, 110), 11, default);
        healing.Advance(130);
        Assert.Equal(2, healing.HealsOverTime.Count);
        Assert.Equal([2, 1], healing.HealsOverTime.Select(run => run.Executed));

        vitals.ApplyDamage(new PlayerHit(ArcDamageType.Thermal, 5, ArmorZone.Body));
        double health = vitals.Health;
        healing.Advance(1000);

        Assert.Empty(healing.HealsOverTime);
        Assert.Equal(0, healing.HealOverTimeTarget);
        Assert.False(healing.Vitals.HealOverTimeRunning);
        Assert.Equal(health, vitals.Health);
        Assert.Equal(2, log.Events.Count(entry => entry.Contains(" ended (damaged): ", StringComparison.Ordinal)));
    }

    [Fact]
    public void An_instant_heal_restores_its_amount_at_once_and_stops_at_max_health()
    {
        (PlayerVitals vitals, PlayerHealing healing, PlayerHealingLog log) = Healing(InventoryTests.StandardLoadout());
        HealingItemDefinition item = TestGameData.Data.Items.HealingItems.First(candidate => candidate is { Kind: HealingEffectKind.Health, OverTime: false });
        vitals.SetHealth(10);
        healing.Complete(new CompletedUse(item, Guid.Empty, 100), 10, default);

        Assert.Equal(10 + item.Amount, vitals.Health);
        Assert.Empty(healing.HealsOverTime);
        Assert.Equal($"player 7 used {item.TechnicalName} (health): applied {item.Amount} health 10 -> {10 + item.Amount} shield 0 -> 0", Assert.Single(log.Events));

        vitals.SetHealth(vitals.MaxHealth - 5);
        healing.Complete(new CompletedUse(item, Guid.Empty, 101), 11, default);
        Assert.Equal(vitals.MaxHealth, vitals.Health);
        Assert.Contains("applied 5 ", log.Events[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void A_heal_over_time_ends_once_health_is_full()
    {
        (PlayerVitals vitals, PlayerHealing healing, PlayerHealingLog log) = Healing(InventoryTests.StandardLoadout());
        HealingItemDefinition item = Bandage();
        vitals.SetHealth(vitals.MaxHealth - 3);
        healing.Complete(new CompletedUse(item, Guid.Empty, 100), 10, default);
        Assert.Single(healing.HealsOverTime);
        healing.Advance(100 + Frames(HealingRules.HealOverTimePeriod));

        Assert.Empty(healing.HealsOverTime);
        Assert.Equal(vitals.MaxHealth, vitals.Health);
        Assert.Equal($"player 7 heal over time of {item.TechnicalName} ended (full): applied 3 in 2 heals health {vitals.MaxHealth} shield 0", log.Events[^1]);
    }

    [Fact]
    public void A_shield_item_restores_the_shield_at_once_up_to_its_capacity()
    {
        (PlayerVitals vitals, PlayerHealing healing, PlayerHealingLog log) = Healing(ShieldTests.WithShield());
        HealingItemDefinition item = TestGameData.Data.Items.HealingItems.First(candidate => candidate is { Kind: HealingEffectKind.Shield, OverTime: false, InfiniteUses: false });
        double capacity = vitals.Shield.MaxHealth;
        Assert.True(item.Amount > capacity - 10);
        Assert.True(vitals.SetShieldHealth(10));
        healing.Complete(new CompletedUse(item, Guid.Empty, 100), 10, default);

        Assert.Equal(capacity, vitals.Shield.Health);
        Assert.Null(healing.ShieldRepair);
        Assert.Equal($"player 7 used {item.TechnicalName} (shield): applied {capacity - 10} health 100 -> 100 shield 10 -> {capacity}", Assert.Single(log.Events));
    }

    [Fact]
    public void A_shield_repair_over_time_shows_its_state_until_the_shield_is_full()
    {
        HealingItemDefinition item = TestGameData.Data.Items.HealingItems.First(candidate => candidate is { Kind: HealingEffectKind.Shield, OverTime: true, RepairOverTime: not null });
        ScriptedPlayer session = new(loadout: ShieldTests.WithShield());
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);
        PlayerVitals vitals = session.Member.Vitals;
        PlayerHealing healing = session.Member.Healing;
        double capacity = vitals.Shield.MaxHealth;
        Assert.True(vitals.SetShieldHealth(10));
        session.Service(at);

        DateTime started = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        healing.Complete(new CompletedUse(item, Guid.Empty, frame), 10, started);
        ShieldRepairRun repair = Assert.IsType<ShieldRepairRun>(healing.ShieldRepair);
        // The repair is shown heading for the start charge plus the whole repair, past the shield's maximum.
        Assert.Equal(new ShieldRepairShown(10 + item.Amount, started, TestGameData.Data.Items.ByTechnicalName[item.TechnicalName].AssetId, 10, capacity), repair.Shown);
        Assert.True(healing.Vitals.ShieldRepairRunning);
        session.Service(at + 0.1);
        Dictionary<string, object?> shown = Assert.Single(HealthDeliveries(session), values => values.ContainsKey(RepairActiveKey));
        Assert.Equal((true, 10 + item.Amount, 10.0, capacity), ((bool)shown[RepairActiveKey]!, (double)shown[$"{PropertyNames.RepairOverTimeState}.{PropertyNames.ArmorHealTargetValue}"]!,
            (double)shown[$"{PropertyNames.RepairOverTimeState}.{PropertyNames.StartingArmorHealth}"]!, (double)shown[$"{PropertyNames.RepairOverTimeState}.{PropertyNames.MaxArmorHealth}"]!));
        Assert.False(shown.ContainsKey(TargetKey));
        // The client sets the repair's owner itself.
        Assert.False(shown.ContainsKey($"{PropertyNames.RepairOverTimeState}.{PropertyNames.Owner}"));

        // The item's completion effect plays once the client has the effect's asset.
        ulong effect = session.Raid.Imports.ItemEffects[item.FinishUseEffect!];
        StableSubobjectContent finish = session.Raid.State.ItemEffectCall(session.Player, effect, item.FinishUseEffectSource);
        Assert.Contains(session.Sent, bunch => bunch.PackageExports
            && ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports.Records.Values.Any(record => record.Guid == effect));
        Assert.Equal(0, Count(session, finish));
        session.AcknowledgeSent();
        session.Service(at + 0.15);
        Assert.Equal(1, Count(session, finish));

        // One step after the first period: the shield gets one step's charge and the repair keeps running.
        ArmorOverTimeConfig config = item.RepairOverTime!;
        healing.Advance(frame + Frames(config.InitialExtraDelay + config.ReceivePeriod));
        Assert.Equal(10 + (config.ArmorPerSecond * config.ReceivePeriod), vitals.Shield.Health, 9);
        Assert.NotNull(healing.ShieldRepair);

        for (uint step = frame; healing.ShieldRepair is not null && step <= frame + Frames(config.InitialExtraDelay + (item.Amount / config.ArmorPerSecond) + 1); step++)
        {
            healing.Advance(step);
        }

        session.Service(at + 0.2);

        Assert.Null(healing.ShieldRepair);
        Assert.Equal(capacity, vitals.Shield.Health);
        Assert.Equal([true, false], HealthDeliveries(session).Where(values => values.ContainsKey(RepairActiveKey)).Select(values => (bool)values[RepairActiveKey]!));
        // The repair's end shares the health component block of the charge that filled the shield.
        Dictionary<string, object?> ended = HealthDeliveries(session).Last(values => values.ContainsKey(RepairActiveKey));
        Assert.Equal(capacity, (double)ended[$"{PropertyNames.Armor}.{PropertyNames.Health}"]!);
        Assert.StartsWith($"player 42 shield repair of {item.TechnicalName} ended (full): applied {capacity - 10} in ", session.Raid.HealingLog.Events[^1]);
    }

    [Theory]
    [InlineData(40.0)]
    [InlineData(70.0)]
    [InlineData(90.0)]
    public void Equipping_a_partially_charged_shield_charges_it_up_and_replicates_the_rising_health(double maxArmor)
    {
        ushort index = TestGameData.Items.Shields.First(entry => entry.Value.MaxArmorHealth.Equals(maxArmor)).Key;
        long shieldAsset = TestGameData.Data.Items.ByAssetId.Values.Single(item => item.UsableIndex == index).AssetId;
        long light = TestGameData.Data.Names.LightShield.AssetId;
        PlayerLoadout loadout = TestGameData.Data.Items.Augments
            .Where(augment => TestGameData.Items.Definitions.SupportsAugment(augment.AssetId))
            .Select(augment =>
            {
                PlayerLoadout candidate = ShieldTests.WithShield(augment.AssetId);
                string id = candidate.Items.Single(item => item.GameAssetId == light).InstanceId;
                InventoryItem slot = candidate.Items.Single(item => item.Slots.Contains(id));
                if (TestGameData.Items.Definitions.ByAsset[slot.GameAssetId].SlotConfig is not SingleItemSlot allowed
                    || !allowed.AllowedSlotAssetIds.Contains(shieldAsset))
                {
                    return null;
                }

                return candidate with
                {
                    Items = [.. candidate.Items.Select(item => item.InstanceId == id ? item with { GameAssetId = shieldAsset } : item)],
                };
            })
            .First(candidate => candidate is not null)!;

        ScriptedPlayer session = new(loadout: loadout);
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);
        PlayerVitals vitals = session.Member.Vitals;
        PlayerHealing healing = session.Member.Healing;
        Assert.Equal(maxArmor, vitals.Shield.MaxHealth);

        // Drain the shield, unequip it to the backpack, then re-equip it to trigger equip charge-up.
        Assert.True(vitals.SetShieldHealth(maxArmor - 4));
        RaidInventory inventory = session.Member.Inventory;
        session.Input(frame, frame + 1, position: session.Member.Spawn.Location,
            inventory: ShieldTests.Swap(inventory.Loadout, InventoryBlackboard.ArmorSlot, inventory.Backpack, 5));
        session.Input(frame + 1, frame + 2, position: session.Member.Spawn.Location);
        session.Service(at += 0.05);
        frame += 2;
        Assert.Null(vitals.ShieldItem);

        session.Input(frame, frame + 1, position: session.Member.Spawn.Location,
            inventory: ShieldTests.Swap(inventory.Backpack, 5, inventory.Loadout, InventoryBlackboard.ArmorSlot));
        session.Input(frame + 1, frame + 2, position: session.Member.Spawn.Location);
        session.Service(at += 0.05);
        frame += 2;
        Assert.NotNull(vitals.ShieldItem);
        ShieldChargeUp config = vitals.ShieldType!.EquipChargeUp!;
        Assert.True(config is { ArmorPerSecond: > 0, ReceivePeriod: > 0 });

        // Re-equipping restores full capacity on the server; simulate a partially charged shield entering the slot
        // and verify AdvanceEquipChargeUp charges it to max and replicates Armor.Health.
        Assert.True(vitals.SetShieldHealth(maxArmor - 4));
        Assert.True(inventory.Apply(ShieldTests.Swap(inventory.Loadout, InventoryBlackboard.ArmorSlot, inventory.Backpack, 5)));
        healing.Advance(frame++);
        Assert.True(inventory.Apply(ShieldTests.Swap(inventory.Backpack, 5, inventory.Loadout, InventoryBlackboard.ArmorSlot)));
        Assert.True(vitals.SetShieldHealth(maxArmor - 4));
        healing.Advance(frame);
        Assert.NotNull(healing.EquipChargeUp);

        healing.Advance(frame + Frames(config.InitialExtraDelay + (4.0 / config.ArmorPerSecond) + 0.5));
        session.Service(at + 0.1);
        Assert.Null(healing.EquipChargeUp);
        Assert.Equal(maxArmor, vitals.Shield.Health);
        Assert.Contains(HealthDeliveries(session), values => values.TryGetValue($"{PropertyNames.Armor}.{PropertyNames.Health}", out object? health) && (double)health! == maxArmor);
        Assert.Contains(session.Raid.HealingLog.Events, entry => entry.Contains("shield equip charge-up ended", StringComparison.Ordinal));
    }

    [Fact]
    public void The_raiders_vitals_refuse_a_bandage_at_full_health()
    {
        (ScriptedPlayer session, Guid id, ulong itemObject) = Session(Bandage());
        double now = Draw(session, itemObject);
        Assert.True(session.Member.Healing.Vitals.Health >= session.Member.Healing.Vitals.MaxHealth);
        now = Run(session, Start, Start + 3, now, 1, latest => latest == Start ? Press : Hold);
        Assert.Null(session.Member.Weapons.UseState);

        session.Member.Vitals.SetHealth(session.Member.Vitals.MaxHealth - 1);
        Run(session, Start + 4, Start + 6, now, 1, latest => latest == Start + 4 ? Press : Hold);
        Assert.Equal(new ItemUseState(id, true, null), session.Member.Weapons.UseState);
    }

    internal static HealingItemDefinition Bandage() => TestGameData.Data.Items.HealingItemsByTechnicalName["DA_Item_HealingHoT_Small"];

    internal static (PlayerVitals Vitals, PlayerHealing Healing, PlayerHealingLog Log) Healing(PlayerLoadout loadout)
    {
        RaidInventory inventory = new(TestGameData.Items, loadout);
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage, inventory);
        PlayerHealingLog log = new();
        return (vitals, new PlayerHealing(7, vitals, TestGameData.Data.Items, log), log);
    }

    // A possessed player with three of the item in the first belt slot.
    internal static (ScriptedPlayer Session, Guid Id, ulong ItemObject) Session(HealingItemDefinition item)
    {
        ScriptedPlayer session = new(loadout: HealingItemUseTests.AddBeltItem(WeaponTests.WithWeapons(), 0, TestGameData.Data.Items.ByTechnicalName[item.TechnicalName].AssetId, 3));
        session.Possess();
        RaidInventory inventory = session.Member.Inventory;
        Guid id = inventory.Containers[inventory.Belt].Items[0]!.Id;
        return (session, id, session.Player.HeldItems[id]);
    }

    // The settled character draws the item; it is in hand by Start. The spawn-in effect has ended by then.
    internal static double Draw(ScriptedPlayer session, ulong itemObject)
    {
        double now = 100 + SpawnInEffect.Seconds;
        for (uint latest = 33; latest <= 39; latest += 3)
        {
            now = Run(session, latest, latest, now, 3, _ => 0);
            session.AcknowledgeSent();
            session.Service(now += 0.05);
        }

        session.Equip(40, itemObject, 1);
        return Run(session, 42, Start - 1, now, 3, _ => Allowed);
    }

    // Input frames up to `to`, `step` frames per packet, each followed by a service.
    internal static double Run(ScriptedPlayer session, uint from, uint to, double now, uint step, Func<uint, ulong> flags)
    {
        for (uint latest = from; latest <= to; latest += step)
        {
            session.AcknowledgeSent();
            session.Input(latest - step, latest, position: session.Member.Spawn.Location, weaponFlags: flags(latest));
            session.Service(now += 0.05);
        }

        return now;
    }

    internal static ulong EffectDefault(ScriptedPlayer session, AbilityGrant effect) => session.Sent.Where(bunch => bunch.PackageExports)
        .SelectMany(bunch => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports.Records.Values.OfType<StaticObjectExport>())
        .First(record => record.Path == $"Default__{effect.ClassName}").Guid;

    internal static int Count(ScriptedPlayer session, StableSubobjectContent content)
    {
        ChannelBunch expected = Bunches.Actor(ChannelLayout.Pawn, content.Write);
        return session.Sent.Count(bunch => bunch.Channel == ChannelLayout.Pawn && bunch.PayloadBits == expected.PayloadBits
            && bunch.Payload.AsSpan().SequenceEqual(expected.Payload));
    }

    // The health component's deliveries, decoded with the character mapped (a shield repair names it as its owner).
    private static List<Dictionary<string, object?>> HealthDeliveries(ScriptedPlayer session)
    {
        PropertyCodec codec = new(new ValueCodec(session.Raid.State.Replication.Catalog, [], session.Raid.State.Objects([session.Player.Pawn])));
        return [.. ShieldTests.ShieldDeliveries(session).Where(content => content.Content.HasRepLayout)
            .Select(content => codec.Decode(new PropertyLayout(GameReplication.Catalog, ClassPaths.HealthComponent), content.Content))];
    }

    private static List<double> Targets(ScriptedPlayer session) =>
        [.. HealthDeliveries(session).Where(values => values.ContainsKey(TargetKey)).Select(values => (double)values[TargetKey]!)];

    internal static uint Frames(double seconds) => (uint)Math.Ceiling(Math.Round(seconds * PawnBlackboard.TimePerTick / PawnBlackboard.TickSeconds) / PawnBlackboard.TimePerTick);
}
