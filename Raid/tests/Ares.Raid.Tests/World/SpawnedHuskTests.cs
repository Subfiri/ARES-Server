using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Players at the wrecks of a Wasp and a Rocketeer that spawners put on a made-up map, through their connections.</summary>
public sealed class SpawnedHuskTests
{
    private const string Cell = "/Game/Synthetic/Cells/SpawnedHusks";
    private const int Wasp = 0;
    private const int Rocketeer = 1;
    private const string Older = "the game data is older than the husks of the spawners";

    // The wreck that shocks comes first, so the others would have other indexes if it lay there.
    private static readonly Lazy<RaidGameData> s_raid = new(() => SyntheticHarvester.EmptyMap(Cell, content => content with
    {
        CrashedArcSpawners = [Spawner(HuskClasses.StunningWasp, 500), Spawner(HuskClasses.Wasp, 1000), Spawner(HuskClasses.Rocketeer, 2000)],
    }), LazyThreadSafetyMode.ExecutionAndPublication);

    [Theory]
    [InlineData(Wasp, 2.5, "Loot.Activity.Husk.Wasp")]
    [InlineData(Rocketeer, 4.5, "Loot.Activity.Husk.Rocketeer")]
    public void A_husk_is_pried_open_and_searched_without_a_breach(int husk, double seconds, string loot)
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        ulong search = At(raid, player, husk);
        At(raid, other, husk);
        BeaconContainer container = Assert.Single(Wrecks(player).Model(husk).Containers).Container;
        Assert.Equal((seconds, loot), (container.HoldSeconds, container.LootType));
        Assert.Equal((CurrentInteractionState.Disabled, CurrentInteractionState.Idle), Prompts(player, husk));

        raid.Press(player, search);
        raid.Run(seconds - 0.5);
        Assert.Null(player.Member.Inventory.OpenLoot);
        Assert.Equal((CurrentInteractionState.Disabled, CurrentInteractionState.Ongoing), Prompts(other, husk));
        raid.Run(2);
        Assert.NotNull(player.Member.Inventory.OpenLoot);
        Assert.Contains(player.Member.Inventory.LootItems, item => item is not null);
        Assert.Equal(LootActivityState.LootOpened, Wrecks(player).Get(husk).Loot);

        raid.CloseMenu(player);
        raid.Run(0.5);
        raid.Press(other, search);
        raid.Run(1.5);
        Assert.NotNull(other.Member.Inventory.OpenLoot);
        Assert.Equal(("ready=2 breached=0 opened=1 cancelled=0", "ready=2 breached=0 opened=0 cancelled=0"), (player.Channels.CrashedArcs, other.Channels.CrashedArcs));
    }

    /// <summary>The game data knows it, and raids will have it once it shocks whoever comes close.</summary>
    [Fact]
    public void Nothing_lies_where_a_spawner_draws_a_wreck_that_shocks()
    {
        ScriptedPlayer player = Player();
        Assert.Contains(RealGameData.Data.CrashedArcs.Keys, HuskClasses.IsStunning);
        Assert.Equal(["BP_ARCHusk_Small_WA_C", "BP_ARCHusk_Medium_WA_C"],
            Enumerable.Range(0, Wrecks(player).Count).Select(husk => player.Raid.CrashedArcs!.Place(husk).Class).Select(type => type[(type.LastIndexOf('.') + 1)..]));
        Assert.False(player.Raid.GameData.LacksSpawnedHusks);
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
        Assert.SkipUnless(RealGameData.Require().CrashedArcs.Keys.Any(HuskClasses.IsStunning), Older);
        return new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(), gameData: s_raid.Value) { Member = { Vanished = true } };
    }

    private static HuskStates Wrecks(ScriptedPlayer player) => player.Raid.CrashedArcs!.States;

    // Puts a player at a wreck; its search interaction.
    private static ulong At(ScriptedRaiders raid, ScriptedPlayer player, int husk)
    {
        raid.StandAt(player, Wrecks(player).Design(husk).Searches[0].Location);
        raid.Run(1);
        return Use(player, husk, 0);
    }

    private static ulong Use(ScriptedPlayer player, int husk, int? container) => player.Raid.CrashedArcCatalog!.Interaction(new HuskTarget(husk, container));

    // The two interactions as a client shows them: the hatch's, which it would offer too if nobody switched it off, and the container's.
    private static (CurrentInteractionState Breach, CurrentInteractionState Search) Prompts(ScriptedPlayer player, int husk)
    {
        return (State(null, MultiProbeClasses.InteractionClass), State(0, HarvesterClasses.SearchClass));

        CurrentInteractionState State(int? container, string type)
        {
            IEnumerable<ChannelBunch> bunches = player.Sent.Where(bunch => player.Raid.Channels.CrashedArcs.Contains(bunch.Channel) && !bunch.Opened);
            return (CurrentInteractionState)Assert.IsType<ulong>(ShownComponents.Members(bunches, Use(player, husk, container), type)[PropertyNames.CurrentInteractionState]);
        }
    }
}
