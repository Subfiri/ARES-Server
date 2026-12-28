using Ares.Common.Game.Inventory;
using Ares.Raid.World;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class DepartureTests
{
    internal const int ControllerChannel = 2;

    // The server's wait for the client's readiness before it sends the client back to the main menu.
    private const double FallbackSeconds = 20.0;

    internal const string EndOfRoundPrefix = "EOR.";

    [Fact]
    public void A_player_inside_a_leaving_elevator_gets_the_end_of_round_in_order()
    {
        (ScriptedPlayer session, double leaves) = Departing();
        session.Sent.Clear();
        session.Service(leaves + 0.05);

        // The extraction and the export naming the controller's end-of-round component come first.
        (string name, Dictionary<string, object?> parameters) = Assert.Single(Calls(session));
        Assert.Equal(FunctionNames.ClientNotifyExtracted, name);
        Assert.Equal(new GameplayTag(TestGameData.Elevator.ExtractionType), parameters[PropertyNames.ExtractionType]);
        ObjectExports named = Assert.Single(session.Sent.Where(bunch => bunch.PackageExports)
            .Select(bunch => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports), exports => exports.Records.ContainsKey(session.Player.EndOfRound));
        StableSubobjectExport component = Assert.IsType<StableSubobjectExport>(named.Records[session.Player.EndOfRound]);
        Assert.Equal((session.Player.Controller, PlayerClasses.EndOfRoundComponent, GameReplication.Catalog.Class(ClassPaths.EndOfRoundComponent).Checksum),
            (component.OuterGuid, component.Path, component.Checksum));
        Assert.True(session.Member.Departed);
        Assert.Matches(@"^0@\d+\.\d{3}$", session.Channels.Departure);

        // Once the client has it: the inventory (start and surviving end loadout), quest progress, the experience (the time survived), no reconnect, the transition.
        session.Sent.Clear();
        session.Service(leaves + 0.1);
        List<(string Name, Dictionary<string, object?> Parameters)> calls = Calls(session);
        Assert.Equal(
        [
            EndOfRoundPrefix + FunctionNames.ClientFinalizeInventory,
            EndOfRoundPrefix + FunctionNames.ClientFinalizeQuestProgress,
            FunctionNames.ReceiveXpData,
            FunctionNames.ClientClearReconnectData,
            FunctionNames.ClientStartEndOfRoundTransition,
        ], calls.Select(call => call.Name));
        Assert.Equal(true, calls[1].Parameters[PropertyNames.PlayerWon]);
        Assert.Single(Assert.IsType<object[]>(Members(calls[2].Parameters, PropertyNames.XpEventLog)[PropertyNames.Entries]));
        Assert.Equal(true, calls[4].Parameters[PropertyNames.PlayerWon]);
        Assert.Matches(@"^0@\d+\.\d{3} transition@\d+\.\d{3}$", session.Channels.Departure);
        Assert.False(session.Member.Left);
        Assert.False(session.Raid.Ended);

        // Then the journey: how much there is with its first part, and that it was all.
        session.Sent.Clear();
        session.Service(leaves + 0.15);
        Assert.Equal([FunctionNames.ReceiveEndOfRoundJourneySummary, FunctionNames.ReceiveEndOfRoundJourneyData], Calls(session).Select(call => call.Name));
        session.Sent.Clear();
        session.Service(leaves + 0.2);
        Assert.Equal(FunctionNames.EndOfRoundJourneyDataTransferComplete, Assert.Single(Calls(session)).Name);

        // Nothing more until the client is ready; its input no longer moves the character.
        PlayerMotion motion = session.Member.Motion!;
        session.Input(60, 63, position: session.Member.Spawn.Location);
        session.Sent.Clear();
        session.Service(leaves + 5);
        Assert.Empty(Calls(session));
        Assert.Same(motion, session.Member.Motion);
    }

    [Fact]
    public void The_clients_readiness_brings_the_end_of_round_and_its_disconnect_leaves_the_raid()
    {
        (ScriptedPlayer session, double leaves) = Departing();
        for (int step = 1; step <= 4; step++)
        {
            session.Service(leaves + (0.05 * step));
        }

        session.ComponentCall(ControllerChannel, session.Player.Controller, PlayerClasses.SpectatorManagerComponent, ReadyToSpectate(session));
        session.Sent.Clear();
        session.Service(leaves + 9);
        (string name, Dictionary<string, object?> parameters) = Assert.Single(Calls(session));
        Assert.Equal(FunctionNames.ClientStartEndOfRound, name);
        Assert.Equal(true, parameters[PropertyNames.PlayerWon]);
        Assert.Matches(@"^0@\d+\.\d{3} transition@\d+\.\d{3} ready@\d+\.\d{3} end@\d+\.\d{3}$", session.Channels.Departure);
        Assert.DoesNotContain(session.Channels.IgnoredCalls.Keys, key => key.Contains("Spectat", StringComparison.Ordinal));

        // No fallback after the end of round; the client's own disconnect takes the player out of the raid.
        session.Sent.Clear();
        session.Service(leaves + 0.1 + FallbackSeconds + 1);
        Assert.Empty(Calls(session));
        session.Channels.Closed();
        Assert.True(session.Member.Left);
        Assert.True(session.Raid.Ended);
    }

    [Fact]
    public void A_client_that_never_says_it_is_ready_is_sent_back_to_the_main_menu()
    {
        (ScriptedPlayer session, double leaves) = Departing();
        session.Service(leaves + 0.05);
        double transition = leaves + 0.1;
        session.Service(transition);
        session.Service(transition + 0.05);
        session.Service(transition + 0.1);

        session.Sent.Clear();
        session.Service(transition + FallbackSeconds - 0.5);
        Assert.Empty(Calls(session));

        session.Service(transition + FallbackSeconds + 0.05);
        (string name, _) = Assert.Single(Calls(session));
        Assert.Equal(FunctionNames.ClientReturnToMainMenuWithTextReason, name);
        Assert.Matches(@"^0@\d+\.\d{3} transition@\d+\.\d{3} fallback@\d+\.\d{3}$", session.Channels.Departure);

        // A late readiness changes nothing.
        session.ComponentCall(ControllerChannel, session.Player.Controller, PlayerClasses.SpectatorManagerComponent, ReadyToSpectate(session));
        session.Sent.Clear();
        session.Service(transition + FallbackSeconds + 1);
        Assert.Empty(Calls(session));
        session.Channels.Closed();
        Assert.True(session.Raid.Ended);
    }

    [Fact]
    public void A_player_outside_the_zone_stays_and_no_longer_sees_the_departed_character()
    {
        ScriptedPlayer first = new();
        ScriptedPlayer second = new(first, 43);
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101, Inside(first.Raid));
        (_, at) = second.Settle(30, at);

        // The second player sees the first one once the map actors may be sent.
        int stateChannel = 64 + first.Raid.Doors.Doors.Count + first.Raid.Ladders.Ladders.Count + ChannelLayout.LootChannels
            + first.Raid.Extraction.Points.Count;
        at += 20;
        for (int step = 0; step < 5; step++)
        {
            second.Service(at += 0.1);
        }

        Assert.Contains(second.Sent, bunch => bunch is { Opened: true } && bunch.Channel == stateChannel);
        Assert.Contains(second.Sent, bunch => bunch is { Opened: true } && bunch.Channel == stateChannel + 1);

        // A readiness report outside a departure is only counted.
        second.ComponentCall(ControllerChannel, second.Player.Controller, PlayerClasses.SpectatorManagerComponent, ReadyToSpectate(second));
        Assert.Equal(1, second.Channels.IgnoredCalls[$"spectator:{FunctionNames.ServerReadyToSpectate}"]);

        double leaves = LeavesAt(first, at);
        first.Service(leaves + 0.05);
        Assert.Equal([first.Principal.UserId], first.Raid.ExtractionStates.Departure(0)!.Players);
        second.Sent.Clear();
        second.Service(leaves + 0.1);
        Assert.Equal([(stateChannel + 1, Bunches.Destroyed), (stateChannel, Bunches.Destroyed)],
            second.Sent.Where(bunch => bunch.CloseReason is not null).Select(bunch => (bunch.Channel, bunch.CloseReason!.Value)));
        Assert.DoesNotContain(Calls(second), call => call.Name == FunctionNames.ClientStartEndOfRoundTransition);
        Assert.Equal(string.Empty, second.Channels.Departure);
        Assert.False(second.Member.Departed);

        // The raid goes on with the player who stayed.
        first.Service(leaves + 0.1);
        first.Channels.Closed();
        Assert.True(first.Member.Left);
        Assert.False(first.Raid.Ended);
    }

    [Fact]
    public void A_player_who_quits_while_the_doors_close_on_them_is_out()
    {
        (ScriptedPlayer session, double leaves) = Departing();

        session.Channels.Closed();
        Assert.Equal((true, true), (session.Member.Departed, session.Member.Left));
        session.Raid.Tick(leaves + 1);
        Assert.False(session.Member.Vitals.IsDead);
        Assert.Equal(RaidOutcomes.Extracted, session.Member.End?.Outcome);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_player_who_quits_outside_a_closing_elevator_or_before_it_closes_is_not_out(bool outside)
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 101, outside ? session.Member.Spawn.Location : Inside(session.Raid));
        double closed = LeavesAt(session, at);
        session.Service(closed - (outside ? 0.1 : TestGameData.Elevator.DoorsSeconds + 0.1));
        Assert.Equal(outside ? ExtractionState.Closing : ExtractionState.Ready, session.Raid.ExtractionStates.Get(0).State);

        session.Channels.Closed();
        Assert.False(session.Member.Departed);
    }

    [Fact]
    public void A_player_who_died_in_a_closing_elevator_and_quits_has_lost()
    {
        (ScriptedPlayer session, _) = Departing();
        session.Member.Vitals.Kill(PlayerDeathCause.Abandoned);

        session.Channels.Closed();
        Assert.Equal((false, RaidOutcomes.Lost), (session.Member.Departed, session.Member.End?.Outcome));
    }

    [Fact]
    public void An_operator_extraction_ends_the_round_without_an_elevator()
    {
        ScriptedPlayer session = new();
        Assert.Equal(AdminRefusal.NotPossessed, session.Channels.Extract());
        session.Possess();
        (_, double at) = session.Settle(30, 101, session.Member.Spawn.Location);

        Assert.Equal(AdminRefusal.None, session.Channels.Extract());
        Assert.Equal(AdminRefusal.Departed, session.Channels.Extract());
        Assert.False(session.Member.Departed);

        session.Sent.Clear();
        session.Service(at + 0.05);
        Assert.Equal(FunctionNames.ClientNotifyExtracted, Assert.Single(Calls(session)).Name);
        Assert.True(session.Member.Departed);
        Assert.Equal(RaidOutcomes.Extracted, session.Member.End?.Outcome);
        Assert.Matches(@"^operator@\d+\.\d{3}$", session.Channels.Departure);
        Assert.All(session.Raid.Extraction.Points, point => Assert.Null(session.Raid.ExtractionStates.Departure(point.Index)));

        session.Service(at + 0.1);
        Assert.Matches(@"^operator@\d+\.\d{3} transition@\d+\.\d{3}$", session.Channels.Departure);
    }

    [Fact]
    public void Extraction_finalizes_inventory_with_start_loadout_and_full_surviving_loadout()
    {
        (ScriptedPlayer session, double leaves) = Departing(InventoryTests.StandardLoadout());
        RaidInventory inventory = session.Member.Inventory;
        session.Service(leaves + 0.05);
        session.Sent.Clear();
        session.Service(leaves + 0.1);

        Dictionary<string, object?> parameters = Calls(session)
            .Single(call => call.Name == EndOfRoundPrefix + FunctionNames.ClientFinalizeInventory).Parameters;
        Dictionary<string, object?> inData = Assert.IsType<Dictionary<string, object?>>(parameters[PropertyNames.InData]);
        Dictionary<string, object?> start = Assert.IsType<Dictionary<string, object?>>(inData["LoadoutStartOfRound"]);
        Dictionary<string, object?> end = Assert.IsType<Dictionary<string, object?>>(inData["LoadoutEndOfRound"]);

        // Start-of-round snapshot reflects the player's entered loadout.
        Assert.Equal(inventory.FrameAssetId, start["LoadoutFrameItemAssetId"]);
        Assert.Equal(inventory.AugmentAssetId ?? 0L, start["AugmentItemAssetId"]);
        Assert.NotEmpty(Assert.IsType<object[]>(start["Items"]));
        Assert.Equal(inventory.MaxWeight, start["MaxLoadoutWeight"]);

        // End-of-round snapshot on extraction preserves the augment (no death loss transform) and every carried item.
        Assert.Equal(inventory.FrameAssetId, end["LoadoutFrameItemAssetId"]);
        Assert.Equal(inventory.AugmentAssetId ?? 0L, end["AugmentItemAssetId"]);
        Assert.Equal(inventory.MaxWeight, end["MaxLoadoutWeight"]);
        Assert.Equal(start["Weapon0Index"] is >= 0, end["Weapon0Index"] is >= 0);
        Assert.Equal(start["ArmorIndex"] is >= 0, end["ArmorIndex"] is >= 0);
        Assert.Equal(Assert.IsType<object[]>(start["BackpackIndices"]).Length, Assert.IsType<object[]>(end["BackpackIndices"]).Length);
        Assert.Equal(Assert.IsType<object[]>(start["BeltIndices"]).Length, Assert.IsType<object[]>(end["BeltIndices"]).Length);
        Assert.Equal(Assert.IsType<object[]>(start["SafePocketIndices"]).Length, Assert.IsType<object[]>(end["SafePocketIndices"]).Length);
        Assert.Equal(Assert.IsType<object[]>(start["Items"]).Length, Assert.IsType<object[]>(end["Items"]).Length);
        Assert.Equal(start["LoadoutWeight"], end["LoadoutWeight"]);
    }

    // A settled player standing inside elevator 0's zone, and when that elevator leaves on its own after a call
    // (its extraction time over, then its doors closed); serviced up to just before.
    internal static (ScriptedPlayer Session, double Leaves) Departing(PlayerLoadout? loadout = null)
    {
        ScriptedPlayer session = new(loadout: loadout);
        session.Possess();
        (_, double at) = session.Settle(30, 101, Inside(session.Raid));
        Assert.Equal(ExtractionState.Closed, session.Raid.ExtractionStates.Get(0).State);
        double leaves = LeavesAt(session, at);
        session.Service(leaves - 0.1);
        Assert.Equal(ExtractionState.Closing, session.Raid.ExtractionStates.Get(0).State);
        Assert.Equal(string.Empty, session.Channels.Departure);
        Assert.False(session.Member.Departed);
        return (session, leaves);
    }

    private static double LeavesAt(ScriptedPlayer session, double at)
    {
        Assert.NotNull(session.Raid.ExtractionStates.Call(0, TestGameData.CallButton, session.Principal.UserId, session.Raid.WorldSeconds(at)));
        return at + TestGameData.CallSeconds + TestGameData.Raid.Settings.ExtractionReadySeconds + TestGameData.Raid.Settings.ExtractionSeconds
            + TestGameData.Elevator.DoorsSeconds;
    }

    private static Vector3D Inside(RaidWorld raid)
    {
        ExtractionPointPlacement placement = TestGameData.Dam.ExtractionPoints[raid.Extraction.Points[0].Index];
        Vector3D offset = placement.Rotation.Rotate(TestGameData.Elevator.ZoneLocation);
        return new Vector3D(placement.Location.X + offset.X, placement.Location.Y + offset.Y, placement.Location.Z + offset.Z);
    }

    internal static ActorContentBlock ReadyToSpectate(ScriptedPlayer session) =>
        session.Raid.State.Replication.Calls().Call(ClassPaths.PioneerSpectatorManagerComponent, FunctionNames.ServerReadyToSpectate, new Dictionary<string, object?>(), RpcDirection.Server);

    private static Dictionary<string, object?> Members(Dictionary<string, object?> parameters, string name) =>
        Assert.IsType<Dictionary<string, object?>>(parameters[name]);

    // The calls sent on the controller channel, in order: the controller's by name, its end-of-round component's with
    // a prefix; other content of the channel is skipped.
    internal static List<(string Name, Dictionary<string, object?> Parameters)> Calls(ScriptedPlayer session)
    {
        RpcCodec codec = session.Raid.State.Replication.Calls(session.Raid.State.Objects([session.Player.Controller]));
        List<(string, Dictionary<string, object?>)> result = [];
        foreach (ChannelBunch bunch in session.Sent.Where(bunch => bunch is { Channel: ControllerChannel, PackageExports: false }))
        {
            BitReader peek = new(bunch.Payload, bunch.PayloadBits);
            peek.ReadBit();
            BitReader reader = new(bunch.Payload, bunch.PayloadBits);
            string classPath = PlayerClasses.PlayerController.Class;
            string prefix = string.Empty;
            ActorContentBlock block;
            if (peek.ReadBit())
            {
                block = ActorContentBlock.Read(reader);
            }
            else
            {
                NetGuid.Read(peek);
                if (!peek.ReadBit())
                {
                    continue;
                }

                StableSubobjectContent content = StableSubobjectContent.Read(reader);
                if (content.Guid != session.Player.EndOfRound)
                {
                    continue;
                }

                (classPath, prefix, block) = (ClassPaths.EndOfRoundComponent, EndOfRoundPrefix, content.Content);
            }

            foreach ((NetField field, ActorFieldPayload payload) in codec.ReadFields(classPath, block, RpcDirection.Client))
            {
                // Text parameters are only sent empty; they are not decoded.
                bool text = field.Function!.Parameters.Any(path => GameReplication.Catalog.Property(path).Kind == PropertyKind.TextProperty);
                result.Add((prefix + field.Name, text ? [] : codec.ReadParameters(field, payload)));
            }
        }

        return result;
    }

    [Fact]
    public void Extraction_sends_real_journey_summary_from_player_counters()
    {
        (ScriptedPlayer session, double leaves) = Departing(InventoryTests.StandardLoadout());
        PlayerJourney journey = session.Member.Journey;
        journey.RecordLocation(new Vector3D(0, 0, 0));
        journey.RecordLocation(new Vector3D(300, 400, 0));
        journey.RecordConstructDamage();
        journey.RecordPlayerDamage();
        journey.RecordKill();
        journey.RecordContainerOpened();
        journey.RecordRevive();

        session.Service(leaves + 0.05);
        session.Sent.Clear();
        session.Service(leaves + 0.1);

        Dictionary<string, object?> summary = Members(
            Calls(session).Single(call => call.Name == FunctionNames.ReceiveEndOfRoundJourneySummary).Parameters,
            PropertyNames.Summary);
        Assert.NotNull(summary);
        Assert.Equal(true, summary["bHadRecording"]);
        Assert.Equal(1, summary["ExtractionInfoCount"]);
        Assert.True((int)summary["PlayerLocationCount"]! >= 2);
        Assert.True((int)summary["PlayerDamagedCount"]! >= 1);
        Assert.True((int)summary["ConstructDamagedCount"]! >= 1);
        Assert.True((int)summary["PlayerKilledCount"]! >= 1);
        Assert.True((int)summary["ItemLootedCount"]! >= 1);
        Assert.True((int)summary["PlayerRevivedCount"]! >= 1);
        Assert.True((int)summary["ExtractionPointInteractionCount"]! >= 1);
        Assert.True((int)summary["FullPlayerListCount"]! >= 1);
        Assert.True((int)summary["SquadMemberIdsCount"]! >= 1);

        JourneySummarySnapshot snapshot = EndOfRoundJourney.Snapshot(session.Channels, won: true);
        Assert.Equal(RaidOutcomes.Extracted, snapshot.Outcome);
        Assert.NotEmpty(snapshot.Map);
        Assert.True(snapshot.DistanceMeters >= 5.0);
        Assert.Equal(1, snapshot.ContainersOpened);
        Assert.True(snapshot.DurationSeconds >= 0);
    }
}
