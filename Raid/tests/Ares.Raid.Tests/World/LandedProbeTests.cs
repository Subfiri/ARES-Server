using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Players at an ARC Probe that lands on a made-up map, through their connections.</summary>
public sealed class LandedProbeTests
{
    private const string Cell = "/Game/Synthetic/Cells/LandedProbes";

    private static readonly Lazy<RaidGameData> s_raid = new(() => SyntheticHarvester.EmptyMap(Cell, content => content with
    {
        ProbeLandings = [Landing()],
    }), LazyThreadSafetyMode.ExecutionAndPublication);

    [Fact]
    public void A_client_sees_it_come_down_and_nobody_can_breach_it_before_it_stands()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        LandedProbes probes = Probes(player);
        At(raid, player);
        Assert.Equal(LandedProbeState.Landing, probes.Get(0)?.State);
        Assert.Equal("ready=1 breached=0 opened=0 cancelled=0 states=Landing", player.Channels.LandedProbes);

        // The probe first, high above its place, then what moves it there.
        ChannelBunch probe = Assert.Single(Opened(player, player.Raid.Channels.LandedProbes));
        ChannelBunch motion = Assert.Single(Opened(player, player.Raid.Channels.LandedProbeMotions));
        LandedProbeCatalog catalog = player.Raid.LandedProbeCatalog!;
        double began = probes.Get(0)!.Value.DescendsAt;
        Assert.True(player.Sent.IndexOf(probe) < player.Sent.IndexOf(motion));
        Assert.Equal(catalog.OpenBunch(0, motion.Channel, motion.Sequence!.Value, new LandedProbeMotion(began, null)).Payload, motion.Payload);
        Assert.Equal((CurrentInteractionState.Disabled, CurrentInteractionState.Disabled), Prompts(player));

        raid.Press(player, Use(player, null));
        raid.Run(1);
        Assert.Null(probes.States.Get(0).Hold);

