using Ares.Common.Game.Inventory;
using Ares.Raid.World;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class PlayerDeathTests
{
    private const string EndOfRound = DepartureTests.EndOfRoundPrefix;
    private const int MenuClosed = PendulumInput.LootingMenuClosedRequest | PendulumInput.LastInteractionSuccessfulFlag;

    // Leeway around a due reveal: just before it nothing changes, just after it the reveal is done.
    private const double Early = 0.01;
    private const double Late = 1e-6;

    [Fact]
    public void A_death_loses_the_raid_at_once_and_a_later_leave_keeps_that_loss()
    {
        (ScriptedPlayer session, double at) = Ready();
        RaidInventory inventory = session.Member.Inventory;
        Assert.True(inventory.Apply(Move(inventory.Backpack, 3, inventory.SafePouch, 0, 1)));
        ContainerItem pocket = inventory.Containers[inventory.SafePouch].Items[0]!;

        Assert.True(session.Member.Vitals.Kill());
        PlayerRaidEnd end = Assert.IsType<PlayerRaidEnd>(session.Member.End);
        Assert.Equal(RaidOutcomes.Lost, end.Outcome);
        CarriedItem carried = Assert.Single(end.Items);
        Assert.Equal((CarriedPlaces.SafePockets, pocket.Id.ToString("D")), (carried.Place, carried.Item.InstanceId));

        // The body holds the rest; the Safe Pocket item goes home instead.
        PlayerBody body = Assert.IsType<PlayerBody>(session.Member.Body);
        Assert.DoesNotContain(body.Items, item => item?.Id == pocket.Id);
        Assert.Contains(body.Items, item => item?.AssetIndex == TestGameData.RubberDuck.UsableIndex);

        session.Service(at + 0.05);
        session.Channels.Closed();
        Assert.True(session.Member.Left);
        Assert.Same(end, session.Worlds.Result(session.Raid.MatchId, 42));
    }

    [Fact]
    public void A_downed_player_who_extracts_keeps_the_extraction()
    {
        (ScriptedPlayer session, double leaves) = DepartureTests.Departing(InventoryTests.StandardLoadout());
        Assert.True(session.Member.Vitals.Down());
        session.Service(leaves + 0.05);

        Assert.True(session.Member.Departed);
        Assert.Equal(RaidOutcomes.Extracted, session.Member.End?.Outcome);
        Assert.Null(session.Member.Body);
    }

    [Fact]
    public void The_dead_players_round_ends_as_a_defeat_in_the_games_order_and_the_body_stays()
    {
        (ScriptedPlayer session, double at) = Ready();
        WorldState state = session.Raid.State;
        Assert.True(session.Member.Vitals.Kill());
        session.Sent.Clear();
        for (int step = 0; step < 5; step++)
        {
            session.Service(at += 0.05);
        }

        List<(string Name, Dictionary<string, object?> Parameters)> calls = DepartureTests.Calls(session);
        Assert.Equal(
        [
            EndOfRound + FunctionNames.ClientFinalizeInventory,
            EndOfRound + FunctionNames.ClientFinalizeQuestProgress,
            FunctionNames.ReceiveXpData,
            FunctionNames.ClientClearReconnectData,
            FunctionNames.ClientStartEndOfRoundTransition,
            FunctionNames.ReceiveEndOfRoundJourneySummary,
            FunctionNames.ReceiveEndOfRoundJourneyData,
            FunctionNames.EndOfRoundJourneyDataTransferComplete,
        ], calls.Select(call => call.Name));
        Assert.Equal(false, calls[1].Parameters[PropertyNames.PlayerWon]);
        Assert.Equal(false, calls[4].Parameters[PropertyNames.PlayerWon]);
        ChannelBunch clear = ControllerCall(session, FunctionNames.ClientClearReconnectData, []);
        Assert.Null(session.Sent.Single(bunch => Same(bunch, clear)).Sequence);
        Assert.Matches(@"^death@\d+\.\d{3} transition@\d+\.\d{3}$", session.Channels.Departure);

        // With the transition: the character's defeat and the player state's, its round finished.
        Assert.Single(session.Sent, bunch => Same(bunch, Bunches.Actor(ChannelLayout.Pawn, state.DefeatContent(session.Player))));
        Assert.Single(session.Sent, bunch => Same(bunch,
            Bunches.Actor(ChannelLayout.PlayerState, state.PlayerStateStatusContent(PlayerStateStatus.Defeated, finishedRound: true))));

        // Once the client is ready: the defeat music, then the end of the round. No extraction, and the body's channel stays.
        session.ComponentCall(DepartureTests.ControllerChannel, session.Player.Controller, PlayerClasses.SpectatorManagerComponent, DepartureTests.ReadyToSpectate(session));
        session.Sent.Clear();
        session.Service(at + 0.05);
        calls = DepartureTests.Calls(session);
        Assert.Equal([FunctionNames.ClientPlayMusicEvent, FunctionNames.ClientStartEndOfRound], calls.Select(call => call.Name));
        Assert.Equal(new GameplayTag(GameNames.DownedTags.SessionDefeatMusic), calls[0].Parameters[PropertyNames.MusicEvent]);
        Assert.Equal(false, calls[1].Parameters[PropertyNames.PlayerWon]);
        Assert.Matches(@"^death@\d+\.\d{3} transition@\d+\.\d{3} ready@\d+\.\d{3} end@\d+\.\d{3}$", session.Channels.Departure);
        Assert.False(session.Member.Departed);
        Assert.DoesNotContain(session.Sent, bunch => bunch is { Channel: ChannelLayout.Pawn, CloseReason: not null });
        Assert.Equal(AdminRefusal.Dead, session.Channels.Extract());
    }

    [Fact]
    public void Defeat_finalizes_inventory_with_start_loadout_and_only_safe_pocket_at_end()
    {
        (ScriptedPlayer session, double at) = Ready();
        RaidInventory inventory = session.Member.Inventory;
        Assert.True(inventory.Apply(Move(inventory.Backpack, 3, inventory.SafePouch, 0, 1)));

        Assert.True(session.Member.Vitals.Kill());
        session.Sent.Clear();
        for (int step = 0; step < 3; step++)
        {
            session.Service(at += 0.05);
        }

        Dictionary<string, object?> parameters = DepartureTests.Calls(session)
            .Single(call => call.Name == EndOfRound + FunctionNames.ClientFinalizeInventory).Parameters;
        Dictionary<string, object?> inData = Assert.IsType<Dictionary<string, object?>>(parameters[PropertyNames.InData]);
        Dictionary<string, object?> start = Assert.IsType<Dictionary<string, object?>>(inData["LoadoutStartOfRound"]);
        Dictionary<string, object?> end = Assert.IsType<Dictionary<string, object?>>(inData["LoadoutEndOfRound"]);

        // Start-of-round snapshot reflects the player's entered loadout.
        Assert.Equal(inventory.FrameAssetId, start["LoadoutFrameItemAssetId"]);
        Assert.Equal(inventory.AugmentAssetId ?? 0L, start["AugmentItemAssetId"]);
        Assert.NotEmpty(Assert.IsType<object[]>(start["Items"]));
        Assert.NotEmpty(Assert.IsType<object[]>(start["BackpackIndices"]));
        Assert.Equal(inventory.MaxWeight, start["MaxLoadoutWeight"]);

        // End-of-round snapshot on defeat clears equipped/lost containers, respects the augment break rule,
        // and keeps only the Safe Pocket item.
        Assert.Equal(inventory.FrameAssetId, end["LoadoutFrameItemAssetId"]);
        Assert.Equal(0L, end["AugmentItemAssetId"]);
        Assert.Equal(-1, end["Weapon0Index"]);
        Assert.Equal(-1, end["Weapon1Index"]);
        Assert.Equal(-1, end["ArmorIndex"]);
        Assert.Empty(Assert.IsType<object[]>(end["BackpackIndices"]));
        Assert.Empty(Assert.IsType<object[]>(end["BeltIndices"]));
        Assert.Empty(Assert.IsType<object[]>(end["AuxiliaryIndices"]));
        Assert.Equal(inventory.Items.Definitions.MaximumWeight(null), end["MaxLoadoutWeight"]);

        object[] safeIndices = Assert.IsType<object[]>(end["SafePocketIndices"]);
        Assert.Equal([0], safeIndices);
        object[] endTrees = Assert.IsType<object[]>(end["Items"]);
        Dictionary<string, object?> pocketTree = Assert.IsType<Dictionary<string, object?>>(Assert.Single(endTrees));
        Dictionary<string, object?> pocketItem = Assert.IsType<Dictionary<string, object?>>(Assert.Single(Assert.IsType<object[]>(pocketTree["Items"])));
        long expectedAssetId = session.Member.End!.Items.Single().Item.GameAssetId;
        Assert.Equal(expectedAssetId, pocketItem["ItemAssetId"]);
        Assert.Equal(1L, pocketItem["Amount"]);
        Assert.True((double)end["LoadoutWeight"]! >= 0.0);

        // DefeatContent only marks the pawn defeated and must not wipe armor/weight/containers before final snapshot.
        WorldState state = session.Raid.State;
        ChannelBunch defeatBunch = Bunches.Actor(ChannelLayout.Pawn, state.DefeatContent(session.Player));
        ChannelBunch statusOnlyBunch = Bunches.Actor(ChannelLayout.Pawn, state.PawnStatusContent(PlayerStateStatus.Defeated).Write);
        Assert.Equal(statusOnlyBunch.PayloadBits, defeatBunch.PayloadBits);
        Assert.Equal(statusOnlyBunch.Payload, defeatBunch.Payload);
    }

    [Fact]
    public void Surrendering_kills_the_player_up_or_downed_and_their_round_ends_as_a_defeat()
    {
        (ScriptedPlayer session, double at) = Ready();
        session.Call(FunctionNames.ServerSurrender, []);
        Assert.Equal(PlayerDeathCause.Surrendered, session.Member.Vitals.Death?.Cause);
        Assert.Equal(RaidOutcomes.Lost, session.Member.End?.Outcome);
        Assert.NotNull(session.Member.Body);

        session.Sent.Clear();
        for (int step = 0; step < 3; step++)
        {
            session.Service(at += 0.05);
        }

        string[] names = [.. DepartureTests.Calls(session).Select(call => call.Name)];
        Assert.Contains(FunctionNames.ClientStartEndOfRoundTransition, names);
        Assert.DoesNotContain(FunctionNames.ClientReturnToMainMenuWithTextReason, names);
        Assert.Matches(@"^death@\d+\.\d{3} transition@\d+\.\d{3}$", session.Channels.Departure);

        (ScriptedPlayer downed, _) = Ready();
        Assert.True(downed.Member.Vitals.Down());
        downed.Call(FunctionNames.ServerSurrender, []);
        Assert.Equal(PlayerDeathCause.Surrendered, downed.Member.Vitals.Death?.Cause);
    }

    [Fact]
    public void A_downed_player_who_gives_up_dies_and_a_give_up_leaves_one_up_or_dead_as_it_is()
    {
        (ScriptedPlayer session, double at) = Ready();
        session.PawnCall(FunctionNames.ServerForceSelfDeath, []);
        Assert.Equal(PlayerStateStatus.Alive, session.Member.Vitals.Status);
        Assert.False(session.Channels.IgnoredCalls.ContainsKey(FunctionNames.ServerForceSelfDeath));

        Assert.True(session.Member.Vitals.Down());
        session.Service(at += 0.05);
        session.PawnCall(FunctionNames.ServerForceSelfDeath, []);
        PlayerDeath death = Assert.IsType<PlayerDeath>(session.Member.Vitals.Death);
        Assert.Equal(PlayerDeathCause.GaveUp, death.Cause);
        Assert.Equal(RaidOutcomes.Lost, session.Member.End?.Outcome);
        for (int step = 0; step < 3; step++)
        {
            session.Service(at += 0.05);
        }

        Assert.Matches(@"^death@\d+\.\d{3} transition@\d+\.\d{3}$", session.Channels.Departure);

        session.PawnCall(FunctionNames.ServerForceSelfDeath, []);
        Assert.Same(death, session.Member.Vitals.Death);
    }

    [Fact]
    public void The_body_drops_the_carried_items_by_the_death_rules()
    {
        PlayerDownedDefinition death = TestGameData.Data.PlayerDowned;
        ItemTransform augmentRule = Assert.Single(death.DeathBrokenItemTransforms);
        ItemDefinition ruined = TestGameData.Data.Items.ByTechnicalName[augmentRule.OutputItem];
        Assert.Equal(GameNames.DeathItems.RuinedAugment, ruined.TechnicalName);
        long augment = TestGameData.AssetId(GameNames.Items.CombatMk1)!.Value;
        RaidInventory inventory = new(TestGameData.Items, InventoryTests.StandardLoadout(augment, augment));
        Assert.True(inventory.Apply(Move(inventory.Backpack, 3, inventory.SafePouch, 0, 1)));

        IReadOnlyList<ContainerItem> kept = inventory.DeathDrops(death, TestGameData.Data.Items, keepSafePocket: true);
        IReadOnlyList<ContainerItem> all = inventory.DeathDrops(death, TestGameData.Data.Items, keepSafePocket: false);

        // The raid's hand items go with their owner; the equipped augment breaks into a ruined one, the spare stays whole.
        string[] names = [.. kept.Select(item => TestGameData.Data.Items.All[item.AssetIndex].TechnicalName)];
        Assert.DoesNotContain(GameNames.Items.Unarmed, names);
        Assert.DoesNotContain(GameNames.Items.RaiderTool, names);
        Assert.Equal(1, names.Count(name => name == GameNames.DeathItems.RuinedAugment));
        Assert.Equal(1, names.Count(name => name == GameNames.Items.CombatMk1));
        Assert.All(kept, item => Assert.Null(item.ModContainerId));
        Assert.Equal(3, kept.Single(item => item.AssetIndex == TestGameData.RubberDuck.UsableIndex).Amount);
        Assert.Equal([3, 1], all.Where(item => item.AssetIndex == TestGameData.RubberDuck.UsableIndex).Select(item => item.Amount));

        // A broken item with an augment tag becomes the output item; a whole one stays.
        ContainerItem whole = kept.Single(item => item.AssetIndex == TestGameData.Data.Items.ByTechnicalName[GameNames.Items.CombatMk1].UsableIndex);
        ContainerItem made = Assert.Single(RaidInventory.DeathTransform(whole with { Durability = 0 }, death, TestGameData.Data.Items));
        Assert.Equal((ruined.UsableIndex, 1), (made.AssetIndex, made.Amount));
        Assert.Same(whole, Assert.Single(RaidInventory.DeathTransform(whole, death, TestGameData.Data.Items)));
    }

    [Fact]
    public void Another_player_opens_the_body_takes_an_item_and_the_body_keeps_the_rest()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Two();
        Assert.True(first.Member.Vitals.Kill());
        at = Run(first, second, at);
        PlayerBody body = first.Member.Body!;
        Vector3D there = first.Member.Motion!.Motion.Position;
        ulong loot = first.Raid.State.DownedInteractionsOf(first.Player).Loot;

        // A press on the body's loot opens its items among the second player's containers and the loot screen on it.
        uint frame = second.Channels.InputFrame!.Value;
        second.Input(frame, frame + 3, loot, loot, there);
        second.Sent.Clear();
        second.Service(at += 0.1);
        second.Service(at += 0.1);
        RaidInventory inventory = second.Member.Inventory;
        int open = Assert.IsType<int>(inventory.OpenLoot);
        Assert.Equal(body.Items, inventory.LootItems);
        Assert.Equal((43L, 1), (body.Looter, second.Channels.BodyOpens));
        Assert.NotNull(body.OpenedAt);
        Assert.Contains(second.Sent, bunch => Same(bunch, Bunches.Actor(ChannelLayout.Pawn,
            second.Raid.State.InteractorCall(second.Player, FunctionNames.ClientOpenUiInteractionScreen, loot, DownedProtocol.LootInteractionClass).Write)));
        ChannelBunch shown = Bunches.Actor(PawnChannel(first, 0), writer =>
        {
            second.Raid.State.BodyContainerContent(first.Player, open, ItemContainerSoundState.OpenedSearching).Write(writer);
            second.Raid.State.DownedInteractionContent(loot, true, CurrentInteractionState.Ongoing).Write(writer);
        });
        Assert.Contains(second.Sent, bunch => Same(bunch, shown));

        // Once the search revealed every item: taking the duck into the backpack, then closing the looting menu, the body
        // keeps the rest.
        int[] occupied = Occupied(second);
        at += LootInteractionDefaults.OpenDelaySeconds + occupied.Length + 1;
        second.Service(at);
        Assert.Equal(occupied, ShownSlots(second));
        int duck = Enumerable.Range(0, inventory.LootItems.Count).First(slot => inventory.LootItems[slot]?.AssetIndex == TestGameData.RubberDuck.UsableIndex);
        int free = Enumerable.Range(0, inventory.Containers[inventory.Backpack].Items.Count).First(slot => inventory.Containers[inventory.Backpack].Items[slot] is null);
        Assert.True(inventory.Apply(Move(open, duck, inventory.Backpack, free)));
        second.Input(frame + 3, frame + 6, 0, loot, there, request: MenuClosed);
        second.Service(at + 0.1);
        Assert.Null(inventory.OpenLoot);
        Assert.Null(body.Looter);
        Assert.Null(body.Items[duck]);
        Assert.Equal(TestGameData.RubberDuck.UsableIndex, (int?)inventory.Containers[inventory.Backpack].Items[free]?.AssetIndex);
    }

    [Theory]
    [InlineData("downed")]
    [InlineData("stunned")]
    [InlineData("pushed")]
    public void A_body_closes_when_the_player_who_searches_it_goes_down_or_is_stunned_or_pushed(string what)
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Two();
        Assert.True(first.Member.Vitals.Kill());
        at = Run(first, second, at);
        OpenBody(first, second, ref at);
        Stay();
        Assert.NotNull(second.Member.Inventory.OpenLoot);

        second.Suffer(what);
        Stay();

        Assert.Null(second.Member.Inventory.OpenLoot);
        return;

        void Stay()
        {
            uint frame = second.Channels.InputFrame!.Value;
            second.Input(frame, frame + 3, focus: first.Raid.State.DownedInteractionsOf(first.Player).Loot, position: first.Member.Motion!.Motion.Position);
            second.Service(at += 0.1);
        }
    }

    [Fact]
    public void A_quieter_search_of_a_body_is_sent_with_its_volume()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Two(ThreeItemLoadout());
        second.Member.LootReveal = new LootRevealModifiers(Volume: 0.5);
        Assert.True(first.Member.Vitals.Kill());
        at = Run(first, second, at);
        second.Sent.Clear();
        OpenBody(first, second, ref at);
        int open = second.Member.Inventory.OpenLoot!.Value;
        WorldState state = first.Raid.State;
        Assert.Contains(second.Sent, bunch => Same(bunch, Bunches.Actor(PawnChannel(first, 0), writer =>
        {
            state.BodyContainerContent(first.Player, open, ItemContainerSoundState.OpenedSearching, 0.5).Write(writer);
            state.DownedInteractionContent(state.DownedInteractionsOf(first.Player).Loot, true, CurrentInteractionState.Ongoing).Write(writer);
        })));
        Assert.NotEqual(state.BodyContainerContent(first.Player, open, ItemContainerSoundState.OpenedSearching).Content.Payload,
            state.BodyContainerContent(first.Player, open, ItemContainerSoundState.OpenedSearching, 0.5).Content.Payload);
    }

    [Fact]
    public void The_other_players_hear_a_body_being_searched_as_loud_as_its_looter_searches()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Two(ThreeItemLoadout());
        ScriptedPlayer third = new(first, 44);
        third.Possess();
        (_, at) = third.Settle(30, at);
        ScriptedPlayer[] players = [first, second, third];
        at = Run(players, at + SpawnInEffect.Seconds);
        second.Member.LootReveal = new LootRevealModifiers(Volume: 0.5);
        Assert.True(first.Member.Vitals.Kill());
        at = Run(players, at);
        int channel = PawnChannel(first, 0);
        third.Sent.Clear();

        OpenBody(first, second, ref at);
        third.Service(at += 0.1);
        third.Service(at += 0.1);
        Assert.Equal([ItemContainerSoundState.OpenedSearching], Heard());

        // The search ends once everything is revealed, and the sound with the looter's menu.
        third.Sent.Clear();
        second.Service(at += 60);
        third.Service(at += 0.1);
        third.Service(at += 0.1);
        Assert.Equal([ItemContainerSoundState.Opened], Heard());
        third.Sent.Clear();
        CloseBody(first, second, at += 0.1);
        third.Service(at += 0.1);
        third.Service(at += 0.1);
        Assert.Equal([ItemContainerSoundState.None], Heard(1));

        // A louder search of the same body is heard at its own volume, not the quiet one's.
        second.Member.LootReveal = new LootRevealModifiers();
        third.Sent.Clear();
        OpenBody(first, second, ref at);
        third.Service(at += 0.1);
        third.Service(at + 0.1);
        Assert.Equal([ItemContainerSoundState.Opened], Heard(1));
        return;

        // The sounds of the body the third player's client was sent, at a volume.
        ItemContainerSoundState[] Heard(double volume = 0.5) =>
        [
            .. third.Sent.SelectMany(bunch => Enum.GetValues<ItemContainerSoundState>().Where(sound =>
                Same(bunch, Bunches.Actor(channel, first.Raid.State.BodyContainerContent(first.Player, null, sound, volume).Write)))),
        ];
    }

    [Fact]
    public void A_body_that_vanishes_while_it_is_searched_closes_and_is_heard_again_once_it_shows()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Two(ThreeItemLoadout());
        ScriptedPlayer third = new(first, 44);
        third.Possess();
        (_, at) = third.Settle(30, at);
        ScriptedPlayer[] players = [first, second, third];
        at = Run(players, at + SpawnInEffect.Seconds);
        Assert.True(first.Member.Vitals.Kill());
        at = Run(players, at);
        OpenBody(first, second, ref at);
        at = Run(players, at);

        first.Channels.Vanish(true, out _);
        at = Run(players, at);
        Assert.Null(second.Member.Inventory.OpenLoot);
        Assert.Null(first.Member.Body!.Looter);

        first.Channels.Vanish(false, out _);
        at = Run(players, at);
        third.Sent.Clear();
        OpenBody(first, second, ref at);
        Run(players, at);
        Assert.Contains(third.Sent, bunch => Same(bunch, Bunches.Actor(PawnChannel(first, 0),
            first.Raid.State.BodyContainerContent(first.Player, null, ItemContainerSoundState.OpenedSearching).Write)));
    }

    [Fact]
    public void The_body_opens_with_its_items_hidden_and_reveals_them_with_a_containers_default_timing()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Two(ThreeItemLoadout());
        Assert.True(first.Member.Vitals.Kill());
        at = Run(first, second, at);
        // A body has no lid: like a container whose search sets no delay, it is searched from its opening.
        const double Delay = LootInteractionDefaults.OpenDelaySeconds;
        int pawnChannel = PawnChannel(first, 0);

        // Every item is hidden at the opening, the lowest occupied slot being searched first, and the search sounds.
        second.Sent.Clear();
        double opened = OpenBody(first, second, ref at);
        int[] occupied = Occupied(second);
        Assert.Equal(3, occupied.Length);
        Assert.Empty(ShownSlots(second));
        Assert.Equal(ItemSearchStatus.HiddenSearching, second.Member.Inventory.LootSearchStatuses![occupied[0]]);
        int open = second.Member.Inventory.OpenLoot!.Value;
        Assert.Contains(second.Sent, bunch => Same(bunch, Bunches.Actor(pawnChannel, writer =>
        {
            first.Raid.State.BodyContainerContent(first.Player, open, ItemContainerSoundState.OpenedSearching).Write(writer);
            first.Raid.State.DownedInteractionContent(first.Raid.State.DownedInteractionsOf(first.Player).Loot, true, CurrentInteractionState.Ongoing).Write(writer);
        })));

        // Each item takes one reveal time, lowest slot first; the search sound stops after the last.
        for (int count = 1; count <= occupied.Length; count++)
        {
            double due = opened + Delay + (count * ItemRevealTime.Default.Seconds);
            second.Service(due - Early);
            Assert.Equal(occupied[..(count - 1)], ShownSlots(second));
            second.Service(due + Late);
            Assert.Equal(occupied[..count], ShownSlots(second));
        }

        Assert.Contains(second.Sent, bunch => Same(bunch,
            Bunches.Actor(pawnChannel, first.Raid.State.BodyContainerContent(first.Player, null, ItemContainerSoundState.Opened).Write)));
    }

    [Fact]
    public void A_reopened_body_shows_what_its_looter_saw_and_searches_the_rest()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Two(ThreeItemLoadout());
        Assert.True(first.Member.Vitals.Kill());
        at = Run(first, second, at);
        const double Delay = LootInteractionDefaults.OpenDelaySeconds;

        // One item revealed, then the looting menu closes: the search stops there.
        double opened = OpenBody(first, second, ref at);
        int[] occupied = Occupied(second);
        second.Service(at = opened + Delay + ItemRevealTime.Default.Seconds + Late);
        Assert.Equal(occupied[..1], ShownSlots(second));
        CloseBody(first, second, at += 0.1);

        // The reopen shows that item at once and searches the next one, as a container's reopen does.
        opened = OpenBody(first, second, ref at);
        Assert.Equal(occupied[..1], ShownSlots(second));
        Assert.Equal(ItemSearchStatus.HiddenSearching, second.Member.Inventory.LootSearchStatuses![occupied[1]]);
        second.Service(opened + Delay + ItemRevealTime.Default.Seconds - Early);
        Assert.Equal(occupied[..1], ShownSlots(second));
        second.Service(opened + Delay + ItemRevealTime.Default.Seconds + Late);
        Assert.Equal(occupied[..2], ShownSlots(second));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_body_is_free_again_once_its_looter_is_dropped(bool halfChanged)
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Two(ThreeItemLoadout());
        Assert.True(first.Member.Vitals.Kill());
        at = Run(first, second, at);
        OpenBody(first, second, ref at);
        PlayerBody body = first.Member.Body!;
        Assert.Equal(43, body.Looter);

        // A failure may leave the inventory without the body the player's loot still has open.
        if (halfChanged)
        {
            second.Member.Inventory.CloseWorldContainer();
            Assert.Single(Assert.Throws<AggregateException>(() => second.Channels.Closed()).InnerExceptions);
        }
        else
        {
            second.Channels.Closed();
        }

        Assert.Null(body.Looter);
        Assert.Equal(3, body.Items.Count(item => item is not null));
    }

    [Fact]
    public void Each_looter_searches_the_body_on_their_own_one_at_a_time()
    {
        ScriptedPlayer first = new(loadout: ThreeItemLoadout());
        ScriptedPlayer second = new(first, 43);
        ScriptedPlayer third = new(first, 44);
        ScriptedPlayer[] players = [first, second, third];
        foreach (ScriptedPlayer player in players)
        {
            player.Possess();
        }

        double at = 101;
        foreach (ScriptedPlayer player in players)
        {
            (_, at) = player.Settle(30, at);
        }

        at = Run(players, at + SpawnInEffect.Seconds);
        Assert.True(first.Member.Vitals.Kill());
        at = Run(players, at);
        const double Delay = LootInteractionDefaults.OpenDelaySeconds;

        // The second player sees two items; the third cannot open the body meanwhile.
        double opened = OpenBody(first, second, ref at);
        int[] occupied = Occupied(second);
        second.Service(at = opened + Delay + (2 * ItemRevealTime.Default.Seconds) + Late);
        Assert.Equal(occupied[..2], ShownSlots(second));
        Assert.False(PressBody(first, third, ref at));
        CloseBody(first, second, at += 0.1);

        // The third player's search starts from the first item, whatever the second one saw.
        opened = OpenBody(first, third, ref at);
        Assert.Empty(ShownSlots(third));
        third.Service(at = opened + Delay + ItemRevealTime.Default.Seconds + Late);
        Assert.Equal(occupied[..1], ShownSlots(third));
        CloseBody(first, third, at += 0.1);

        // The second player still has the two items it saw.
        OpenBody(first, second, ref at);
        Assert.Equal(occupied[..2], ShownSlots(second));
    }

    [Fact]
    public void The_body_stays_for_the_others_after_its_player_leaves()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Two();
        int pawnChannel = PawnChannel(first, 0);
        Assert.True(first.Member.Vitals.Kill());
        at = Run(first, second, at);
        first.Channels.Closed();
        Assert.True(first.Member.Left);

        second.Sent.Clear();
        Run(first, second, at);
        Assert.DoesNotContain(second.Sent, bunch => bunch.Channel == pawnChannel && bunch.CloseReason is not null);
        Assert.False(first.Raid.Ended);
    }

    [Fact]
    public void A_player_who_leaves_alive_is_killed_in_place_and_leaves_a_body()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = Two();
        int pawnChannel = PawnChannel(first, 0);
        first.Worlds.Leave(first.Raid.MatchId, [42]);
        Assert.True(first.Member.Left);
        Assert.Equal(RaidOutcomes.Lost, first.Member.End?.Outcome);

        first.Raid.Tick(at += 0.1);
        Assert.True(first.Member.Vitals.IsDead);
        Assert.Equal(PlayerDeathCause.Abandoned, first.Member.Vitals.Death?.Cause);
        // The Safe Pocket went home with the leave, so the body does not hold it.
        Assert.NotNull(first.Member.Body);

        second.Sent.Clear();
        for (int step = 0; step < 10; step++)
        {
            second.Service(at += 0.1);
        }

        Assert.DoesNotContain(second.Sent, bunch => bunch.Channel == pawnChannel && bunch.CloseReason is not null);
        Assert.Contains(second.Sent, bunch => BunchBits.StartsWith(bunch, Bunches.Actor(pawnChannel, first.Raid.State.PawnStatusContent(PlayerStateStatus.Dead))));
    }

    // A possessed player past the spawn-in effect, with its abilities granted.
    internal static (ScriptedPlayer Session, double At) Ready()
    {
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout());
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);
        for (int step = 0; step < 10; step++)
        {
            session.Input(frame, frame + 3, position: session.Member.Spawn.Location);
            session.Service(at = Math.Max(at + 0.1, 100 + SpawnInEffect.Seconds + (0.1 * step)));
            frame += 3;
        }

        return (session, at);
    }

    // A loadout that leaves three items in its body: the duck, the equipped augment (ruined) and a spare augment.
    private static PlayerLoadout ThreeItemLoadout()
    {
        long augment = TestGameData.AssetId(GameNames.Items.CombatMk1)!.Value;
        return InventoryTests.StandardLoadout(augment, augment);
    }

    // Two settled players, each seeing the other, with the loadouts given; the first carries the standard one without.
    internal static (ScriptedPlayer First, ScriptedPlayer Second, double At) Two(PlayerLoadout? loadout = null, RaidGameData? gameData = null, PlayerLoadout? secondLoadout = null)
    {
        ScriptedPlayer first = new(loadout: loadout ?? InventoryTests.StandardLoadout(), gameData: gameData);
        ScriptedPlayer second = new(first, 43, secondLoadout);
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101);
        (_, at) = second.Settle(30, at);
        return (first, second, Run(first, second, at + SpawnInEffect.Seconds));
    }

    internal static double Run(ScriptedPlayer first, ScriptedPlayer second, double at) => Run([first, second], at);

    private static double Run(IReadOnlyList<ScriptedPlayer> players, double at)
    {
        for (int step = 0; step < 10; step++)
        {
            foreach (ScriptedPlayer player in players)
            {
                player.Service(at += 0.1);
            }
        }

        return at;
    }

    // The looter presses the loot of the dead first player's body anew (a frame without the press first, so an earlier
    // press does not count as held) and is serviced until the body opens, for at most a second. Returns whether it
    // opened; at is then the time it did.
    internal static bool PressBody(ScriptedPlayer first, ScriptedPlayer looter, ref double at)
    {
        ulong loot = first.Raid.State.DownedInteractionsOf(first.Player).Loot;
        Vector3D there = first.Member.Motion!.Motion.Position;
        uint frame = looter.Channels.InputFrame!.Value;
        looter.Input(frame, frame + 1, 0, loot, there, request: PendulumInput.LastInteractionSuccessfulFlag);
        looter.Input(frame + 1, frame + 4, loot, loot, there);
        for (int step = 0; step < 10 && looter.Member.Inventory.OpenLoot is null; step++)
        {
            looter.Service(at += 0.1);
        }

        return looter.Member.Inventory.OpenLoot is not null;
    }

    // The looter opens the dead first player's body; returns the time it opened.
    internal static double OpenBody(ScriptedPlayer first, ScriptedPlayer looter, ref double at)
    {
        Assert.True(PressBody(first, looter, ref at));
        return at;
    }

    // The looter closes its looting menu on the open body.
    internal static void CloseBody(ScriptedPlayer first, ScriptedPlayer looter, double at)
    {
        ulong loot = first.Raid.State.DownedInteractionsOf(first.Player).Loot;
        uint frame = looter.Channels.InputFrame!.Value;
        looter.Input(frame, frame + 3, 0, loot, first.Member.Motion!.Motion.Position, request: MenuClosed);
        looter.Service(at);
        Assert.Null(looter.Member.Inventory.OpenLoot);
    }

    [Fact]
    public void Releasing_a_body_resets_its_search_sound()
    {
        PlayerBody body = new(0, [], 0);
        Assert.True(body.TryOpen(10, 1, 1));
        body.PlaySearch(10, ItemContainerSoundState.Opening, 0.5);
        Assert.Equal((ItemContainerSoundState.Opening, 0.5), body.Sound);

        body.Release(20);
        Assert.Equal(10, body.Looter);
        Assert.Equal((ItemContainerSoundState.Opening, 0.5), body.Sound);

        body.Release(10);
        Assert.Null(body.Looter);
        Assert.Equal(PlayerBody.Silent, body.Sound);
    }

    // The occupied slots of the body the looter has open.
    private static int[] Occupied(ScriptedPlayer looter)
    {
        IReadOnlyList<ContainerItem?> items = looter.Member.Inventory.LootItems;
        return [.. Enumerable.Range(0, items.Count).Where(slot => items[slot] is not null)];
    }

    // The occupied slots of the body the looter has open that show their items.
    private static int[] ShownSlots(ScriptedPlayer looter)
    {
        IReadOnlyList<ItemSearchStatus>? statuses = looter.Member.Inventory.LootSearchStatuses;
        return [.. Occupied(looter).Where(slot => statuses is null || statuses[slot] == ItemSearchStatus.Shown)];
    }

    // The channel of a raid player's character on the other players' connections.
    private static int PawnChannel(ScriptedPlayer session, int player) => session.Raid.Channels.ObservedState(player) + 1;

    private static InventoryCommand Move(int fromContainer, int fromSlot, int toContainer, int toSlot, int amount = 0) =>
        RaidEndTests.Move(fromContainer, checked((ushort)fromSlot), toContainer, checked((ushort)toSlot), amount);

    // A call on the player controller as the server sends it.
    private static ChannelBunch ControllerCall(ScriptedPlayer session, string function, Dictionary<string, object?> parameters) =>
        Bunches.Actor(ChannelLayout.Controller, session.Raid.State.Replication.Calls().Call(PlayerClasses.PlayerController.Class, function, parameters, RpcDirection.Client));

    private static bool Same(ChannelBunch bunch, ChannelBunch expected) =>
        !bunch.PackageExports && bunch.Channel == expected.Channel && bunch.PayloadBits == expected.PayloadBits
        && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload);
}
