using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>
/// What a client that is slow to answer is shown of another player's condition: one bunch at a time, each from the condition it
/// was shown last to the newest one.
/// </summary>
public sealed class ObservedLifeTests
{
    private readonly ScriptedPlayer _player = new(loadout: InventoryTests.StandardLoadout());
    private readonly ScriptedPlayer _watcher;
    private readonly HealthAttributes _healthy;
    private double _at;

    public ObservedLifeTests()
    {
        _watcher = new ScriptedPlayer(_player, 43);
        _player.Possess();
        _watcher.Possess();
        (_, _at) = _player.Settle(30, 101);
        (_, _at) = _watcher.Settle(30, _at);
        Serve();
        _healthy = Health;
        _watcher.HoldAcknowledgements = true;
    }

    private PlayerVitals Vitals => _player.Member.Vitals;

    private HealthAttributes Health => HealthAttributes.Of(Vitals);

    private WorldState State => _player.Raid.State;

    [Fact]
    public void Changes_before_the_answer_go_as_one_bunch_with_the_newest_health()
    {
        Vitals.SetHealth(90);
        HealthAttributes first = Health;
        Serve();
        Vitals.SetHealth(70);
        HealthAttributes second = Health;
        Serve();
        Vitals.SetHealth(40);
        HealthAttributes newest = Health;
        Serve();

        Assert.Equal(1, Shown(HealthChange(_healthy, first)));
        Assert.Equal(0, Shown(HealthChange(first, second)));
        Assert.Equal(0, Shown(HealthChange(first, newest)));

        // The first service after the answer brings the newest condition, and nothing of what it was in between.
        Answer();
        Assert.Equal(1, Shown(HealthChange(first, newest)));
        Assert.Equal(0, Shown(HealthChange(first, second)));
    }

    [Fact]
    public void A_client_that_answers_gets_every_change()
    {
        _watcher.HoldAcknowledgements = false;
        HealthAttributes shown = _healthy;
        foreach (int health in (int[])[90, 70, 40])
        {
            Vitals.SetHealth(health);
            _watcher.Service(_at += 0.1);
            Assert.Equal(1, Shown(HealthChange(shown, Health)));
            shown = Health;
        }
    }

    [Fact]
    public void Downed_and_revived_before_the_answer_ends_up_with_the_revived_health_only()
    {
        Vitals.SetHealth(90);
        HealthAttributes first = Health;
        Serve();
        Assert.True(Vitals.Down());
        Serve();
        Assert.True(Vitals.Revive());
        Serve();
        Assert.NotEqual(first, Health);

        // Coded from what the client was shown last, so it was never told of the downing, only that they get up.
        Answer();
        Assert.Equal(1, Shown(writer =>
        {
            HealthChange(first, Health)(writer);
            State.TagCountChange(_player.Player, [], Tags(GettingUpEffect.Definition.GrantedTags)).Write(writer);
        }));
    }

    [Fact]
    public void Revived_while_the_downing_waits_for_its_answer_stands_up_again_after_it()
    {
        IReadOnlyList<string> lying = TestGameData.Data.PlayerDowned.StatusEffect.GrantedTags;
        IReadOnlyList<string> gettingUp = GettingUpEffect.Definition.GrantedTags;
        HealthAttributes downed = GoDown();
        Assert.True(Vitals.Revive());
        Serve();
        ChannelBunch revival = Bunches.Actor(0, writer =>
        {
            Condition(PlayerStateStatus.Alive)(writer);
            HealthChange(downed, Health)(writer);
            State.TagCountChange(_player.Player, Tags(lying.Except(gettingUp)), Tags(gettingUp.Except(lying))).Write(writer);
            DownedInteractions interactions = State.DownedInteractionsOf(_player.Player);
            State.DownedInteractionContent(interactions.Knockout, false, CurrentInteractionState.Disabled).Write(writer);
            State.DownedInteractionContent(interactions.Revive, false, CurrentInteractionState.Disabled).Write(writer);
        });
        Assert.Equal(0, Shown(revival));

        Answer();
        Assert.Equal(1, Shown(revival));

        // Once they are up, the tags of getting up go.
        _at += PlayerDownedDefaults.GettingUpSeconds;
        Answer();
        Assert.Equal(1, Shown(State.TagCountChange(_player.Player, Tags(gettingUp), []).Write));
    }