        raid.RunTo(probes.LandsAt(0, probes.Get(0)!.Value) + 1);
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.Disabled), Prompts(player));
        Assert.EndsWith("states=Active", player.Channels.LandedProbes, StringComparison.Ordinal);
    }

    [Fact]
    public void Once_breached_anyone_can_search_it_while_ARCs_come_for_who_did_it()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        LandedProbes probes = Landed(raid, player);
        At(raid, other);
        Vector3D place = probes.Landing(0).Place.Location;
        int arcs = player.Raid.Arcs.All.Count;
        Assert.NotNull(player.Raid.Arcs.Spawn(Arcs.Wasp, place with { Z = place.Z + 1500 }, default));

        BunkerInteraction breach = probes.States.Model(0).Breach!.Interaction;
        raid.Press(player, Use(player, null));
        raid.Run(2);
        Assert.Equal(LandedProbeState.Breaching, probes.Get(0)?.State);
        Assert.Contains(player.Raid.Arcs.AlertnessEvents, entry => entry.Change.Cause.Sense == ArcSense.WorldNoise);
        raid.Run(breach.AlignmentSeconds + breach.HoldSeconds + PlayerChannels.BreachEndingSeconds);
        Assert.All((ScriptedPlayer[])[player, other], seen => Assert.Equal((CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Idle), Prompts(seen)));

        // Each of the three can be searched by another raider.
        raid.Press(other, Use(other, 0));
        raid.Press(player, Use(player, 1));
        raid.Run(1.5);
        Assert.Contains(other.Member.Inventory.LootItems, item => item is not null);
        Assert.Contains(player.Member.Inventory.LootItems, item => item is not null);
        Assert.Contains("opened=1", other.Channels.LandedProbes, StringComparison.Ordinal);

        // A Hornet and a Wasp, twice.
        raid.Run(40);
        WorldArc[] came = [.. player.Raid.Arcs.All.Skip(arcs + 1)];
        Assert.Equal([Arcs.Hornet, Arcs.Hornet, Arcs.Wasp, Arcs.Wasp], came.Select(arc => arc.Class).OrderBy(type => type == Arcs.Wasp));
        Assert.Equal(LandedProbeState.Breached, probes.Get(0)?.State);
        Assert.DoesNotContain(player.Sent, bunch => player.Raid.Channels.LandedProbes.Contains(bunch.Channel) && bunch.CloseReason is not null);
    }

    [Fact]
    public void Who_joins_later_gets_the_probe_where_it_stands()
    {
        ScriptedRaiders raid = new(Player());
        LandedProbes probes = Landed(raid, raid.First);
        ScriptedPlayer late = raid.Join(43);
        late.Member.Vanished = true;
        At(raid, late);

        ChannelBunch open = Assert.Single(Opened(late, late.Raid.Channels.LandedProbes));
        LandedProbeView view = new(new HuskView(probes.States.Get(0)), LandedProbeState.Active);
        Assert.Equal(late.Raid.LandedProbeCatalog!.OpenBunch(0, open.Channel, open.Sequence!.Value, view).Payload, open.Payload);
        Assert.Single(Opened(late, late.Raid.Channels.LandedProbeMotions));
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.Disabled), Prompts(late));
    }

    [Fact]
    public void One_that_leaves_flies_off_and_is_gone()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        LandedProbes probes = Landed(raid, player);
        raid.RunTo(probes.LandsAt(0, probes.Get(0)!.Value) + LandedProbeClasses.ActiveSeconds + LandedProbeClasses.FinalizingSeconds + LandedProbeClasses.LeavingSeconds + 1);
        LandedProbeMoment leaving = probes.Get(0)!.Value;
        Assert.Equal(LandedProbeState.Launched, leaving.State);
        ChannelRange motions = player.Raid.Channels.LandedProbeMotions;
        LandedProbeMotion before = new(leaving.DescendsAt, null);
        ChannelBunch off = player.Raid.LandedProbeCatalog!.UpdateBunch(0, motions.First, before, before with { LiftsOffAt = leaving.LiftsOffAt });
        Assert.Contains(player.Sent, bunch => bunch.Channel == motions.First && !bunch.Opened && bunch.Payload.SequenceEqual(off.Payload));
        Assert.Equal((CurrentInteractionState.Disabled, CurrentInteractionState.Disabled), Prompts(player));

        raid.Run(25);
        Assert.Null(probes.Get(0));
        Assert.Contains(player.Sent, bunch => player.Raid.Channels.LandedProbes.Contains(bunch.Channel) && bunch.CloseReason is not null);
        Assert.Contains(player.Sent, bunch => motions.Contains(bunch.Channel) && bunch.CloseReason is not null);
        Assert.Equal("ready=0 breached=0 opened=0 cancelled=0 states=-", player.Channels.LandedProbes);
    }

    /// <summary>The client finds the probe an orchestrator moves by its id, and counts from the times it gets.</summary>
    [Fact]
    public void What_moves_a_probe_names_it_and_its_times()
    {
        ScriptedPlayer player = Player();
        LandedProbeCatalog catalog = player.Raid.LandedProbeCatalog!;
        ulong probe = Use(player, null) & ~31UL;

        (ulong guid, ActorContentBlock content) = Assert.Single(ShownComponents.Read(catalog.UpdateBunch(0, 900, default, new LandedProbeMotion(12.5, 460.25))));
        Dictionary<string, object?> values = new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole])
                .WithObjects(new Dictionary<ulong, string> { [probe] = LandedProbeClasses.ProbeClass }))
            .Decode(new PropertyLayout(GameReplication.Catalog, LandedProbeClasses.DescentClass), content, swapActorRoles: false);

        Assert.Equal(0UL, guid);
        Assert.Equal(probe, values[$"{PropertyNames.OrchestrationInfo}.{PropertyNames.ActorOrchestratedAround}"]);
        Assert.Equal(12.5f, values[$"{PropertyNames.OrchestrationInfo}.{PropertyNames.LandingStartTimestamp}"]);
        Assert.Equal(460.25f, values[$"{PropertyNames.OrchestrationInfo}.{PropertyNames.LiftoffStartTimestamp}"]);
    }

    // One probe with better loot, soon after the raid's start.
    private static ProbeLandings Landing()
    {
        Vector3D start = SyntheticHarvester.Start;
        string type = Assert.Single(RealGameData.Data.LandedProbes.Keys, type => type.StartsWith($"{LandedProbeClasses.HighTier}.", StringComparison.Ordinal));
        return new ProbeLandings("Test/0", ["Standard"], null, type, 1, 1, 0, [new ProbeSpot(Cell, null, "Spot", start with { X = start.X + 1000 })]);
    }

    // A player who has not possessed their character yet, and whom ARCs leave alone.
    private static ScriptedPlayer Player()
    {
        Assert.SkipWhen(RealGameData.Require().LandedProbes.Count == 0, "the game data is older than the landed ARC Probes");
        return new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(), gameData: s_raid.Value) { Member = { Vanished = true } };
    }

    private static LandedProbes Probes(ScriptedPlayer player) => player.Raid.LandedProbes!;

    private static IEnumerable<ChannelBunch> Opened(ScriptedPlayer player, ChannelRange channels) => player.Sent.Where(bunch => channels.Contains(bunch.Channel) && bunch.Opened);

    // Puts a player at the hatch of the probe.
    private static void At(ScriptedRaiders raid, ScriptedPlayer player)
    {
        raid.StandAt(player, Probes(player).States.Design(0).Breach!.Location);
        raid.Run(1);
    }

    // The probe once it stands, with a player at it.
    private static LandedProbes Landed(ScriptedRaiders raid, ScriptedPlayer player)
    {
        LandedProbes probes = Probes(player);
        At(raid, player);
        raid.RunTo(probes.LandsAt(0, probes.Get(0)!.Value) + 1);
        return probes;
    }

    private static ulong Use(ScriptedPlayer player, int? container) => player.Raid.LandedProbeCatalog!.Interaction(new HuskTarget(0, container));

    // The interactions as a client shows them: the hatch's and the first container's.
    private static (CurrentInteractionState Breach, CurrentInteractionState Search) Prompts(ScriptedPlayer player)
    {
        return (State(null, MultiProbeClasses.InteractionClass), State(0, HarvesterClasses.SearchClass));

        CurrentInteractionState State(int? container, string type) =>
            (CurrentInteractionState)Assert.IsType<ulong>(ShownComponents.Members(
                player.Sent.Where(bunch => player.Raid.Channels.LandedProbes.Contains(bunch.Channel) && !bunch.Opened), Use(player, container), type)[PropertyNames.CurrentInteractionState]);
    }
}
