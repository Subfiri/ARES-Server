using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Players at the panels with an Emperor Beacon that Redirection opens, on a map that has them and through their connections.</summary>
public sealed class BeaconPanelTests
{
    private const string Condition = "Redirection";
    private const string Beacon = "DA_Item_Transmitter";

    // Longer than a group waits before it opens another panel.
    private const double LongestWait = 110;

    private static readonly Lazy<RaidGameData?> s_raid = new(() => RealGameData.Data.Maps.FirstOrDefault(candidate => candidate.BeaconPanels is not null) is { } map
        ? new RaidGameData(RealGameData.Data, map, ShippedContent.Value)
        : null, LazyThreadSafetyMode.ExecutionAndPublication);

    [Fact]
    public void In_a_raid_without_the_condition_they_stay_shut()
    {
        ScriptedRaiders raid = new(Player(condition: false));
        ScriptedPlayer player = raid.First;
        raid.Run(LongestWait);
        BeaconPanelStates panels = player.Raid.BeaconPanels!;
        Assert.Equal($"ready={panels.Count} opened=0 cancelled=0 open=", player.Channels.BeaconPanels);
        Assert.All(Enumerable.Range(0, panels.Count), panel => Assert.Empty(Markers(player, panel)));

        raid.StandAt(player, panels.Design.Panels[0].SearchLocation);
        raid.Press(player, BeaconPanelCatalog.Interaction(0));
        raid.Run(1.5);
        Assert.Null(player.Member.Inventory.OpenLoot);
    }

    [Fact]
    public void One_raider_takes_the_beacon_out_of_an_open_panel_and_it_shuts()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        BeaconPanelStates panels = player.Raid.BeaconPanels!;
        int panel = AtOpenPanel(raid, player);
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        raid.StandAt(other, panels.Design.Panels[panel].SearchLocation);
        Assert.StartsWith($"ready={panels.Count} opened=0 cancelled=0", other.Channels.BeaconPanels, StringComparison.Ordinal);

        ulong interaction = BeaconPanelCatalog.Interaction(panel);
        raid.Press(player, interaction);
        raid.Run(1.5);
        RaidInventory inventory = player.Member.Inventory;
        Assert.NotNull(inventory.OpenLoot);
        ushort beacon = checked((ushort)RealGameData.Data.Items.ByTechnicalName[Beacon].UsableIndex);
        Assert.Equal((beacon, 1), Assert.Single(inventory.LootItems) is { } item ? (item.AssetIndex, item.Amount) : default);

        // One at a time.
        raid.Press(other, interaction);
        raid.Run(1);
        Assert.Null(other.Member.Inventory.OpenLoot);

        Take(inventory);
        raid.CloseMenu(player);
        raid.Run(0.5);
        Assert.Equal((null, BeaconPanelState.Closed), (inventory.OpenLoot, panels.Get(panel).State));
        Assert.Contains(inventory.Containers[inventory.Backpack].Items, held => held?.AssetIndex == beacon);
        Assert.StartsWith($"ready={panels.Count} opened=1 cancelled=0", player.Channels.BeaconPanels, StringComparison.Ordinal);