    [Fact]
    public void Dead_while_the_downing_waits_for_its_answer_is_shown_dead_after_it()
    {
        HealthAttributes downed = GoDown();
        WeightAttributes weight = WeightAttributes.Of(_player.Member.Inventory, _player.Member.Skills);
        Assert.True(Vitals.Kill());
        Serve();
        ChannelBunch death = Bunches.Actor(0, writer =>
        {
            Condition(PlayerStateStatus.Dead)(writer);
            State.ObservedAttributesContent(_player.Player, Health, downed, (weight with { Weight = 0 }, weight)).Write(writer);
            State.TagCountChange(_player.Player, [], Tags(GameNames.DownedTags.DeadEffectGrantedTags)).Write(writer);
            DownedInteractions interactions = State.DownedInteractionsOf(_player.Player);
            State.DownedInteractionContent(interactions.Knockout, false, CurrentInteractionState.Disabled).Write(writer);
            State.DownedInteractionContent(interactions.Revive, false, CurrentInteractionState.Disabled).Write(writer);
            State.DownedInteractionContent(interactions.Loot, true, CurrentInteractionState.Idle).Write(writer);
        });
        Assert.Equal(0, Shown(death));

        Answer();
        Assert.Equal(1, Shown(death));
    }

    [Fact]
    public void A_downed_player_is_shown_to_start_and_to_stop_crawling()
    {
        PlayerDownedDefinition data = TestGameData.Data.PlayerDowned;
        NetGameplayTag[] crawl = Tags(data.MovementBleedEffect.GrantedTags.Except(data.StatusEffect.GrantedTags));
        Assert.NotEmpty(crawl);
        _ = GoDown();
        Answer();

        HealthAttributes before = Health;
        Vitals.SetCrawling(true);
        Answer();
        Assert.Equal(1, Shown(Crawl(before, Health, [], crawl)));

        before = Health;
        Vitals.SetCrawling(false);
        Answer();
        Assert.Equal(1, Shown(Crawl(before, Health, crawl, [])));
        return;

        // The downed player may bleed meanwhile, which goes in the same bunch.
        Action<BitWriter> Crawl(HealthAttributes from, HealthAttributes to, NetGameplayTag[] removed, NetGameplayTag[] added) => writer =>
        {
            if (from != to)
            {
                HealthChange(from, to)(writer);
            }

            State.TagCountChange(_player.Player, removed, added).Write(writer);
        };
    }

    [Fact]
    public void Health_lost_in_a_fire_does_not_show_the_fire_again()
    {
        NetGameplayTag[] fire = Tags([GameNames.BurningTags.Burning]);
        SetOnFire();
        Watch();
        Assert.Equal(1, Shown(State.TagCountChange(_player.Player, [], fire).Write));

        // By the answer the fire has burned the player once.
        Answer();
        Assert.NotEqual(_healthy, Health);
        Assert.Equal(1, Shown(HealthChange(_healthy, Health)));
        Assert.Equal(1, Shown(State.TagCountChange(_player.Player, [], fire).Write));

        Assert.True(_player.Member.Burning.Remove(BurningEffects.ExploitArea));
        Answer();
        Assert.Equal(1, Shown(State.TagCountChange(_player.Player, fire, []).Write));
    }

    [Fact]
    public void A_fire_out_before_the_answer_is_shown_out_after_it()
    {
        NetGameplayTag[] fire = Tags([GameNames.BurningTags.Burning]);
        SetOnFire();
        Watch();
        Assert.True(_player.Member.Burning.Remove(BurningEffects.ExploitArea));
        Watch();
        Assert.Equal(0, Shown(State.TagCountChange(_player.Player, fire, []).Write));

        Answer();
        Assert.Equal(1, Shown(State.TagCountChange(_player.Player, fire, []).Write));
    }

