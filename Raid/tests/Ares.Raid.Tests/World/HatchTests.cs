using Ares.Common.Game.Inventory;
using Ares.Common.Maps;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class HatchTests
{
    private static readonly ExtractionHatch s_hatch = new("Hatch", new HatchInteraction(0, 0.5, null), [], new HatchInteraction(0, 2, null));

    [Fact]
    public void No_key_opens_a_hatch_the_round_leaves_out()
    {
        HatchStates states = new(s_hatch, openSeconds: 15, count: 1, inService: false);

        Assert.False(states.Unlock(0, 10));
        states.Advance(20);
        Assert.Equal(new HatchState(ExtractionState.Disabled, 0), states.Get(0));
        Assert.Equal((CurrentInteractionState.Disabled, CurrentInteractionState.Disabled), (states.Get(0).Unlock, states.Get(0).Extract));
    }

    [Fact]
    public void An_unlocked_hatch_opens_lets_players_out_one_at_a_time_and_closes()
    {
        HatchStates states = new(s_hatch, openSeconds: 15, count: 2);
        Assert.Equal(new HatchState(ExtractionState.Closed, 0), states.Get(0));
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.Disabled), (states.Get(0).Unlock, states.Get(0).Extract));
        Assert.False(states.Extract(0, 1, 10));

        Assert.True(states.Unlock(0, 10));
        Assert.False(states.Unlock(0, 10.1));
        Assert.Equal(CurrentInteractionState.Ongoing, states.Get(0).Unlock);
        states.Advance(10.4);
        Assert.Equal(ExtractionState.Closed, states.Get(0).State);
        states.Advance(10.7);
        Assert.Equal(new HatchState(ExtractionState.Ready, 10.5), states.Get(0));
        Assert.Equal((CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Idle), (states.Get(0).Unlock, states.Get(0).Extract));
        Assert.Equal(ExtractionState.Closed, states.Get(1).State);

        Assert.True(states.Extract(0, 1, 12));
        Assert.False(states.Extract(0, 2, 12.5));
        Assert.Equal(CurrentInteractionState.Ongoing, states.Get(0).Extract);
        states.Advance(13.9);
        Assert.Null(states.Departure(1));
        states.Advance(14.1);
        Assert.Equal(new HatchDeparture(0, 12, 14), states.Departure(1));
        Assert.True(states.Extract(0, 2, 14.2));
        states.CancelExit(0, 1);
        Assert.Equal(CurrentInteractionState.Ongoing, states.Get(0).Extract);
        states.CancelExit(0, 2);
        Assert.Equal(CurrentInteractionState.Idle, states.Get(0).Extract);

        states.Advance(25.6);
        Assert.Equal(new HatchState(ExtractionState.Closed, 25.5), states.Get(0));
        Assert.Null(states.Departure(2));
        Assert.True(states.Unlock(0, 30));
    }

    [Fact]
    public void A_player_leaving_when_the_open_time_ends_still_gets_out()
    {
        HatchStates states = new(s_hatch, openSeconds: 15, count: 1);
        states.Unlock(0, 0);
        states.Advance(1);
        Assert.True(states.Extract(0, 1, 15));

        states.Advance(16);
        Assert.Equal(ExtractionState.Ready, states.Get(0).State);
        states.Advance(18);
        Assert.Equal(new HatchDeparture(0, 15, 17), states.Departure(1));
        Assert.Equal(new HatchState(ExtractionState.Closed, 17), states.Get(0));

        states.Unlock(0, 20);
        states.Advance(21);
        Assert.False(states.Extract(0, 2, 35.5));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_timestamps_do_not_wedge_hatch_unlock_or_exit(double badTime)
    {
        HatchStates states = new(s_hatch, openSeconds: 15, count: 1);

        Assert.False(states.Unlock(0, badTime));
        Assert.Equal(new HatchState(ExtractionState.Closed, 0), states.Get(0));

        Assert.True(states.Unlock(0, 10));
        states.Advance(badTime);
        Assert.Equal(ExtractionState.Closed, states.Get(0).State);
        Assert.Equal(10, states.Get(0).UnlockedAt);

        states.Advance(11);
        Assert.Equal(ExtractionState.Ready, states.Get(0).State);
        Assert.False(states.Extract(0, 1, badTime));
        Assert.Null(states.Get(0).Exit);

        Assert.True(states.Extract(0, 1, 12));
        states.Advance(badTime);
        Assert.Null(states.Departure(1));
        states.Advance(15);
        Assert.Equal(new HatchDeparture(0, 12, 14), states.Departure(1));
    }

    [Fact]
    public void A_hatch_spawns_closed_at_its_marker_with_only_its_unlock_usable()
    {
        ScriptedPlayer session = new();
        HatchCatalog catalog = session.Raid.Hatches;
        Assert.Equal(TestGameData.Dam.Hatches, catalog.Hatches.Select(hatch => hatch.Placement));
        Hatch hatch = catalog.Hatches[1];
        Assert.Same(hatch, catalog.ByInteraction(hatch.Unlock));
        Assert.Same(hatch, catalog.ByInteraction(hatch.Extraction));
        Assert.Null(catalog.ByInteraction(hatch.Guid));

        // The class default, the data asset and the exit animation set are loadable paths.
        List<string> paths = [];
        foreach (ChannelBunch export in catalog.ExportBunches(hatch))
        {
            (ObjectExports exports, IReadOnlyList<ulong> roots) = ObjectExports.Read(new BitReader(export.Payload, export.PayloadBits));
            StaticObjectExport named = Assert.IsType<StaticObjectExport>(exports.Records[Assert.Single(roots)]);
            paths.Add($"{Assert.IsType<StaticObjectExport>(exports.Records[named.OuterGuid]).Path}.{named.Path}");
            Assert.All(exports.Records.Values.OfType<StaticObjectExport>(), record => Assert.False(record.NoLoad, record.Path));
        }

        string animation = TestGameData.Dam.ExtractionHatch.Extract.AnimationContainer!;
        Assert.Equal([HatchClasses.Blueprint.Archetype, hatch.Placement.DataAsset, $"{animation}.{animation.Split('/')[^1]}"], paths);

        HatchState start = session.Raid.HatchStates.Get(hatch.Index);
        ChannelBunch open = catalog.OpenBunch(hatch, 300, 1, start);
        Assert.True(open is { Opened: true, MustBeMapped: true, Channel: 300 });
        ChannelBunch interactions = catalog.InteractionBunch(hatch, 300, start);
        BitReader reader = new(interactions.Payload, interactions.PayloadBits);
        Dictionary<string, object?> unlock = Interaction(reader, hatch, hatch.Unlock);
        Dictionary<string, object?> extract = Interaction(reader, hatch, hatch.Extraction);
        Assert.Equal(0, reader.Remaining);
        Assert.Equal((ulong)CurrentInteractionState.Disabled, extract[PropertyNames.CurrentInteractionState]);
        Assert.Equal(hatch.Mesh, unlock[PropertyNames.AttachParent]);
        Assert.Equal(hatch.Mesh, extract[PropertyNames.AttachParent]);

        // Opening it changes the actor and both interactions; the same state again changes nothing.
        HatchState ready = new(ExtractionState.Ready, 42.5);
        ChannelBunch update = Assert.IsType<ChannelBunch>(catalog.UpdateBunch(hatch, 300, start, ready));
        reader = new BitReader(update.Payload, update.PayloadBits);
        Dictionary<string, object?> actor = Codec(hatch).Decode(new PropertyLayout(GameReplication.Catalog, HatchClasses.ActorClass), ActorContentBlock.Read(reader), swapActorRoles: false);
        Assert.Equal(((ulong)ExtractionState.Ready, 42.5), (actor[PropertyNames.State], actor[PropertyNames.StateChangeTimestamp]));
        Assert.Equal((ulong)CurrentInteractionState.SuccessDisabled, Interaction(reader, hatch, hatch.Unlock)[PropertyNames.CurrentInteractionState]);
        Assert.Equal((ulong)CurrentInteractionState.Idle, Interaction(reader, hatch, hatch.Extraction)[PropertyNames.CurrentInteractionState]);
        Assert.Equal(0, reader.Remaining);
        Assert.Null(catalog.UpdateBunch(hatch, 300, ready, ready));
    }

    [Fact]
    public void A_hatch_stays_closed_without_its_key()
    {
        (ScriptedPlayer session, uint frame, double at) = AtHatches(withKey: false);
        Hatch hatch = session.Raid.Hatches.Hatches[0];

        session.Input(frame, frame + 3, hatch.Unlock, focus: hatch.Unlock);
        session.Service(at + 1);

        Assert.Equal((0, 1), (session.Channels.HatchUnlocks, session.Channels.MissingHatchKeys));
        Assert.Equal(ExtractionState.Closed, session.Raid.HatchStates.Get(0).State);
        Assert.Empty(session.Channels.RefusedInteractionRequests);
    }

    [Fact]
    public void A_key_opens_a_hatch_and_the_player_extracts_through_it()
    {
        (ScriptedPlayer session, uint frame, double at) = AtHatches(withKey: true);
        Hatch hatch = session.Raid.Hatches.Hatches[0];
        DoorKey key = Assert.Single(session.Raid.Hatches.Keys);
        Assert.Equal(1, session.Member.Inventory.Carrying(key.AssetIndexes));

        // The key is gone at the press and the hatch opens once the press has run.
        session.Input(frame, frame + 3, hatch.Unlock, focus: hatch.Unlock);
        session.Service(at);
        Assert.Equal((1, 0), (session.Channels.HatchUnlocks, session.Channels.MissingHatchKeys));
        Assert.Equal(0, session.Member.Inventory.Carrying(key.AssetIndexes));
        double open = at + TestGameData.Dam.ExtractionHatch.Unlock.EndsAt(0) + 0.1;
        session.Service(open);
        Assert.Equal(ExtractionState.Ready, session.Raid.HatchStates.Get(0).State);
        session.Service(open + 0.1);
        Assert.StartsWith("0:Ready@", session.Channels.HatchStates, StringComparison.Ordinal);

        // Leaving takes the exit's own time, then the round ends like any extraction, with the hatch as its type.
        session.Input(frame + 3, frame + 6, hatch.Extraction, focus: hatch.Extraction);
        session.Service(open + 0.2);
        Assert.Equal(1, session.Channels.HatchExits);
        Assert.Equal(CurrentInteractionState.Ongoing, session.Raid.HatchStates.Get(0).Extract);
        Assert.False(session.Member.Departed);
        session.Sent.Clear();
        for (double later = open + 0.3; later < open + 5 && !session.Member.Departed; later += 0.1)
        {
            session.Service(later);
        }

        // The character's interactor gets its interaction's end.
        ChannelBunch ended = Bunches.Actor(ChannelLayout.Pawn, session.Raid.State.InteractorCall(session.Player,
            FunctionNames.ClientEndInteractionSuccessfullyImplementation, hatch.Extraction, HatchClasses.InteractionClass).Write);
        Assert.Contains(session.Sent, bunch => bunch.Channel == ended.Channel && bunch.Payload.AsSpan().SequenceEqual(ended.Payload));
        Assert.True(session.Member.Departed);
        (string name, Dictionary<string, object?> parameters) = DepartureTests.Calls(session)[0];
        Assert.Equal(FunctionNames.ClientNotifyExtracted, name);
        Assert.Equal(new GameplayTag(TestGameData.Dam.ExtractionHatch.ExtractionType), parameters[PropertyNames.ExtractionType]);
        Assert.Matches(@"^hatch0@\d+\.\d{3}", session.Channels.Departure);
        Assert.Equal(CurrentInteractionState.Idle, session.Raid.HatchStates.Get(0).Extract);
    }

    [Fact]
    public void The_used_key_leaves_the_client_while_the_player_stands_on_the_hatch()
    {
        // The level's collision holds the ground, but not the hatch the raid spawned on it.
        const double HatchHeight = 60;
        Vector3D ground = new ScriptedPlayer().Member.Spawn.Location;
        MapCollision level = Movement.ScriptedClient.Map((ground with { Z = ground.Z - 10 }, new System.Numerics.Vector3(5000, 5000, 10)));
        (ScriptedPlayer session, uint frame, double at) = AtHatches(withKey: true, level);
        Vector3D onHatch = ground with { Z = ground.Z + HatchHeight };
        Hatch hatch = session.Raid.Hatches.Hatches[0];
        for (int step = 0; step < 10; step++)
        {
            session.Input(frame, frame + 3, position: onHatch, focus: hatch.Unlock);
            session.Service(at);
            (frame, at) = (frame + 3, at + 0.1);
        }

        session.Input(frame, frame + 3, hatch.Unlock, focus: hatch.Unlock, position: onHatch);
        session.Service(at);
        Assert.Equal(1, session.Channels.HatchUnlocks);
        int sent = session.Channels.BlackboardFrames;

        // Once the interaction's ending has played (two seconds), the character's next frame carries the inventory without the key.
        double shown = at + TestGameData.Dam.ExtractionHatch.Unlock.EndsAt(0) + 2.5;
        while (at < shown)
        {
            (frame, at) = (frame + 3, at + 0.1);
            session.Input(frame, frame + 3, focus: hatch.Unlock, position: onHatch);
            session.Service(at);
        }

        Assert.Equal(sent + 1, session.Channels.BlackboardFrames);
    }

    [Fact]
    public void The_client_may_use_an_opened_hatch_at_once_and_climbs_in_undisturbed()
    {
        (ScriptedPlayer session, uint frame, double at) = AtHatches(withKey: true);
        Hatch hatch = session.Raid.Hatches.Hatches[0];
        Vector3D position = session.Member.Spawn.Location;
        session.Input(frame, frame + 3, hatch.Unlock, focus: hatch.Unlock, position: position);
        session.Service(at);
        int sent = session.Channels.BlackboardFrames;
        at += TestGameData.Dam.ExtractionHatch.Unlock.EndsAt(0) + 0.1;
        session.Input(frame + 3, frame + 6, focus: hatch.Unlock, position: position);
        session.Service(at);
        Assert.Equal(ExtractionState.Ready, session.Raid.HatchStates.Get(0).State);

        // The unlock's ending still holds the frames of a player looking at the console, not of one turning to the hatch.
        Assert.Equal(sent, session.Channels.BlackboardFrames);
        session.Input(frame + 6, frame + 9, focus: hatch.Extraction, position: position);
        session.Service(at + 0.1);
        session.Service(at + 0.15);
        Assert.Equal(sent + 1, session.Channels.BlackboardFrames);

        // The client plays the climb itself: no frame resets it, even when its focus changes meanwhile.
        session.Input(frame + 9, frame + 12, hatch.Extraction, focus: hatch.Extraction, position: position);
        session.Service(at + 0.2);
        Assert.Equal(1, session.Channels.HatchExits);
        session.Input(frame + 12, frame + 15, position: position);
        for (double later = at + 0.3; later < at + 0.2 + TestGameData.Dam.ExtractionHatch.Extract.EndsAt(0); later += 0.1)
        {
            session.Service(later);
        }

        Assert.Equal(sent + 1, session.Channels.BlackboardFrames);
    }

    [Theory]
    [InlineData("stunned", false, 0)]
    [InlineData("pushed", false, 0)]
    [InlineData("downed", true, 0)]
    [InlineData("dead", false, 1)]
    public void A_raider_who_goes_down_still_climbs_into_the_hatch_but_not_one_who_is_stunned_pushed_or_dies(string what, bool goesOn, int clientTold)
    {
        (ScriptedPlayer session, uint frame, double at) = AtHatches(withKey: true);
        Hatch hatch = session.Raid.Hatches.Hatches[0];
        Vector3D position = session.Member.Spawn.Location;
        session.Input(frame, frame + 3, hatch.Unlock, focus: hatch.Unlock, position: position);
        session.Service(at);
        session.Service(at += TestGameData.Dam.ExtractionHatch.Unlock.EndsAt(0) + 0.1);
        session.Input(frame + 3, frame + 6, hatch.Extraction, focus: hatch.Extraction, position: position);
        session.Service(at += 0.1);
        Assert.Equal(CurrentInteractionState.Ongoing, session.Raid.HatchStates.Get(0).Extract);

        session.Sent.Clear();
        session.Suffer(what);
        session.Input(frame + 6, frame + 9, focus: hatch.Extraction, position: position);
        session.Service(at + 0.1);

        Assert.Equal(goesOn ? CurrentInteractionState.Ongoing : CurrentInteractionState.Idle, session.Raid.HatchStates.Get(0).Extract);
        Assert.Equal(clientTold, session.InteractionsEnded);
    }

    // A possessed player whose client has every hatch, with or without a hatch key in the backpack.
    internal static (ScriptedPlayer Session, uint Frame, double At) AtHatches(bool withKey, MapCollision? collision = null)
    {
        PlayerLoadout loadout = InventoryTests.StandardLoadout();
        if (withKey)
        {
            DoorUnlockItem unlock = Assert.Single(TestGameData.Dam.ExtractionHatch.UnlockItems);
            ItemDefinition item = TestGameData.Data.Items.All.First(candidate => candidate.ItemClass == unlock.ItemClass);
            loadout = DoorUnlockTests.WithBackpackItem(loadout, item.AssetId);
        }

        ScriptedPlayer session = new(loadout: loadout, collision: collision);
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);
        for (int step = 0; step < 10 && session.Channels.HatchesReady < session.Raid.Hatches.Hatches.Count; step++)
        {
            session.Service(at);
            at += 0.1;
        }

        Assert.Equal(4, session.Channels.HatchesReady);
        return (session, frame, at);
    }

    private static Dictionary<string, object?> Interaction(BitReader reader, Hatch hatch, ulong component)
    {
        StableSubobjectContent content = StableSubobjectContent.Read(reader);
        Assert.Equal(component, content.Guid);
        return Codec(hatch).Decode(new PropertyLayout(GameReplication.Catalog, HatchClasses.InteractionClass), content.Content);
    }

    private static PropertyCodec Codec(Hatch hatch) => new(new ValueCodec(GameReplication.Catalog,
        [KnownEnums.NetRole, DoorClasses.InteractionState, ExtractionClasses.StateEnum, HatchClasses.InteractionTypeEnum],
        new Dictionary<ulong, string> { [hatch.Mesh] = HatchClasses.MeshClass }));
}
