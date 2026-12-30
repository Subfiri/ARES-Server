using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The panels with an Emperor Beacon over time, on a made-up map with three in one group and one in another.</summary>
public sealed class BeaconPanelStatesTests
{
    private const string Layer = "Condition";
    private const long Player = 42;
    private const long Other = 43;
    private const double Start = 1000;

    private double _now = Start;

    [Fact]
    public void Only_a_raid_with_the_panels_layer_opens_them()
    {
        Assert.Null(BeaconPanelStates.Of(null, [Layer], true, 1, Fill));
        Assert.True(BeaconPanelStates.Of(Design() with { DataLayer = null }, [], true, 1, Fill)!.Opens);
        Assert.Equal((true, 4), (Raid().Opens, Raid().Count));

        BeaconPanelStates others = BeaconPanelStates.Of(Design(), ["Other"], true, 1, Fill)!;
        Assert.Equal((false, 4), (others.Opens, others.Count));
        Assert.Equal((true, false), (Raid().Get(0).Opens, others.Get(0).Opens));
        for (int step = 0; step < 4000; step++)
        {
            Step(others);
        }

        Assert.All(States(others), state => Assert.Equal(BeaconPanelState.Closed, state));
        Assert.False(others.TryTakeOpening(out _));
        Assert.All(Enumerable.Range(0, others.Count), panel => Assert.Equal((false, false), (others.Get(panel).OnMap, others.Get(panel).OnCompass)));
    }

    [Fact]
    public void The_compass_shows_a_panel_from_the_moment_it_opens_until_it_shuts_and_the_map_always()
    {
        BeaconPanelStates panels = Raid();
        HashSet<(BeaconPanelState State, bool OnMap, bool OnCompass)> seen = [];
        while (_now < Start + 1000)
        {
            Step(panels);
            seen.UnionWith(Enumerable.Range(0, panels.Count).Select(panels.Get).Select(panel => (panel.State, panel.OnMap, panel.OnCompass)));
        }

        Assert.Equal([(BeaconPanelState.Closed, true, false), (BeaconPanelState.Opening, true, true), (BeaconPanelState.Open, true, true)], seen);
    }

    [Fact]
    public void Each_group_opens_one_panel_at_a_time_and_waits_between_them()
    {
        BeaconPanelStates panels = Raid();
        List<(int Panel, double At)> opened = [];
        List<(int Panel, double At)> shut = [];
        BeaconPanelState[] before = States(panels);
        while (_now < Start + 3000)
        {
            Step(panels);
            BeaconPanelState[] states = States(panels);
            Assert.InRange(states[..3].Count(state => state != BeaconPanelState.Closed), 0, 1);
            for (int panel = 0; panel < states.Length; panel++)
            {
                if (states[panel] == BeaconPanelState.Open && before[panel] != BeaconPanelState.Open)
                {
                    Assert.Equal(BeaconPanelState.Opening, before[panel]);
                    opened.Add((panel, _now));
                }

                if (states[panel] == BeaconPanelState.Closed && before[panel] == BeaconPanelState.Open)
                {
                    shut.Add((panel, _now));
                }
            }

            before = states;
        }

        (int Panel, double At)[] group = [.. opened.Where(entry => entry.Panel < 3)];
        (int Panel, double At)[] ends = [.. shut.Where(entry => entry.Panel < 3)];
        Assert.InRange(group.Length, 8, 10);
        Assert.InRange(group[0].At, Start + 84, Start + 105);
        Assert.All(group.Zip(ends), pair => Assert.Equal((pair.First.Panel, 230.0), (pair.Second.Panel, Math.Round(pair.Second.At - pair.First.At))));
        Assert.All(ends.Zip(group.Skip(1)), pair => Assert.InRange(pair.Second.At - pair.First.At, 83.5, 105));

        // Never the same one twice in a row, unless the group has no other.
        Assert.All(group.Zip(group.Skip(1)), pair => Assert.NotEqual(pair.First.Panel, pair.Second.Panel));
        Assert.True(opened.Count(entry => entry.Panel == 3) >= 8);
    }

    [Fact]
    public void An_opening_panel_is_announced_once_and_filled_again()
    {
        BeaconPanelStates panels = Raid();
        Assert.False(panels.TryTakeOpening(out _));
        int panel = RunUntilOpen(panels);
        Assert.Single(panels.Items(panel), item => item is not null);
        HashSet<string> announced = [];
        while (panels.TryTakeOpening(out BeaconPanel? opening))
        {
            Assert.True(announced.Add(opening.Actor));
        }

        Assert.Contains(panels.Design.Panels[panel].Actor, announced);
        Assert.False(panels.TryTakeClosing(out _));
        RunTo(panels, _now + 235);
        Assert.Equal(BeaconPanelState.Closed, panels.Get(panel).State);
        Assert.Empty(panels.Items(panel));
        Assert.True(panels.TryTakeClosing(out _));
    }