    // Serves the watcher for less time than a fire takes to burn the player.
    private void Watch()
    {
        _watcher.Service(_at += 0.01);
        _watcher.Service(_at += 0.01);
    }

    private void SetOnFire()
    {
        PlayerHitSource shown = new(0, null, null, default, default, default, TestGameData.Data.Names.ThermalDamageTag);
        Assert.True(_player.Member.Burning.Apply(BurningEffects.ExploitArea, new BurnSource("a fire", shown), _player.Raid.WorldSeconds(_at)));
    }

    [Fact]
    public void A_downed_player_is_shown_to_be_held_in_place_while_a_knockout_runs()
    {
        NetGameplayTag[] held = Tags(ImmobilizedEffect.Definition.GrantedTags);
        Assert.Single(held);
        _ = GoDown();
        Answer();

        HealthAttributes before = Health;
        Assert.True(Vitals.StartKnockout(43));
        Answer();
        Assert.Equal(1, Shown(Hold(before, Health, [], held, CurrentInteractionState.Ongoing)));

        before = Health;
        Vitals.InterruptKnockout(43);
        Answer();
        Assert.Equal(1, Shown(Hold(before, Health, held, [], CurrentInteractionState.Idle)));
        return;

        // The downed player may bleed meanwhile, which goes in the same bunch.
        Action<BitWriter> Hold(HealthAttributes from, HealthAttributes to, NetGameplayTag[] removed, NetGameplayTag[] added, CurrentInteractionState knockout) => writer =>
        {
            if (from != to)
            {
                HealthChange(from, to)(writer);
            }

            State.TagCountChange(_player.Player, removed, added).Write(writer);
            State.DownedInteractionContent(State.DownedInteractionsOf(_player.Player).Knockout, false, knockout).Write(writer);
        };
    }

    // The player goes down and the watcher is sent that, unanswered.
    private HealthAttributes GoDown()
    {
        Assert.True(Vitals.Down());
        HealthAttributes downed = Health;
        Serve();
        DownedInteractions interactions = State.DownedInteractionsOf(_player.Player);
        Assert.Equal(1, Shown(writer =>
        {
            Condition(PlayerStateStatus.Dbno)(writer);
            HealthChange(_healthy, downed)(writer);
            State.TagCountChange(_player.Player, [], Tags(TestGameData.Data.PlayerDowned.StatusEffect.GrantedTags)).Write(writer);
            State.DownedInteractionContent(interactions.Knockout, false, CurrentInteractionState.Idle).Write(writer);
            State.DownedInteractionContent(interactions.Revive, false, CurrentInteractionState.Idle).Write(writer);
        }));
        return downed;
    }

    private void Serve()
    {
        for (int step = 0; step < 5; step++)
        {
            _player.Service(_at += 0.1);
            _watcher.Service(_at += 0.1);
        }
    }

    // The watcher's client answers all it got, and is served once.
    private void Answer()
    {
        _watcher.AcknowledgeSent();
        _watcher.Service(_at += 0.1);
    }

    private Action<BitWriter> Condition(PlayerStateStatus status) => State.PawnStatusContent(status).Write;

    private Action<BitWriter> HealthChange(HealthAttributes from, HealthAttributes to) => State.ObservedAttributesContent(_player.Player, to, from).Write;

    // How many bunches with this content the watcher was sent; one sent again because no answer came counts once.
    private int Shown(Action<BitWriter> content) => Shown(Bunches.Actor(0, content));

    private int Shown(ChannelBunch expected) =>
        _watcher.Sent.Where(bunch => !bunch.PackageExports && bunch.PayloadBits == expected.PayloadBits
                && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload))
            .DistinctBy(bunch => (bunch.Channel, bunch.Sequence)).Count();

    private static NetGameplayTag[] Tags(IEnumerable<string> names) =>
        [.. names.Distinct(StringComparer.Ordinal).Select(TestGameData.Data.GameplayTags.Find).OfType<NetGameplayTag>()];
}