        raid.Press(other, interaction);
        raid.Run(1);
        Assert.Null(other.Member.Inventory.OpenLoot);
    }

    [Fact]
    public void Nothing_can_be_put_into_a_panel()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        raid.Press(player, BeaconPanelCatalog.Interaction(AtOpenPanel(raid, player)));
        raid.Run(1.5);
        RaidInventory inventory = player.Member.Inventory;
        Take(inventory);
        int held = inventory.Containers[inventory.Backpack].Items.Index().First(slot => slot.Item is not null).Index;
        Assert.False(inventory.Apply(RaidEndTests.Move(inventory.Backpack, (ushort)held, inventory.OpenLoot!.Value, 0), out _));
    }

    /// <summary>Raiders reach up to a panel: its search can be well above their feet.</summary>
    [Fact]
    public void A_panel_stays_open_for_the_raider_who_stands_under_it()
    {
        const double Overhead = 285;
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        int panel = AtOpenPanel(raid, player);
        Vector3D search = player.Raid.BeaconPanels!.Design.Panels[panel].SearchLocation;
        raid.StandAt(player, search with { Z = search.Z - Overhead });
        raid.Press(player, BeaconPanelCatalog.Interaction(panel));
        raid.Run(3);
        Assert.NotNull(player.Member.Inventory.OpenLoot);
        Assert.Contains("opened=1 cancelled=0", player.Channels.BeaconPanels, StringComparison.Ordinal);
    }

    [Fact]
    public void A_panel_that_shuts_ends_the_search_and_pushes_who_is_under_its_lid()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        BeaconPanelStates panels = player.Raid.BeaconPanels!;
        int panel = AtOpenPanel(raid, player);
        ScriptedPlayer under = raid.Join(43);
        under.Member.Vanished = true;
        raid.StandAt(under, panels.Design.Panels[panel].Lid.Center);
        raid.Press(player, BeaconPanelCatalog.Interaction(panel));
        raid.Run(1.5);
        Assert.NotNull(player.Member.Inventory.OpenLoot);

        double latest = raid.World + panels.Design.OpenSeconds;
        while (panels.Get(panel).State == BeaconPanelState.Open)
        {
            Assert.True(raid.World < latest);
            raid.Run(0.1);
        }

        bool pushed = false;
        for (int step = 0; step < 5; step++)
        {
            raid.Run(0.1);
            pushed |= under.Channels.SimulatedCharacter?.Knockback is not null;
        }

        Assert.True(pushed);
        Assert.Null(player.Member.Inventory.OpenLoot);

        // The raider is not stuck in the search: they can use the next panel of the map.
        panel = AtOpenPanel(raid, player);
        raid.Press(player, BeaconPanelCatalog.Interaction(panel));
        raid.Run(1.5);
        Assert.NotNull(player.Member.Inventory.OpenLoot);
    }

    [Theory]
    [InlineData("downed")]
    [InlineData("disconnected")]
    public void Whoever_is_torn_away_from_a_panel_leaves_it_to_the_others(string what)
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        BeaconPanelStates panels = player.Raid.BeaconPanels!;
        int panel = AtOpenPanel(raid, player);
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        raid.StandAt(other, panels.Design.Panels[panel].SearchLocation);
        raid.Press(player, BeaconPanelCatalog.Interaction(panel));
        raid.Run(1.5);
        Assert.True(panels.Searches(panel, player.Member.Id));

        if (what == "disconnected")
        {
            raid.Disconnect(player);
        }
        else
        {
            player.Suffer(what);
        }

        raid.Run(1);
        Assert.Null(panels.Get(panel).Container.Player);
        raid.Press(other, BeaconPanelCatalog.Interaction(panel));
        raid.Run(1.5);
        Assert.Single(other.Member.Inventory.LootItems, item => item is not null);
    }

    [Fact]
    public void Everyone_gets_each_panel_once_and_what_it_does()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer first = raid.First;
        RunUntilOpen(raid);
        ScriptedPlayer late = raid.Join(43);
        late.Member.Vanished = true;
        raid.Run(1);
        RaidWorld world = first.Raid;
        for (int panel = 0; panel < world.BeaconPanels!.Count; panel++)
        {
            int channel = world.Channels.BeaconPanels.Channel(panel);
            Assert.Single(first.Sent, bunch => bunch.Channel == channel && bunch.Opened);
            Assert.Single(late.Sent, bunch => bunch.Channel == channel && bunch.Opened);
        }

        Assert.Equal(first.Channels.BeaconPanels, late.Channels.BeaconPanels);
    }

    [Fact]
    public void The_map_shows_every_panel_and_the_compass_those_that_are_open()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        BeaconPanelStates panels = player.Raid.BeaconPanels!;
        Assert.All(Enumerable.Range(0, panels.Count), panel => Assert.Equal([(BeaconPanelClasses.MapMarker, true)], Markers(player, panel)));

        int panel = AtOpenPanel(raid, player);
        ScriptedPlayer late = raid.Join(43);
        late.Member.Vanished = true;
        raid.Run(0.5);
        (string, bool)[] open = [(BeaconPanelClasses.MapMarker, true), (BeaconPanelClasses.CompassMarker, true)];
        Assert.Equal(open, Markers(player, panel));
        Assert.Equal(open, Markers(late, panel));

        // It shuts once its beacon is taken: the map keeps it with its other icon.
        raid.Press(player, BeaconPanelCatalog.Interaction(panel));
        raid.Run(1.5);
        Take(player.Member.Inventory);
        raid.CloseMenu(player);
        raid.Run(0.5);
        Assert.Equal(BeaconPanelState.Closed, panels.Get(panel).State);
        Assert.Equal([.. open, (BeaconPanelClasses.CompassMarker, false)], Markers(player, panel));
        Assert.Equal([.. open, (BeaconPanelClasses.CompassMarker, false)], Markers(late, panel));
    }

    [Fact]
    public void An_opening_panel_calls_the_nearest_ARCs_to_it()
    {
        ScriptedRaiders raid = new(Player());
        RaidWorld world = raid.First.Raid;
        BeaconPanelStates panels = world.BeaconPanels!;
        WorldArc[] near = [.. panels.Design.Panels.Select(panel => world.Arcs.Spawn(Arcs.Wasp, panel.Location with { Z = panel.Location.Z + 3000 }, default)!)];
        int panel = RunUntilOpen(raid);
        BeaconPanel opened = panels.Design.Panels[panel];
        ArcPerception called = world.Arcs.Perception(near[panel]);
        Assert.Equal((ArcAiState.Alert, 0UL), (called.Alertness, called.Target));
        Assert.True(called.Investigate);
        Assert.Contains(panels.Design.Panels, place => place.Location == called.Stimulus);
        Assert.InRange(world.Arcs.AlertnessEvents.Count(entry => entry.Change.Cause.Sense == ArcSense.Called), 1, 2 * BeaconPanelClasses.MostCalled);
        Assert.NotEqual(BeaconPanelState.Closed, panels.Get(Array.IndexOf([.. panels.Design.Panels], opened)).State);
    }

    // A player who has not possessed their character yet, and whom ARCs leave alone.
    internal static ScriptedPlayer Player(bool condition = true, MapCollision? collision = null)
    {
        RealGameData.Require();
        Assert.SkipWhen(s_raid.Value is null, "the game data has no map with Emperor Beacons");
        return new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(), collision: collision, gameData: s_raid.Value, condition: condition ? RealGameData.Data.MapConditions[Condition] : null)
        {
            Member = { Vanished = true },
        };
    }

    // Lets the raid go on until a panel is open; which one.
    private static int RunUntilOpen(ScriptedRaiders raid)
    {
        BeaconPanelStates panels = raid.First.Raid.BeaconPanels!;
        double latest = raid.World + LongestWait;
        while (true)
        {
            for (int panel = 0; panel < panels.Count; panel++)
            {
                if (panels.Get(panel).State == BeaconPanelState.Open)
                {
                    return panel;
                }
            }

            Assert.True(raid.World < latest);
            raid.Run(0.5);
        }
    }

    // Has a player stand at a panel that just opened; which one.
    private static int AtOpenPanel(ScriptedRaiders raid, ScriptedPlayer player)
    {
        int panel = RunUntilOpen(raid);
        raid.StandAt(player, player.Raid.BeaconPanels!.Design.Panels[panel].SearchLocation);
        return panel;
    }

    // What a client was told about a panel's markers, in order: which one, and whether it shows.
    private static List<(string Marker, bool Visible)> Markers(ScriptedPlayer player, int panel)
    {
        int channel = player.Raid.Channels.BeaconPanels.Channel(panel);
        ObjectExports exports = ObjectExports.Read(Reader(player.Raid.BeaconPanelCatalog!.ComponentExportBunch(panel))).Exports;
        Dictionary<ulong, string> names = exports.Records.Values.OfType<StableSubobjectExport>().ToDictionary(component => component.Guid, component => component.Path);
        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, []));
        PropertyLayout layout = new(GameReplication.Catalog, BeaconPanelClasses.MarkerClass);
        List<(string Marker, bool Visible)> markers = [];
        foreach (ChannelBunch bunch in player.Sent.Where(bunch => bunch.Channel == channel && bunch is { Opened: false, CloseReason: null, PackageExports: false }))
        {
            // The panel's own state comes first when it changed. The second bit tells it from a component's.
            BitReader reader = Reader(bunch);
            BitReader first = Reader(bunch);
            first.ReadBit();
            if (first.ReadBit())
            {
                ActorContentBlock.Read(reader);
            }

            while (reader.Remaining > 0)
            {
                StableSubobjectContent content = StableSubobjectContent.Read(reader);
                if (names[content.Guid] is BeaconPanelClasses.MapMarker or BeaconPanelClasses.CompassMarker)
                {
                    markers.Add((names[content.Guid], (bool)codec.Decode(layout, content.Content, swapActorRoles: false)[PropertyNames.IsVisible]!));
                }
            }
        }

        return markers;
    }

    private static BitReader Reader(ChannelBunch bunch) => new(bunch.Payload, bunch.PayloadBits);

    // Moves the only item of the open container into the backpack.
    private static void Take(RaidInventory inventory)
    {
        int free = inventory.Containers[inventory.Backpack].Items.Index().First(slot => slot.Item is null).Index;
        Assert.True(inventory.Apply(RaidEndTests.Move(inventory.OpenLoot!.Value, 0, inventory.Backpack, (ushort)free), out string? rejection), rejection);
    }
}