    [Fact]
    public void One_raider_at_a_time_searches_an_open_panel()
    {
        BeaconPanelStates panels = Raid();
        Assert.False(panels.TrySearch(0, Player, _now, 1));
        int panel = RunUntilOpen(panels);
        Assert.True(panels.TrySearch(panel, Player, _now, 0.5));
        Assert.False(panels.TrySearch(panel, Other, _now, 1));
        panels.LookInside(panel, _now);
        panels.Release(panel, Other);
        Assert.True(panels.Searches(panel, Player));
        panels.ReleaseAll(Player);
        Assert.Equal((null, _now), (panels.Get(panel).Container.Player, panels.Get(panel).Container.OpenedAt));
        Assert.True(panels.TrySearch(panel, Other, _now, 1));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_emptied_panel_shuts_once_nobody_is_at_it_if_the_operator_wants_that(bool shuts)
    {
        BeaconPanelStates panels = Raid(shuts);
        int panel = RunUntilOpen(panels);
        Assert.True(panels.TrySearch(panel, Player, _now, 1));
        panels.Store(panel, Player, [null]);
        Step(panels);
        Assert.Equal(BeaconPanelState.Open, panels.Get(panel).State);
        panels.Release(panel, Player);
        Step(panels);
        Assert.Equal(shuts ? BeaconPanelState.Closed : BeaconPanelState.Open, panels.Get(panel).State);

        // The group waits as long as after any other panel.
        RunTo(panels, _now + 79);
        Assert.Equal(shuts, Array.TrueForAll(States(panels)[..3], state => state == BeaconPanelState.Closed));
    }

    [Fact]
    public void A_panel_that_shuts_on_a_raider_is_free_the_next_time()
    {
        BeaconPanelStates panels = Raid();
        int panel = RunUntilOpen(panels);
        Assert.True(panels.TrySearch(panel, Player, _now, 1));
        RunTo(panels, _now + 235);
        Assert.False(panels.Searches(panel, Player));

        // What they had not taken is gone with it.
        panels.Store(panel, Player, [Beacon]);
        Assert.Empty(panels.Items(panel));
        double latest = _now + 5000;
        while (panels.Get(panel).State != BeaconPanelState.Open)
        {
            Assert.True(_now < latest);
            Step(panels);
        }

        Assert.Equal((null, null), (panels.Get(panel).Container.Player, panels.Get(panel).Container.OpenedAt));
        Assert.True(panels.TrySearch(panel, Player, _now, 1));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_and_volumes_do_not_poison_panels(double badValue)
    {
        BeaconPanelStates panels = Raid();
        panels.Advance(badValue);
        Assert.All(States(panels), state => Assert.Equal(BeaconPanelState.Closed, state));

        // Valid advance still opens panels normally.
        int panel = RunUntilOpen(panels);
        Assert.False(panels.TrySearch(panel, Player, badValue, 1.0));
        Assert.False(panels.TrySearch(panel, Player, _now, badValue));
        Assert.True(panels.TrySearch(panel, Player, _now, 1.0));
    }

    private static ContainerItem Beacon => new(1, new Guid(7, 0, 0, new byte[8]), 1, 1);

    private static BeaconPanels Design() => new(Layer, 80, 100, 230, 4,
        new BeaconContainer("Search", "Items", new Vector3D(0, 170, 0), 0.5, null, 0, false, false, null, null, "Loot.Activity.CalibratedTransmitter", 1, []),
        [Panel("A", "One"), Panel("B", "One"), Panel("C", "One"), Panel("D", "Two")]);

    private static BeaconPanel Panel(string name, string group) => new(name, group, default, default, 1, default, default);

    private static ContainerItem?[] Fill(BeaconContainer container, Vector3D place, Random random) => [Beacon];

    private static BeaconPanelStates Raid(bool shutsWhenEmptied = true) => BeaconPanelStates.Of(Design(), [Layer], shutsWhenEmptied, 1, Fill)!;

    private static BeaconPanelState[] States(BeaconPanelStates panels) => [.. Enumerable.Range(0, panels.Count).Select(panel => panels.Get(panel).State)];

    private void Step(BeaconPanelStates panels) => panels.Advance(_now += 0.25);

    private void RunTo(BeaconPanelStates panels, double world)
    {
        while (_now < world)
        {
            Step(panels);
        }
    }

    // Runs until the group of three has a panel open; which one.
    private int RunUntilOpen(BeaconPanelStates panels)
    {
        int panel;
        while ((panel = Array.IndexOf(States(panels)[..3], BeaconPanelState.Open)) < 0)
        {
            Assert.True(_now < Start + 1000);
            Step(panels);
        }

        return panel;
    }
}
