using Ares.Common.Game.Players;
using Ares.Common.Game.Skills;
using Ares.Raid.Tests.World.Movement;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.Skills;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class PlayerDownedTests
{
    private const double DownedAt = 10;

    [Fact]
    public void A_lethal_hit_downs_the_raider_with_full_downed_health_and_the_bleed_runs_faster_while_crawling()
    {
        (PlayerVitals vitals, double[] clock) = Vitals(lethal: true);
        List<PlayerStateStatus> changes = [];
        vitals.StatusChanged += changes.Add;
        DamageTaken taken = new(new Vector3D(1, 2, 3), new Vector3D(4, 5, 6), TotalDamage: 150);

        PlayerDamageOutcome hit = vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, 150, ArmorZone.Body), taken);

        Assert.Equal((0.0, 0.0), (hit.CurrentHealth, vitals.Health));
        Assert.Equal((PlayerStateStatus.Dbno, true, false), (vitals.Status, vitals.IsDbno, vitals.IsDead));
        // The damage beyond the health taken is dropped: the raider goes down with full downed health.
        Assert.Equal(vitals.DbnoMaxHealth, vitals.DbnoHealth);
        Assert.Equal((DownedAt, (DamageTaken?)taken, 1), (vitals.DownedAt, vitals.LatestDamage, vitals.StatusVersion));
        Assert.Equal([PlayerStateStatus.Dbno], changes);

        // One bleed execution per period, the first one period after going down.
        PlayerDownedDefinition data = TestGameData.Data.PlayerDowned;
        double bleed = data.BleedEffect.Modifiers[0].Coefficient;
        double crawl = data.MovementBleedEffect.Modifiers[0].Coefficient;
        vitals.Advance(DownedAt + data.BleedEffect.Period - 0.01);
        Assert.Equal(vitals.DbnoMaxHealth, vitals.DbnoHealth);
        vitals.Advance(DownedAt + data.BleedEffect.Period);
        Assert.Equal(vitals.DbnoMaxHealth + bleed, vitals.DbnoHealth, 6);

        clock[0] = DownedAt + 1.5;
        vitals.SetCrawling(true);
        Assert.True(vitals.Crawling);
        vitals.Advance(DownedAt + 3);
        Assert.Equal(vitals.DbnoMaxHealth + (3 * bleed) + crawl, vitals.DbnoHealth, 5);
        clock[0] = DownedAt + 3.2;
        vitals.SetCrawling(false);
        vitals.Advance(DownedAt + 4);
        Assert.Equal(vitals.DbnoMaxHealth + (4 * bleed) + crawl, vitals.DbnoHealth, 5);
    }

    [Fact]
    public void Damage_while_downed_takes_downed_health_and_kills_at_zero_and_a_dead_raider_takes_no_damage()
    {
        (PlayerVitals vitals, double[] clock) = Vitals(lethal: true);
        List<PlayerDeath> deaths = [];
        vitals.Died += deaths.Add;
        vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, 150, ArmorZone.Body));

        clock[0] = DownedAt + 0.5;
        vitals.ApplyDamage(new PlayerHit(ArcDamageType.ArmorBypass, 50, ArmorZone.Body));
        Assert.Equal(vitals.DbnoMaxHealth - 50, vitals.DbnoHealth, 6);
        Assert.Empty(deaths);

        clock[0] = DownedAt + 0.7;
        vitals.ApplyDamage(new PlayerHit(ArcDamageType.ArmorBypass, 500, ArmorZone.Body));
        Assert.Equal((PlayerStateStatus.Dead, 0.0, 0.0), (vitals.Status, vitals.DbnoHealth, vitals.Health));
        Assert.Equal(new PlayerDeath(DownedAt + 0.7, PlayerDeathCause.Damage), Assert.Single(deaths));
        Assert.Equal(deaths[0], vitals.Death);

        int damaged = 0;
        vitals.Damaged += _ => damaged++;
        PlayerDamageOutcome after = vitals.ApplyDamage(new PlayerHit(ArcDamageType.ArmorBypass, 50, ArmorZone.Body));
        Assert.Equal((0.0, 0), (after.RawDamage, damaged));
        Assert.False(vitals.Revive());
        Assert.Equal(0, vitals.Heal(10));
        Assert.Single(deaths);
    }

    [Fact]
    public void The_downed_skills_lower_the_damage_and_the_bleed_of_a_downed_raider_only()
    {
        (PlayerVitals plain, double[] plainClock) = Vitals(lethal: true);
        (PlayerVitals skilled, double[] clock) = Vitals(lethal: true, new DownedModifiers(DamageMultiplier: 0.5, BleedRate: 0.75));

        // Before going down a hit takes as much as without the skills.
        PlayerHit hurt = new(ArcDamageType.ArmorBypass, 40, ArmorZone.Body);
        plain.ApplyDamage(hurt);
        skilled.ApplyDamage(hurt);
        Assert.Equal(plain.MaxHealth - 40, skilled.Health, 6);
        Assert.Equal(plain.Health, skilled.Health);

        PlayerHit lethal = new(ArcDamageType.ArmorBypass, 60, ArmorZone.Body);
        plain.ApplyDamage(lethal);
        skilled.ApplyDamage(lethal);
        Assert.True(plain.IsDbno && skilled.IsDbno);

        // Downed, the same hit takes half, and the bleed three quarters.
        plainClock[0] = clock[0] = DownedAt + 0.5;
        plain.ApplyDamage(new PlayerHit(ArcDamageType.ArmorBypass, 20, ArmorZone.Body));
        PlayerDamageOutcome taken = skilled.ApplyDamage(new PlayerHit(ArcDamageType.ArmorBypass, 20, ArmorZone.Body));
        Assert.Equal(plain.DbnoMaxHealth - 20, plain.DbnoHealth, 6);
        Assert.Equal(skilled.DbnoMaxHealth - 10, skilled.DbnoHealth, 6);
        Assert.Equal(10, taken.RawDamage, 6);

        double after = DownedAt + (4 * TestGameData.Data.PlayerDowned.BleedEffect.Period);
        plain.Advance(after);
        skilled.Advance(after);
        double bled = plain.DbnoMaxHealth - 20 - plain.DbnoHealth;
        Assert.True(bled > 0);
        Assert.Equal(bled * 0.75, skilled.DbnoMaxHealth - 10 - skilled.DbnoHealth, 5);
    }

    [Fact]
    public void The_bleed_kills_a_downed_raider_left_alone()
    {
        (PlayerVitals vitals, _) = Vitals(lethal: true);
        PlayerDeath? death = null;
        vitals.Died += died => death = died;
        vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, 150, ArmorZone.Body));
        PlayerDownedDefinition data = TestGameData.Data.PlayerDowned;
        int ticks = (int)Math.Ceiling(vitals.DbnoMaxHealth / -data.BleedEffect.Modifiers[0].Coefficient);

        vitals.Advance(DownedAt + 1000);

        Assert.True(vitals.IsDead);
        Assert.Equal(new PlayerDeath(DownedAt + (ticks * data.BleedEffect.Period), PlayerDeathCause.BledOut), death);
    }

    [Fact]
    public void Without_lethal_damage_the_health_floor_keeps_raiders_up_but_operators_down_kill_and_revive_them()
    {
        (PlayerVitals vitals, double[] clock) = Vitals(lethal: false);
        vitals.ApplyDamage(new PlayerHit(ArcDamageType.ArmorBypass, 500, ArmorZone.Body));
        Assert.Equal((PlayerStateStatus.Alive, TestGameData.Raid.PlayerDamage.HealthFloor), (vitals.Status, vitals.Health));

        Assert.True(vitals.Down());
        Assert.False(vitals.Down());
        Assert.Equal((PlayerStateStatus.Dbno, 0.0, vitals.DbnoMaxHealth), (vitals.Status, vitals.Health, vitals.DbnoHealth));
        Assert.Equal(0, vitals.Heal(10));

        clock[0] = DownedAt + 2.5;
        Assert.True(vitals.Revive());
        Assert.Equal((PlayerStateStatus.Alive, PlayerDowning.ReviveHealth(vitals.MaxHealth)), (vitals.Status, vitals.Health));
        Assert.Equal(PlayerDownedDefaults.ReviveWithHealth, vitals.Health);
        Assert.False(vitals.Crawling);
        Assert.Equal(5, vitals.Heal(5));

        Assert.True(vitals.Kill());
        Assert.False(vitals.Kill());
        Assert.Equal((PlayerStateStatus.Dead, PlayerDeathCause.Operator, DownedAt + 2.5), (vitals.Status, vitals.Death!.Cause, vitals.Death.At));
        Assert.Equal(TestGameData.Data.PlayerDowned.TimeToReviveFromDbno, vitals.ReviveSeconds);
    }

    [Fact]
    public void Going_down_ends_the_heals_over_time_and_the_shield_repair()
    {
        RaidInventory inventory = new(TestGameData.Items, ShieldTests.WithShield());
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage, inventory, TestGameData.Data.PlayerDowned);
        PlayerHealingLog log = new();
        PlayerHealing healing = new(7, vitals, TestGameData.Data.Items, log);
        vitals.SetHealth(30);
        vitals.SetShieldHealth(5);
        healing.Complete(new CompletedUse(Item(HealingEffectKind.Health), Guid.Empty, 100), 10, default);
        healing.Complete(new CompletedUse(Item(HealingEffectKind.Shield), Guid.Empty, 100), 10, default);
        Assert.NotEmpty(healing.HealsOverTime);
        Assert.NotNull(healing.ShieldRepair);

        Assert.True(vitals.Down());

        Assert.Empty(healing.HealsOverTime);
        Assert.Null(healing.ShieldRepair);
        Assert.True(healing.Vitals.IsDowned);
        Assert.Equal(2, log.Events.Count(entry => entry.Contains(" ended (downed): ", StringComparison.Ordinal)));
        return;

        static HealingItemDefinition Item(HealingEffectKind kind) =>
            TestGameData.Data.Items.HealingItems.First(item => item.Kind == kind && item.OverTime);
    }

    [Fact]
    public void The_owner_is_shown_its_downing_its_bleed_its_revive_and_its_death_as_the_game_sends_them()
    {
        (ScriptedPlayer session, double at, _) = Ready();
        WorldState state = session.Raid.State;
        WorldPlayer player = session.Player;
        PlayerVitals vitals = session.Member.Vitals;
        PlayerDownedDefinition data = TestGameData.Data.PlayerDowned;

        double downAt = at;
        Assert.True(vitals.Down());
        session.Service(at += 0.05);
        double downedWorld = session.Raid.WorldSeconds(at);
        for (int step = 0; step < 3; step++)
        {
            session.Service(at += 0.05);
        }

        // The spawn-in effect was added and removed before.
        ActiveEffectKeys keys = (ActiveEffectKeys.Initial.Next with { LastId = 1 }).Next;
        (StableSubobjectContent added, ActiveEffectKeys afterDown, int[] ids) = state.SelfEffectsAdded(player,
            [Effect(session, data.BleedEffect), Effect(session, data.StatusEffect)], downedWorld, keys);
        Assert.Equal([2, 3], ids);
        Assert.Equal(1, Count(session, Bunches.Actor(ChannelLayout.Pawn, state.PawnStatusContent(PlayerStateStatus.Dbno))));
        Assert.Equal(1, Count(session, Bunches.Actor(ChannelLayout.Pawn, added.Write)));
        Assert.Equal(1, Count(session, Bunches.Actor(ChannelLayout.PlayerState, state.PlayerStateStatusContent(PlayerStateStatus.Dbno))));
        DownedInteractions interactions = state.DownedInteractionsOf(player);
        Assert.Equal(1, Count(session, Bunches.Actor(ChannelLayout.Pawn, writer =>
        {
            state.DownedInteractionContent(interactions.Knockout, false, CurrentInteractionState.Idle).Write(writer);
            state.DownedInteractionContent(interactions.Revive, false, CurrentInteractionState.Idle, data.TimeToReviveFromDbno).Write(writer);
        })));
        Assert.Equal(1, Count(session, Bunches.Actor(ChannelLayout.Pawn, state.InteractionsEnabledContent(player, false).Write)));
        Dictionary<string, object?> health = InventoryTests.AttributeDeliveries(session)[^1];
        Assert.Equal(0f, health[$"{PropertyNames.Health}.{PropertyNames.CurrentValue}"]);
        Assert.Equal(PlayerStateStatus.Dbno, session.Channels.LifeShown);

        // Each bleed execution sends the downed health alone, unreliably.
        int updates = InventoryTests.AttributeDeliveries(session).Count;
        // Without server ticks the bleed runs with the services' ARCs, after the vitals went out: the next service sends it.
        session.Service(at = downAt + data.BleedEffect.Period + 0.01);
        session.Service(at += 0.01);
        Dictionary<string, object?> bled = Assert.Single(InventoryTests.AttributeDeliveries(session)[updates..]);
        Assert.Equal((float)(vitals.DbnoMaxHealth + data.BleedEffect.Modifiers[0].Coefficient), bled[$"{PropertyNames.DbnoHealth}.{PropertyNames.CurrentValue}"]);
        Assert.Equal(2, bled.Count);
        Assert.Null(session.Sent.Last(bunch => bunch is { Channel: ChannelLayout.Pawn, PackageExports: false } && Attributes(session, bunch)).Sequence);

        // A revive removes the downed effects and adds the one of getting up; a kill then adds them again with the dead effect,
        // and the defeat follows.
        Assert.True(vitals.Revive());
        session.Service(at += 0.05);
        (StableSubobjectContent removed, ActiveEffectKeys afterDowned) = state.EffectsRemoved(player, ids, afterDown);
        Assert.Equal(1, Count(session, Bunches.Actor(ChannelLayout.Pawn, removed.Write)));
        (StableSubobjectContent gettingUp, ActiveEffectKeys afterRevive, _) = state.SelfEffectsAdded(player,
            [Effect(session, GettingUpEffect.Definition) with { Duration = (float)PlayerDownedDefaults.GettingUpSeconds }], vitals.GotUpAt, afterDowned);
        Assert.Equal(1, Count(session, Bunches.Actor(ChannelLayout.Pawn, gettingUp.Write)));
        Assert.Equal(1, Count(session, Bunches.Actor(ChannelLayout.Pawn, state.PawnStatusContent(PlayerStateStatus.Alive))));
        Assert.Equal(1, Count(session, Bunches.Actor(ChannelLayout.PlayerState, state.PlayerStateStatusContent(PlayerStateStatus.Alive))));

        Assert.True(vitals.Kill());
        session.Service(at += 0.05);
        (StableSubobjectContent dead, _, int[] deadIds) = state.SelfEffectsAdded(player,
            [Effect(session, data.BleedEffect), Effect(session, data.StatusEffect), new SelfEffect(EffectDefault(session, GameNames.DownedEffects.Dead), ActiveGameplayEffects.InfiniteDuration, 0)],
            session.Raid.WorldSeconds(at), afterRevive);
        Assert.Equal([5, 6, 7], deadIds);
        Assert.Equal(1, Count(session, Bunches.Actor(ChannelLayout.Pawn, dead.Write)));
        Assert.Equal(1, Count(session, Bunches.Actor(ChannelLayout.Pawn, state.PawnStatusContent(PlayerStateStatus.Dead))));
        Assert.Equal(1, Count(session, Bunches.Actor(ChannelLayout.Pawn, state.DownedInteractionContent(interactions.Loot, true, CurrentInteractionState.Idle).Write)));
        Assert.Equal(0, Count(session, Bunches.Actor(ChannelLayout.Pawn, state.DefeatContent(player))));
        session.Service(at + 0.05);
        Assert.Equal(1, Count(session, Bunches.Actor(ChannelLayout.Pawn, state.DefeatContent(player))));
    }

    [Fact]
    public void Other_players_see_the_downed_status_tags_health_and_interactions_then_the_death()
    {
        ScriptedPlayer first = new(loadout: InventoryTests.StandardLoadout());
        ScriptedPlayer second = new(first, 43);
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101);
        (_, at) = second.Settle(30, at);
        at = Run(first, second, at);
        WorldState state = first.Raid.State;
        WorldPlayer downed = first.Player;
        PlayerVitals vitals = first.Member.Vitals;
        PlayerDownedDefinition data = TestGameData.Data.PlayerDowned;

        // The character's attribute set was created on the other client when the character showed up.
        HealthAttributes up = HealthAttributes.Of(vitals);
        WeightAttributes weight = WeightAttributes.Of(first.Member.Inventory, first.Member.Skills);
        Assert.NotEqual(0, weight.Weight);
        StaminaAttributes resting = StaminaAttributes.Default with { RechargeRate = (float)StaminaParameters.StillRechargeRate };
        Assert.Equal(1, Count(second, Bunches.Actor(0, state.ObservedAttributeSetCreation(downed, up, weight, resting).Write)));

        // Going down is one bunch, in the game's order: life state, health, tag counts, knockout and revive interactions.
        Assert.True(vitals.Down());
        HealthAttributes down = HealthAttributes.Of(vitals);
        at = Run(first, second, at);
        DownedInteractions interactions = state.DownedInteractionsOf(downed);
        Assert.Equal(1, Count(second, Bunches.Actor(0, writer =>
        {
            state.PawnStatusContent(PlayerStateStatus.Dbno).Write(writer);
            state.ObservedAttributesContent(downed, down, up).Write(writer);
            state.TagCountChange(downed, [], Tags(data.StatusEffect.GrantedTags)).Write(writer);
            state.DownedInteractionContent(interactions.Knockout, false, CurrentInteractionState.Idle).Write(writer);
            state.DownedInteractionContent(interactions.Revive, false, CurrentInteractionState.Idle).Write(writer);
        })));
        // The owner gets no tag counts.
        Assert.Equal(0, Count(first, Bunches.Actor(0, state.TagCountChange(downed, [], Tags(data.StatusEffect.GrantedTags)).Write)));

        // Dying too: life state, health with no carried weight, the dead effect's tags, then the interactions.
        Assert.True(vitals.Kill());
        Run(first, second, at);
        Assert.Equal(1, Count(second, Bunches.Actor(0, writer =>
        {
            state.PawnStatusContent(PlayerStateStatus.Dead).Write(writer);
            state.ObservedAttributesContent(downed, HealthAttributes.Of(vitals), down, (weight with { Weight = 0 }, weight)).Write(writer);
            state.TagCountChange(downed, [], Tags(GameNames.DownedTags.DeadEffectGrantedTags)).Write(writer);
            state.DownedInteractionContent(interactions.Knockout, false, CurrentInteractionState.Disabled).Write(writer);
            state.DownedInteractionContent(interactions.Revive, false, CurrentInteractionState.Disabled).Write(writer);
            state.DownedInteractionContent(interactions.Loot, true, CurrentInteractionState.Idle).Write(writer);
        })));
    }

    // A standing headless client, one teleported first, and one on a simulated floor that crawls while downed: the watcher's
    // frames show the death animation, then the downed node, which the character keeps once dead.
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Other_players_see_the_character_go_down_through_the_death_node_into_the_downed_node_and_stay_there_dead(bool teleported, bool ground)
    {
        ScriptedPlayer first = new();
        Vector3D[] spawns = [first.Member.Spawn.Location, new ScriptedPlayer(first, 43).Member.Spawn.Location];
        ScriptedPlayer victim = new(loadout: InventoryTests.StandardLoadout(),
            collision: ground ? ScriptedClient.Map([.. spawns.Select(spawn => (spawn with { Z = spawn.Z - 11 }, new System.Numerics.Vector3(5000, 5000, 10)))]) : null);
        ScriptedPlayer watcher = new(victim, 43);
        victim.Possess();
        watcher.Possess();
        (uint frame, double at) = (30, 101);
        for (int step = 0; step < 40 && (victim.Channels.BlackboardFrames < ScriptedPlayer.SettledFrames || watcher.Channels.BlackboardFrames < ScriptedPlayer.SettledFrames); step++)
        {
            victim.Input(frame, frame + 3, position: victim.Member.Spawn.Location);
            watcher.Input(frame, frame + 3, position: watcher.Member.Spawn.Location);
            victim.Service(at);
            watcher.Service(at);
            (frame, at) = (frame + 3, at + 0.5);
        }

        Assert.Equal((ScriptedPlayer.SettledFrames, ScriptedPlayer.SettledFrames), (victim.Channels.BlackboardFrames, watcher.Channels.BlackboardFrames));
        Vector3D there = victim.Member.Spawn.Location;
        (int channel, Dictionary<int, PendulumSlot> seen) = MultiplayerTests.Watch(watcher, victim, ref frame, ref at, there);
        Assert.Equal(CharacterStance.Stand, Shown(seen).Stance);
        if (teleported)
        {
            there = watcher.Member.Spawn.Location with { X = watcher.Member.Spawn.Location.X + 200 };
            Assert.Equal(AdminRefusal.None, victim.Channels.Teleport(there, 0));
            Follow(victim, watcher, channel, ref seen, ref frame, ref at, there, 20);
            Assert.False(victim.Channels.TeleportPending);
        }

        Assert.Equal(AdminRefusal.None, victim.Channels.Down(out _, out _));
        List<ChannelBunch> received = [];
        List<ShownDown> shown = Follow(victim, watcher, channel, ref seen, ref frame, ref at, there, 60, received: received);
        Assert.All(shown, shot => Assert.Equal(CharacterStance.Dbno, shot.Stance));
        // Once the downed node holds the character, it lies on its crouched capsule.
        Assert.Equal(1, received.Count(bunch => Same(bunch, Bunches.Actor(channel, victim.Raid.State.CrouchedContent(true)))));
        int dying = shown.FindIndex(shot => shot is { Death: true, Clip: true, Transitions: > 0, Downed: false });
        int downed = shown.FindIndex(shot => shot is { Downed: true, Death: false, Clip: false, Transitions: 0 });
        Assert.InRange(dying, 0, downed - 1);
        Assert.Contains(shown[dying..downed], shot => shot is { Death: true, Downed: true, Transitions: > 0 });

        // The client crawls on: its frames follow it, still in the downed node.
        Vector3D crawled = there with { X = there.X + 60 };
        shown = Follow(victim, watcher, channel, ref seen, ref frame, ref at, there, 20, crawl: 3);
        Assert.NotEmpty(shown);
        Assert.All(shown, shot => Assert.Equal((CharacterStance.Dbno, true, false), (shot.Stance, shot.Downed, shot.Death)));
        Assert.Equal(crawled.X, victim.Member.Motion!.Motion.Position.X, tolerance: 10);

        // Dead, the character stays in the downed node.
        Assert.True(victim.Member.Vitals.Kill());
        shown = Follow(victim, watcher, channel, ref seen, ref frame, ref at, crawled, 30);
        Assert.NotEmpty(shown);
        Assert.All(shown, shot => Assert.Equal((CharacterStance.Dbno, true, false), (shot.Stance, shot.Downed, shot.Death)));
    }

    [Fact]
    public void Crawling_is_read_from_the_downed_node_and_the_simulation_goes_down_with_the_vitals()
    {
        DownedCharacter crawling = new() { Stage = DownedStage.Downed, NodeVelocity = new Vector3D(30, 0, 0) };
        Assert.True(PlayerChannels.Crawling(new CharacterState(1, default, false) { Downed = crawling }));
        Assert.False(PlayerChannels.Crawling(new CharacterState(1, default, false) { Downed = crawling with { NodeVelocity = default } }));
        Assert.False(PlayerChannels.Crawling(new CharacterState(1, default, false) { Downed = crawling with { Stage = DownedStage.Dying } }));
        Assert.False(PlayerChannels.Crawling(new CharacterState(1, default, false)));

        (ScriptedPlayer session, double at, uint frame) = Ready();
        Assert.True(session.Member.Vitals.Down());
        session.Input(frame, frame + 3, position: session.Member.Spawn.Location);
        session.Service(at + 0.1);
        Assert.NotNull(session.Channels.SimulatedCharacter?.Downed);
    }

    [Fact]
    public void A_downed_raider_cannot_climb_a_ladder_and_stands_up_off_it_when_revived()
    {
        (ScriptedPlayer session, double at, uint frame) = Ready();
        foreach (double later in (double[])[121.0, 121.5, 122.0, 122.5, 123.0, 123.5, 124.0, 124.5])
        {
            session.Service(at = Math.Max(at + 0.1, later));
        }

        Assert.True(session.Channels.LaddersReady > 0);
        ulong climb = session.Raid.Ladders.Ladders.First(ladder => ladder.Cell == session.Door.Cell).Interactions[0];
        Assert.True(session.Member.Vitals.Down());
        for (int step = 0; session.Channels.SimulatedCharacter?.Downed is not { Stage: DownedStage.Downed }; step++)
        {
            session.Input(frame, frame + 3, position: session.Member.Spawn.Location);
            frame += 3;
            Assert.True(step < 100);
        }

        session.Input(frame, frame + 3, climb, focus: climb, position: session.Member.Spawn.Location);
        frame += 3;
        Assert.StartsWith($"{PlayerStateStatus.Dbno} 0x{climb:x} ", Assert.Single(session.Channels.RefusedInteractionRequests), StringComparison.Ordinal);

        Assert.True(session.Member.Vitals.Revive());
        for (int step = 0; step < 150; step++)
        {
            session.Input(frame, frame + 3, position: session.Member.Spawn.Location);
            frame += 3;
            Assert.False(session.Channels.SimulatedCharacter!.Value.OnLadder);
        }

        CharacterState standing = session.Channels.SimulatedCharacter!.Value;
        Assert.Null(standing.Downed);
        Assert.NotEqual(CharacterStance.Ladder, standing.Stance);

        // Up again, the same press is the player's to make.
        session.Input(frame, frame + 3, climb, focus: climb, position: session.Member.Spawn.Location);
        Assert.Single(session.Channels.RefusedInteractionRequests);
    }

    [Fact]
    public void A_downed_raider_can_call_an_elevator_but_a_dead_one_cannot()
    {
        ScriptedPlayer session = new();
        session.Possess();
        foreach (double at in (double[])[100.0, 106.0, 121.0, 121.5, 122.0, 122.5, 123.0, 123.5])
        {
            session.Service(at);
        }

        int summon = TestGameData.Elevator.Buttons.ToList().FindIndex(button => button.Role == ExtractionButtonRole.Summon);
        IReadOnlyList<ExtractionPoint> points = session.Raid.Extraction.Points;
        Assert.True(points.Count > 1);
        Assert.True(session.Member.Vitals.Down());
        session.Input(30, 33, points[0].Buttons[summon], focus: points[0].Buttons[summon]);
        Assert.Equal(1, session.Channels.ExtractionCalls);
        Assert.Empty(session.Channels.RefusedInteractionRequests);

        // A dead character's input no longer acts at all.
        ExtractionPointState other = session.Raid.ExtractionStates.Get(points[^1].Index);
        Assert.True(session.Member.Vitals.Kill());
        session.Input(33, 36, points[^1].Buttons[summon], focus: points[^1].Buttons[summon]);
        Assert.Equal(1, session.Channels.ExtractionCalls);
        Assert.Equal(other, session.Raid.ExtractionStates.Get(points[^1].Index));
    }

    [Fact]
    public void Going_down_ends_a_search_unsuccessfully_and_tells_the_client_its_interaction_ended()
    {
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout());
        LootContainer container = LootTests.Cabinet(session);
        (uint frame, double at) = LootTests.Reach(session, container);
        session.Input(frame, frame + 3, container.Interaction, container.Interaction, container.Prompt);
        session.Service(at);
        Assert.Equal(session.Member.Id, session.Raid.LootStates.HoldOf(container.Index)?.Player);

        session.Sent.Clear();
        Assert.True(session.Member.Vitals.Down());
        session.Service(at += 0.1);
        Assert.Null(session.Raid.LootStates.HoldOf(container.Index));
        ChannelBunch ended = Bunches.Actor(ChannelLayout.Pawn,
            session.Raid.State.InteractorCall(session.Player, FunctionNames.ClientEndInteractionUnsuccessfullyImplementation).Write);
        Assert.Equal(1, Count(session, ended));
        // The end goes before the downing itself.
        ChannelBunch downed = Bunches.Actor(ChannelLayout.Pawn, session.Raid.State.PawnStatusContent(PlayerStateStatus.Dbno));
        Assert.True(session.Sent.FindIndex(bunch => Same(bunch, ended)) < session.Sent.FindIndex(bunch => Same(bunch, downed)));

        session.Service(at + 15);
        session.Service(at + 16);
        Assert.Equal(0, session.Channels.LootOpens);
        Assert.Null(session.Member.Inventory.OpenLoot);
    }

    [Theory]
    [InlineData("downed")]
    [InlineData("stunned")]
    [InlineData("pushed")]
    public void Whoever_goes_down_or_is_stunned_or_pushed_ends_their_breach_and_the_door_can_be_breached_again(string what)
    {
        (ScriptedPlayer session, double at, uint frame) = Ready();
        Door barricaded = session.Raid.Doors.Doors.First(door => TestGameData.Dam.Doors[door.Index].StartAsSealed);
        session.ReportVisible((barricaded.Cell, true, false));
        foreach (double later in (double[])[121.0, 121.5, 122.0, 122.5, 123.0])
        {
            session.Service(at = Math.Max(at + 0.1, later));
        }

        Vector3D? place = session.Raid.Doors.PlaceOf(barricaded.Breach);
        session.Input(frame, frame + 3, barricaded.Breach, position: place);
        session.Service(at += 0.1);
        session.Input(frame + 3, frame + 6, position: place);
        session.Service(at += 0.1);
        Assert.True(session.Raid.DoorStates.Breaching(barricaded.Index));

        session.Suffer(what);
        session.Input(frame + 6, frame + 9, position: place);
        session.Service(at + 0.1);
        Assert.False(session.Raid.DoorStates.Breaching(barricaded.Index));
        Assert.Equal(new DoorButtons(CurrentInteractionState.Disabled, CurrentInteractionState.Idle, CurrentInteractionState.Disabled),
            session.Raid.DoorStates.Buttons(barricaded.Index));
    }

    [Fact]
    public void The_breach_skill_opens_a_barricaded_door_sooner()
    {
        CharacterSkillDefinition skill = PlayerSkillTests.Skill(GameNames.SkillTags.BreachDuration);
        double shorter = DoorClasses.BreachHoldSeconds * skill.LevelValues[^1];
        Assert.False(OpensAfter(shorter - 0.2, PlayerSkillTests.Highest(skill)));
        Assert.True(OpensAfter(shorter + 0.2, PlayerSkillTests.Highest(skill)));
        Assert.False(OpensAfter(DoorClasses.BreachHoldSeconds - 0.2));
        Assert.True(OpensAfter(DoorClasses.BreachHoldSeconds + 0.2));
        return;

        // Whether a held breach is over this long after the character is lined up.
        static bool OpensAfter(double hold, params SkillRank[] skills)
        {
            (ScriptedPlayer session, double at, uint frame) = Ready(skills);
            Door barricaded = session.Raid.Doors.Doors.First(door => TestGameData.Dam.Doors[door.Index].StartAsSealed);
            session.ReportVisible((barricaded.Cell, true, false));
            foreach (double later in (double[])[121.0, 121.5, 122.0, 122.5, 123.0])
            {
                session.Service(at = Math.Max(at + 0.1, later));
            }

            Vector3D? door = session.Raid.Doors.PlaceOf(barricaded.Breach);
            session.Input(frame, frame + 3, barricaded.Breach, position: door);
            session.Service(at += 0.1);
            Assert.True(session.Raid.DoorStates.Breaching(barricaded.Index));
            session.Input(frame + 3, frame + 6, focus: barricaded.Breach, position: door);
            session.Service(at + DoorClasses.BreachAlignmentSeconds + hold);
            return !session.Raid.DoorStates.Breaching(barricaded.Index);
        }
    }

    // A possessed player past the spawn-in effect, with its abilities granted.
    private static (ScriptedPlayer Session, double At, uint Frame) Ready(params SkillRank[] skills)
    {
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout() with { Skills = skills });
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);
        for (int step = 0; step < 10; step++)
        {
            session.Input(frame, frame + 3, position: session.Member.Spawn.Location);
            session.Service(at = Math.Max(at + 0.1, 100 + SpawnInEffect.Seconds + (0.1 * step)));
            frame += 3;
        }

        return (session, at, frame);
    }

    // The observed player reports a position each 0.1 s (moving on by `crawl` units along x with its stick pushed forward);
    // the watcher's frames of it, as it decodes them.
    private static List<ShownDown> Follow(ScriptedPlayer observed, ScriptedPlayer watcher, int channel, ref Dictionary<int, PendulumSlot> seen, ref uint frame,
        ref double at, Vector3D position, int steps, double crawl = 0, List<ChannelBunch>? received = null)
    {
        List<ShownDown> shown = [];
        for (int step = 1; step <= steps; step++)
        {
            observed.Input(frame, frame + 3, position: position with { X = position.X + (crawl * step) }, forward: crawl > 0 ? PendulumInput.MovementAxisMaximum : null);
            frame += 3;
            observed.Service(at += 0.1);
            if (MultiplayerTests.WatchedFrame(watcher, channel, at, seen) is { } next)
            {
                seen = next;
                shown.Add(Shown(seen));
            }

            received?.AddRange(watcher.Sent);
        }

        return shown;
    }

    // The action stance and the death, downed and transition nodes another client decodes from a character's state.
    private static ShownDown Shown(Dictionary<int, PendulumSlot> state)
    {
        PendulumSlot action = state[PawnBlackboard.ActionStateSlot];
        CharacterStance stance = (CharacterStance)PendulumCodec.Integer(PendulumRegistry.Descriptors[action.DescriptorId!.Value].Fields[PawnBlackboard.ActionStanceField], action.Value);
        return new ShownDown(stance, state.Values.Any(slot => slot.DescriptorId == PawnDeathNodeState.DescriptorId),
            state.Values.Any(slot => slot.DescriptorId == PawnDeathClipState.DescriptorId), state.Values.Any(slot => slot.DescriptorId == PawnDownedNodeState.DescriptorId),
            state.Values.Count(slot => slot.DescriptorId == PawnTransitionState.DescriptorId));
    }

    private readonly record struct ShownDown(CharacterStance Stance, bool Death, bool Clip, bool Downed, int Transitions);

    private static double Run(ScriptedPlayer first, ScriptedPlayer second, double at)
    {
        for (int step = 0; step < 10; step++)
        {
            first.Service(at += 0.1);
            second.Service(at += 0.1);
        }

        return at;
    }

    // Vitals without a shield, with the real downed settings and a world clock the test sets (at the downing time).
    private static (PlayerVitals Vitals, double[] Clock) Vitals(bool lethal, DownedModifiers? modifiers = null)
    {
        double[] clock = [DownedAt];
        RaidInventory inventory = new(TestGameData.Items, InventoryTests.StandardLoadout());
        PlayerVitals vitals = new(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage with { Lethal = lethal }, inventory,
            TestGameData.Data.PlayerDowned, PlayerDownedSettings.Default, () => clock[0], modifiers);
        return (vitals, clock);
    }

    private static NetGameplayTag[] Tags(IEnumerable<string> names) =>
        [.. names.Distinct(StringComparer.Ordinal).Select(TestGameData.Data.GameplayTags.Find).OfType<NetGameplayTag>()];

    private static SelfEffect Effect(ScriptedPlayer session, GameplayEffectDefinition effect) =>
        new(EffectDefault(session, effect.EffectClass), ActiveGameplayEffects.InfiniteDuration, (float)effect.Period);

    private static ulong EffectDefault(ScriptedPlayer session, string effectClass)
    {
        AbilityGrant grant = WorldState.EffectClass(effectClass);
        return session.Sent.Where(bunch => bunch.PackageExports)
            .SelectMany(bunch => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports.Records.Values.OfType<StaticObjectExport>())
            .First(record => record.Path == $"Default__{grant.ClassName}").Guid;
    }

    // Bunches the client got with this payload, on whatever channel.
    private static int Count(ScriptedPlayer session, ChannelBunch expected) => session.Sent.Count(bunch => Same(bunch, expected));

    private static bool Same(ChannelBunch bunch, ChannelBunch expected) =>
        !bunch.PackageExports && bunch.PayloadBits == expected.PayloadBits && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload);

    // Whether a pawn bunch is an update of the character attribute set.
    private static bool Attributes(ScriptedPlayer session, ChannelBunch bunch)
    {
        int index = CharacterDefaults.AttributeSets.Select(set => set.Class).ToList().IndexOf(ClassPaths.PioneerCharacterAttributeSet);
        try
        {
            return StableSubobjectContent.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Guid == session.Player.AttributeSets[index];
        }
        catch (InvalidPacketException)
        {
            return false;
        }
    }
}
