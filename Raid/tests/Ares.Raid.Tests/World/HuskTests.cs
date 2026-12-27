using System.Globalization;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Players at the wrecks of ARCs of a made-up map, through their connections.</summary>
public sealed class HuskTests
{
    private const string Cell = "/Game/Synthetic/Cells/Husks";
    private const int Rocketeer = 0;
    private const int Baron = 1;
    private const int Pile = 2;

    private static readonly Lazy<RaidGameData> s_raid = new(() => SyntheticHarvester.EmptyMap(Cell, content => content with { Husks = Design(SyntheticHarvester.Start) }),
        LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The map gives every wreck two interactions, and a client offers both until it hears otherwise.</summary>
    [Fact]
    public void A_client_offers_one_prompt_of_each_wreck()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        At(raid, player, Rocketeer);
        Assert.Equal("ready=3 breached=0 opened=0 cancelled=0", player.Channels.Husks);
        Assert.Equal((CurrentInteractionState.Disabled, CurrentInteractionState.Idle), Prompts(player, Rocketeer));
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.Disabled), Prompts(player, Baron));
        Assert.Equal((CurrentInteractionState.Disabled, CurrentInteractionState.Idle), Prompts(player, Pile));
        Assert.Equal((ulong)LootActivityState.Idle, LootState(player, Rocketeer));

        // The one that is switched off does nothing.
        raid.Press(player, Use(player, Rocketeer, null));
        raid.Run(8);
        Assert.Equal((LootActivityState.Idle, null), (player.Raid.Husks!.Get(Rocketeer).Loot, player.Raid.Husks.Get(Rocketeer).Hold));
        Assert.Null(player.Member.Inventory.OpenLoot);
    }

    [Fact]
    public void A_player_pries_a_wreck_open_and_the_next_one_searches_it_at_once()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        HuskStates husks = player.Raid.Husks!;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        ulong search = At(raid, player, Rocketeer);
        At(raid, other, Rocketeer);
        raid.Press(player, search);
        raid.Run(1 + 4);
        Assert.Null(player.Member.Inventory.OpenLoot);
        Assert.Equal((CurrentInteractionState.Disabled, CurrentInteractionState.Ongoing), Prompts(other, Rocketeer));

        // Nobody else gets at it meanwhile.
        raid.Press(other, search);
        raid.Run(1.5);
        Assert.NotNull(player.Member.Inventory.OpenLoot);
        Assert.Null(other.Member.Inventory.OpenLoot);
        Assert.Contains(player.Member.Inventory.LootItems, item => item is not null);
        Assert.Equal(LootActivityState.LootOpened, husks.Get(Rocketeer).Loot);
        Assert.All((ScriptedPlayer[])[player, other], seen => Assert.Equal((ulong)LootActivityState.LootOpened, LootState(seen, Rocketeer)));

        raid.CloseMenu(player);
        raid.Run(0.5);
        Assert.Null(player.Member.Inventory.OpenLoot);
        Assert.Equal((CurrentInteractionState.Disabled, CurrentInteractionState.SuccessIdle), Prompts(other, Rocketeer));
        raid.Press(other, search);
        raid.Run(1 + 0.5);
        Assert.NotNull(other.Member.Inventory.OpenLoot);
        Assert.Equal(("ready=3 breached=0 opened=1 cancelled=0", "ready=3 breached=0 opened=0 cancelled=0"), (player.Channels.Husks, other.Channels.Husks));
    }

    [Fact]
    public void The_hatch_of_a_Baron_is_breached_before_anyone_can_search_it()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        ulong search = At(raid, player, Baron);
        raid.Press(player, search);
        raid.Run(1);
        Assert.Null(player.Member.Inventory.OpenLoot);

        BunkerInteraction breach = player.Raid.Husks!.Model(Baron).Breach!.Interaction;
        raid.Press(player, Use(player, Baron, null));
        raid.Run(breach.AlignmentSeconds + breach.HoldSeconds - 0.5);
        Assert.Equal((CurrentInteractionState.Ongoing, CurrentInteractionState.Disabled), Prompts(player, Baron));
        raid.Run(1 + PlayerChannels.BreachEndingSeconds);
        Assert.Equal((CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Idle), Prompts(player, Baron));
        Assert.Equal((ulong)LootActivityState.Unlocked, LootState(player, Baron));
        Assert.Null(player.Member.Inventory.OpenLoot);

        raid.Press(player, search);
        raid.Run(1);
        Assert.NotNull(player.Member.Inventory.OpenLoot);
        Assert.Equal((ulong)LootActivityState.LootOpened, LootState(player, Baron));
        Assert.Equal("ready=3 breached=1 opened=1 cancelled=0", player.Channels.Husks);
    }

    [Fact]
    public void Two_players_search_different_wrecks_of_a_pile()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        ulong first = At(raid, player, Pile);
        ulong second = At(raid, other, Pile, 1);
        Assert.NotEqual(first, second);
        raid.Press(player, first);
        raid.Press(other, second);
        raid.Run(6);
        Assert.NotNull(player.Member.Inventory.OpenLoot);
        Assert.NotNull(other.Member.Inventory.OpenLoot);
        Assert.Equal((1, 1), (Opened(player), Opened(other)));
        return;

        static int Opened(ScriptedPlayer player) => player.Channels.Husks.Contains("opened=1", StringComparison.Ordinal) ? 1 : 0;
    }

    [Theory]
    [InlineData(Rocketeer, "moves")]
    [InlineData(Rocketeer, "downed")]
    [InlineData(Rocketeer, "stunned")]
    [InlineData(Rocketeer, "disconnected")]
    [InlineData(Baron, "moves")]
    [InlineData(Baron, "downed")]
    [InlineData(Baron, "stunned")]
    [InlineData(Baron, "disconnected")]
    public void Whoever_is_torn_away_from_a_wreck_leaves_it_to_the_others(int husk, string what)
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        HuskStates husks = player.Raid.Husks!;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        ulong interaction = husk == Baron ? Use(player, husk, null) : Use(player, husk, 0);
        At(raid, player, husk);
        At(raid, other, husk);
        raid.Press(player, interaction);
        raid.Run(2.5);
        Assert.Equal(player.Member.Id, UsedBy());

        switch (what)
        {
            case "moves":
                raid.Move(player);
                break;
            case "disconnected":
                raid.Disconnect(player);
                break;
            default:
                player.Suffer(what);
                break;
        }

        raid.Run(0.5);
        Assert.Null(UsedBy());
        Assert.Equal(LootActivityState.Idle, husks.Get(husk).Loot);
        if (husk == Baron)
        {
            // The next one goes on where this breach stopped, and their client shows it.
            Assert.InRange(Convert.ToDouble(Shown(other, husk, interaction, MultiProbeClasses.InteractionClass)[PropertyNames.PersistedTime], CultureInfo.InvariantCulture), 0.5, 2.5);
        }

        raid.Press(other, interaction);
        raid.Run(1);
        Assert.Equal(other.Member.Id, UsedBy());
        return;

        long? UsedBy() => husk == Baron ? husks.Get(husk).Hold?.Player : husks.Get(husk).Containers[0].Shared.Player;
    }

    [Fact]
    public void Who_comes_later_gets_the_wrecks_as_they_are()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer first = raid.First;
        raid.Press(first, At(raid, first, Rocketeer));
        raid.Run(6.5);
        Assert.NotNull(first.Member.Inventory.OpenLoot);
        raid.CloseMenu(first);
        raid.Run(0.5);

        ScriptedPlayer late = raid.Join(43);
        late.Member.Vanished = true;
        At(raid, late, Rocketeer);
        RaidWorld world = first.Raid;
        for (int husk = 0; husk < world.Husks!.Count; husk++)
        {
            int channel = world.Channels.Husks.Channel(husk);
            ChannelBunch open = Assert.Single(late.Sent, bunch => bunch.Channel == channel && bunch.Opened);
            Assert.Equal(world.HuskCatalog!.OpenBunch(husk, channel, open.Sequence!.Value, new HuskView(world.Husks.Get(husk))).Payload, open.Payload);
        }

        Assert.Equal((CurrentInteractionState.Disabled, CurrentInteractionState.SuccessIdle), Prompts(late, Rocketeer));
        Assert.Equal((ulong)LootActivityState.LootOpened, LootState(late, Rocketeer));

        // It is open: no hold, no tool.
        Dictionary<string, object?> search = Shown(late, Rocketeer, Use(late, Rocketeer, 0), HarvesterClasses.SearchClass);
        Assert.Equal((true, false), (search[PropertyNames.HasBeenOpened], search[PropertyNames.EquipRaiderToolDuringInitialization]));
    }

    [Fact]
    public void A_client_without_the_level_has_no_wrecks()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        Assert.Equal("ready=0 breached=0 opened=0 cancelled=0", player.Channels.Husks);
        ulong search = At(raid, player, Rocketeer);
        Assert.Equal(3, player.Raid.Husks!.Count);
        player.ReportVisible((Cell, false, false));
        raid.Run(1);
        Assert.Equal("ready=0 breached=0 opened=0 cancelled=0", player.Channels.Husks);
        raid.Press(player, search);
        raid.Run(1);
        Assert.Null(player.Raid.Husks.Get(Rocketeer).Containers[0].Shared.Player);
    }

    private static Husks Design(Vector3D start)
    {
        string above = SyntheticHarvester.Animation("DA_InteractionAnimation_PryFromAbove");
        string below = SyntheticHarvester.Animation("DA_InteractionAnimation_PryFromBelow");
        return new Husks(
            [
                new HuskModel("Rocketeer", null, [Container("LootInteraction", "ItemContainerComponent", 1, 4.5, "Loot.Activity.Husk.Rocketeer", below)]),
                new HuskModel("Baron", new HuskBreach(new BunkerInteraction(StandardInteractionType.Hold, 8, 1, above[..above.IndexOf('.', StringComparison.Ordinal)]), KeepsProgress: true, "DA_BreachItemSelection_ARC"),
                    [Container("LootInteraction", "ItemContainerComponent", 0.5, 0, "Loot.Activity.Husk", null)]),
                new HuskModel("Pile", null,
                [
                    Container("LootInteraction", "ItemContainerComponent", 0.5, 5, "Loot.Activity.Husk.Rocketeer", above),
                    Container("LootInteraction1", "ItemContainerComponent1", 0.5, 5, "Loot.Activity.Husk.Wasp", above),
                ]),
            ],
            [
                new Husk(Cell, null, "Husk_Rocketeer", Rocketeer, null, [Place(0, 0)]),
                new Husk(Cell, null, "Husk_Baron", Baron, Place(1000, 0), [Place(1000, 100)]),
                new Husk(Cell, null, "Husk_Pile", Pile, null, [Place(2000, 0), Place(2000, 100)]),
            ]);

        HuskPlace Place(double x, double y) => new(new Vector3D(start.X + x, start.Y + 1000 + y, start.Z), 90);
    }

    private static HuskContainer Container(string search, string items, double alignment, double hold, string lootType, string? animation) =>
        new(new BeaconContainer(search, items, default, alignment, null, hold, false, hold > 0, null, animation, lootType, 8, []), HoldsEverySearch: false);

    // A player who has not possessed their character yet, and whom ARCs leave alone.
    private static ScriptedPlayer Player()
    {
        _ = RealGameData.Require();
        return new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(), gameData: s_raid.Value) { Member = { Vanished = true } };
    }

    // Puts a player at a container of a wreck, with its level; the interaction there.
    private static ulong At(ScriptedRaiders raid, ScriptedPlayer player, int husk, int container = 0)
    {
        raid.StandAt(player, player.Raid.Husks!.Design(husk).Searches[container].Location);
        player.ReportVisible((Cell, true, false));
        raid.Run(1);
        return Use(player, husk, container);
    }

    private static ulong Use(ScriptedPlayer player, int husk, int? container) => player.Raid.HuskCatalog!.Interaction(new HuskTarget(husk, container));

    // The two interactions as a client shows them: the hatch's and the first container's.
    private static (CurrentInteractionState Breach, CurrentInteractionState Search) Prompts(ScriptedPlayer player, int husk)
    {
        return (State(null, MultiProbeClasses.InteractionClass), State(0, HarvesterClasses.SearchClass));

        CurrentInteractionState State(int? container, string type) =>
            (CurrentInteractionState)Assert.IsType<ulong>(Shown(player, husk, Use(player, husk, container), type)[PropertyNames.CurrentInteractionState]);
    }

    // Whether a client shows a wreck open.
    private static object? LootState(ScriptedPlayer player, int husk)
    {
        ulong component = Assert.Single(player.Sent.Where(bunch => bunch.Channel == player.Raid.Channels.Husks.Channel(husk) && bunch.Opened).SelectMany(ShownComponents.Read).Select(content => content.Guid)
            .Where(guid => guid != Use(player, husk, null)).Take(1));
        return Shown(player, husk, component, HarvesterClasses.LootStateClass)[PropertyNames.LootState];
    }

    private static Dictionary<string, object?> Shown(ScriptedPlayer player, int husk, ulong component, string type)
    {
        int channel = player.Raid.Channels.Husks.Channel(husk);
        return ShownComponents.Members(player.Sent.Where(bunch => bunch.Channel == channel), component, type);
    }
}
