using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class PlayerBurningTests
{
    [Fact]
    public void A_burn_executes_every_tenth_of_a_second_and_at_its_end()
    {
        PlayerBurning burning = Burning(out _);
        Assert.True(burning.Apply(BurningEffects.FireflyFlame, Source(), 10));

        Assert.Empty(Executed(burning, 10.05));
        Assert.Equal([0.45], Executed(burning, 10.1));
        Assert.Equal([0.45, 0.45], Executed(burning, 10.35));
        Assert.True(burning.IsBurning);
        Assert.Equal([0.45, 0.45, 0.45], Executed(burning, 20));
        Assert.False(burning.IsBurning);
    }

    [Fact]
    public void Another_hit_keeps_the_burn_going_at_the_same_rate()
    {
        PlayerBurning burning = Burning(out _);
        int executions = 0;
        for (int step = 0; step <= 30; step++)
        {
            Assert.True(burning.Apply(BurningEffects.FireflyFlame, Source(), step * 0.033));
            executions += Executed(burning, step * 0.033).Count;
        }

        Assert.Equal(9, executions);
        Assert.Single(burning.Burns);
        Assert.Equal(6, Executed(burning, 5).Count);
    }

    [Fact]
    public void A_burn_without_a_duration_lasts_until_it_is_removed()
    {
        PlayerBurning burning = Burning(out _);
        Assert.True(burning.Apply(BurningEffects.ExploitArea, Source(), 0));
        Assert.Equal(100, Executed(burning, 10.01).Count);
        Assert.True(burning.Remove(BurningEffects.ExploitArea));
        Assert.False(burning.Remove(BurningEffects.ExploitArea));
        Assert.Empty(Executed(burning, 20));
    }

    [Fact]
    public void A_burn_that_says_so_also_executes_as_it_is_applied()
    {
        PlayerBurning burning = Burning(out _);
        Assert.True(burning.Apply(FlameSpraysTests.Spray.Burn, Source(), 10));
        Assert.Equal([1.3], Executed(burning, 10));
        Assert.Empty(Executed(burning, 10.05));
        Assert.Equal(10, Executed(burning, 11).Count);
    }

    [Fact]
    public void Dying_and_leaving_put_the_burns_out()
    {
        PlayerBurning burning = Burning(out PlayerVitals vitals);
        Assert.True(burning.Apply(BurningEffects.Fire, Source(), 0));
        Assert.True(vitals.Down());
        Assert.True(burning.IsBurning);
        Assert.True(vitals.Kill());
        Assert.False(burning.IsBurning);
        Assert.False(burning.Apply(BurningEffects.Fire, Source(), 1));

        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout());
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        Assert.True(session.Member.Burning.Apply(BurningEffects.Fire, Source(), session.Raid.WorldSeconds(at)));
        session.Service(at += 0.05);
        Assert.Equal(AdminRefusal.None, session.Channels.Extract());
        session.Service(at += 0.05);
        session.Service(at += 0.05);
        Assert.True(session.Member.Departed);
        Assert.False(session.Member.Burning.IsBurning);
        Assert.False(session.Member.Burning.Apply(BurningEffects.Fire, Source(), session.Raid.WorldSeconds(at)));
    }

    [Fact]
    public void The_owner_is_shown_the_burn_until_it_runs_out_and_loses_health()
    {
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout());
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        for (int step = 0; step < 10; step++)
        {
            session.Service(at = Math.Max(at + 0.1, 100 + SpawnInEffect.Seconds + (0.1 * step)));
        }

        double start = session.Raid.WorldSeconds(at);
        double health = session.Member.Vitals.Health + session.Member.Vitals.Shield.Health;
        ulong effect = EffectDefault(session, BurningEffects.FireflyFlame.Definition);
        session.Sent.Clear();
        Assert.True(session.Member.Burning.Apply(BurningEffects.FireflyFlame, Source(), start));
        session.Service(at + 0.01);

        // The spawn-in effect was added and removed before.
        ActiveEffectKeys keys = (ActiveEffectKeys.Initial.Next with { LastId = 1 }).Next;
        (StableSubobjectContent added, keys, int[] ids) = session.Raid.State.SelfEffectsAdded(session.Player, [new SelfEffect(effect, 0.6f, 0.1f)], start, keys);
        Assert.Equal(1, Count(session, added));

        session.Service(at + 0.3);
        Assert.True(session.Member.Vitals.Health + session.Member.Vitals.Shield.Health < health);
        session.Service(at + 0.7);
        session.Service(at + 0.75);
        Assert.Equal(1, Count(session, session.Raid.State.EffectsRemoved(session.Player, ids, keys).Content));
        Assert.Equal(6, session.Raid.PlayerDamage.Events.Count);
    }

    [Fact]
    public void Other_players_see_the_burning_tag()
    {
        ScriptedPlayer first = new();
        ScriptedPlayer second = new(first, 43);
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101);
        (_, at) = second.Settle(30, at);
        NetGameplayTag tag = TestGameData.Data.GameplayTags.Find(GameNames.BurningTags.Burning)!.Value;
        Assert.True(first.Member.Burning.Apply(BurningEffects.ExploitArea, Source(), first.Raid.WorldSeconds(at)));
        second.Service(at += 0.01);
        second.Service(at += 0.01);
        Assert.Equal(1, Count(second, Bunches.Actor(0, first.Raid.State.TagCountChange(first.Player, [], [tag]).Write)));

        Assert.True(first.Member.Burning.Remove(BurningEffects.ExploitArea));
        second.Service(at += 0.01);
        second.Service(at + 0.01);
        Assert.Equal(1, Count(second, Bunches.Actor(0, first.Raid.State.TagCountChange(first.Player, [tag], []).Write)));
    }

    private static BurnSource Source() => new("a test", new PlayerHitSource(0, null, null, default, default, default, TestGameData.Data.Names.ThermalDamageTag));

    private static PlayerBurning Burning(out PlayerVitals vitals)
    {
        vitals = new ScriptedPlayer().Member.Vitals;
        return new PlayerBurning(vitals);
    }

    private static List<double> Executed(PlayerBurning burning, double now)
    {
        List<double> damage = [];
        burning.Advance(now, (hit, _) =>
        {
            Assert.Equal(ArcDamageType.Thermal, Assert.Single(hit.Damage).Type);
            damage.Add(hit.Damage[0].Amount);
        });
        return damage;
    }

    // The class default the client was given for an effect.
    internal static ulong EffectDefault(ScriptedPlayer session, GameplayEffectDefinition effect)
    {
        AbilityGrant grant = WorldState.EffectClass(effect.EffectClass);
        return session.Sent.Where(bunch => bunch.PackageExports)
            .SelectMany(bunch => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports.Records.Values.OfType<StaticObjectExport>())
            .First(record => record.Path == $"Default__{grant.ClassName}").Guid;
    }

    // How often the client was sent a content of its character.
    internal static int Count(ScriptedPlayer session, StableSubobjectContent content) => Count(session, Bunches.Actor(ChannelLayout.Pawn, content.Write));

    internal static int Count(ScriptedPlayer session, ChannelBunch expected) => session.Sent.Count(bunch => !bunch.PackageExports
        && bunch.PayloadBits == expected.PayloadBits && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload));
}
