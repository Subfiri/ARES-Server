using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Players at a crashed ARC Courier and Probe on a made-up map, through their connections.</summary>
public sealed class CrashedArcTests
{
    private const string Cell = "/Game/Synthetic/Cells/CrashedArcs";
    private const int Courier = 0;
    private const int Probe = 1;

    // The Probe lies this far from where the raid starts, too far away to be relevant at the Courier.
    private const double Away = CrashedArcClasses.NetCullDistance + 2000;

    private static readonly Lazy<RaidGameData> s_raid = new(() => SyntheticHarvester.EmptyMap(Cell, content => content with
    {
        CrashedArcSpawners = [Spawner(CrashedArcClasses.Courier, 1000), Spawner(CrashedArcClasses.Probe, Away)],
    }), LazyThreadSafetyMode.ExecutionAndPublication);

    [Fact]
    public void A_client_gets_a_wreck_once_the_player_comes_near_and_keeps_it()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        At(raid, player, Courier);
        Assert.Equal("ready=1 breached=0 opened=0 cancelled=0", player.Channels.CrashedArcs);
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.Disabled), Prompts(player, Courier));
        Assert.Equal(LootActivityState.Idle, LootState(player, Courier));
        Assert.Empty(Shown(player, Use(player, Probe, null), MultiProbeClasses.InteractionClass));

        At(raid, player, Probe);
        Assert.Equal("ready=2 breached=0 opened=0 cancelled=0", player.Channels.CrashedArcs);
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.Disabled), Prompts(player, Probe));
        Assert.DoesNotContain(player.Sent, bunch => player.Raid.Channels.CrashedArcs.Contains(bunch.Channel) && bunch.CloseReason is not null);
    }

    [Theory]
    [InlineData(Courier)]
    [InlineData(Probe)]
    public void A_wreck_is_breached_then_anyone_can_search_it(int wreck)
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        At(raid, player, wreck);
        At(raid, other, wreck);
        ulong search = Use(player, wreck, 0);
        raid.Press(player, search);
        raid.Run(1);
        Assert.Null(player.Member.Inventory.OpenLoot);

        BunkerInteraction breach = Wrecks(player).Model(wreck).Breach!.Interaction;
        raid.Press(player, Use(player, wreck, null));
        raid.Run(breach.AlignmentSeconds + breach.HoldSeconds - 0.5);
        Assert.Equal((CurrentInteractionState.Ongoing, CurrentInteractionState.Disabled), Prompts(other, wreck));
        raid.Run(1 + PlayerChannels.BreachEndingSeconds);
        Assert.All((ScriptedPlayer[])[player, other], seen =>
        {
            Assert.Equal((CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Idle), Prompts(seen, wreck));
            Assert.Equal(LootActivityState.Unlocked, LootState(seen, wreck));
        });

        // It is not the one who breached it who searches it here.
        raid.Press(other, search);
        raid.Run(1.5);
        Assert.Null(player.Member.Inventory.OpenLoot);
        Assert.NotNull(other.Member.Inventory.OpenLoot);
        Assert.Contains(other.Member.Inventory.LootItems, item => item is not null);
        Assert.Equal(LootActivityState.LootOpened, LootState(player, wreck));
        Assert.Contains("breached=1 opened=0", player.Channels.CrashedArcs, StringComparison.Ordinal);
        Assert.Contains("breached=0 opened=1", other.Channels.CrashedArcs, StringComparison.Ordinal);

        raid.CloseMenu(other);
        raid.Run(0.5);
        raid.Press(player, search);
        raid.Run(1.5);
        Assert.NotNull(player.Member.Inventory.OpenLoot);
    }

    [Theory]
    [InlineData("moves")]
    [InlineData("downed")]
    [InlineData("disconnected")]
    public void Whoever_is_torn_away_from_a_breach_leaves_it_to_the_others(string what)
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        At(raid, player, Courier);
        At(raid, other, Courier);
        HuskStates wrecks = Wrecks(player);
        ulong hatch = Use(player, Courier, null);
        raid.Press(player, hatch);
        raid.Run(4);
        Assert.Equal(player.Member.Id, wrecks.Get(Courier).Hold?.Player);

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
        Assert.Equal((LootActivityState.Idle, null), (wrecks.Get(Courier).Loot, wrecks.Get(Courier).Hold));
        Assert.InRange(wrecks.Get(Courier).KeptSeconds, 1, 4);
        raid.Press(other, hatch);
        raid.Run(1);
        Assert.Equal(other.Member.Id, wrecks.Get(Courier).Hold?.Player);
    }

    [Fact]
    public void Who_comes_later_gets_the_wreck_as_it_is()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer first = raid.First;
        At(raid, first, Courier);
        BunkerInteraction breach = Wrecks(first).Model(Courier).Breach!.Interaction;
        raid.Press(first, Use(first, Courier, null));
        raid.Run(breach.AlignmentSeconds + breach.HoldSeconds + 2);
        Assert.Equal(LootActivityState.Unlocked, LootState(first, Courier));

        ScriptedPlayer late = raid.Join(43);
        late.Member.Vanished = true;
        At(raid, late, Courier);
        Assert.Equal((CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Idle), Prompts(late, Courier));
        Assert.Equal(LootActivityState.Unlocked, LootState(late, Courier));
        ChannelBunch open = Assert.Single(late.Sent, bunch => late.Raid.Channels.CrashedArcs.Contains(bunch.Channel) && bunch.Opened);
        HuskView view = new(Wrecks(first).Get(Courier));
        Assert.Equal(first.Raid.CrashedArcCatalog!.OpenBunch(Courier, open.Channel, open.Sequence!.Value, view).Payload, open.Payload);
    }

    // A spawner that puts one wreck this far from where the raid starts, turned and at a tilt.
    private static DynamicLootSpawner Spawner(string package, double x)
    {
        Vector3D start = SyntheticHarvester.Start;
        string type = Assert.Single(RealGameData.Data.CrashedArcs.Keys, type => type.StartsWith($"{package}.", StringComparison.Ordinal));
        return new DynamicLootSpawner(Cell, $"Spawner_{x}", null, [new DynamicLootClass(type, 1)], [new DynamicLootPoint(start with { X = start.X + x }, new Rotator(5, 60, -10), 1)],
            null, RandomRotation: false, RunsAtStart: true);
    }

    // A player who has not possessed their character yet, and whom ARCs leave alone.
    private static ScriptedPlayer Player()
    {
        Assert.SkipWhen(RealGameData.Require().CrashedArcs.Count == 0, "the game data is older than the crashed ARCs");
        return new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(), gameData: s_raid.Value) { Member = { Vanished = true } };
    }

    private static HuskStates Wrecks(ScriptedPlayer player) => player.Raid.CrashedArcs!.States;

    // Puts a player at the hatch of a wreck.
    private static void At(ScriptedRaiders raid, ScriptedPlayer player, int wreck)
    {
        raid.StandAt(player, Wrecks(player).Design(wreck).Breach!.Location);
        raid.Run(1);
    }

    private static ulong Use(ScriptedPlayer player, int wreck, int? container) => player.Raid.CrashedArcCatalog!.Interaction(new HuskTarget(wreck, container));

    // The two interactions as a client shows them: the hatch's and the container's.
    private static (CurrentInteractionState Breach, CurrentInteractionState Search) Prompts(ScriptedPlayer player, int wreck)
    {
        return (State(null, MultiProbeClasses.InteractionClass), State(0, HarvesterClasses.SearchClass));

        CurrentInteractionState State(int? container, string type) =>
            (CurrentInteractionState)Assert.IsType<ulong>(Shown(player, Use(player, wreck, container), type)[PropertyNames.CurrentInteractionState]);
    }

    // Whether a client shows a wreck open. The component has the id before the hatch's.
    private static LootActivityState LootState(ScriptedPlayer player, int wreck) =>
        (LootActivityState)Assert.IsType<ulong>(Shown(player, Use(player, wreck, null) - 2, HarvesterClasses.LootStateClass)[PropertyNames.LootState]);

    private static Dictionary<string, object?> Shown(ScriptedPlayer player, ulong component, string type) =>
        ShownComponents.Members(player.Sent.Where(bunch => player.Raid.Channels.CrashedArcs.Contains(bunch.Channel) && !bunch.Opened), component, type);
}
