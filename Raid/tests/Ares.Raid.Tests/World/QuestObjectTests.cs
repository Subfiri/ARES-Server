using Ares.Common.Testing;
using Ares.Raid.Tests.Quests;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The objects a made-up map places for quests, as the clients of a raid hear of them.</summary>
public sealed class QuestObjectTests
{
    private const string Cell = "/Game/Synthetic/Cells/QuestObjects";
    private const string OtherCell = "/Game/Synthetic/Cells/MoreQuestObjects";
    private const string Quest = "DA_InteractQuest_Radio";
    private const long QuestId = 9;
    private const string Breach = "BreachInteraction";
    private const string Inspect = "InspectInteraction";

    // More than there are channels for them.
    private const int Crowd = 40;

    private static readonly Lazy<RaidGameData> s_raid = new(() => SyntheticHarvester.EmptyMap(Cell, content => content with
    {
        StreamingCells = [.. content.StreamingCells, OtherCell],
        QuestObjects =
        [
            .. Enumerable.Range(0, Crowd).Select(index => new QuestObject(OtherCell, $"Radio_{index}", [new QuestInteraction(InteractQuestMembers.DefaultInteraction, [Quest])])),
            new QuestObject(Cell, "Wreck", [new QuestInteraction(Breach, ["DA_InteractQuest_Breach"]), new QuestInteraction(Inspect, ["DA_InteractQuest_Inspect", Quest])]),
        ],
    }, questTargets: QuestGoals.Targets([new QuestTarget(QuestId, Quest, QuestTargetKind.Interaction)])), LazyThreadSafetyMode.ExecutionAndPublication);

    [Fact]
    public void A_client_hears_that_the_interactions_of_a_quest_object_are_not_for_everyone_and_the_channel_goes_dormant()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        QuestObjectCatalog catalog = player.Raid.QuestObjects;
        raid.Run(1);
        Assert.Empty(OnChannels(player));

        player.ReportVisible((Cell, true, false));
        raid.Run(1);

        ChannelBunch[] bunches = OnChannels(player);
        Assert.Equal([(true, null), (false, Bunches.Dormancy)], bunches.Select(bunch => (bunch.Opened, bunch.CloseReason)));
        Assert.Equal([(catalog.Interactions(Crowd)[0], InteractionAccess.AllowedById), (catalog.Interactions(Crowd)[1], InteractionAccess.AllowedById)], Access(bunches[0]));
        Assert.Equal("ready=1 channels=0 failed=0", player.Channels.QuestObjects);

        // Nothing more is said of it, and nothing of the objects in a level the client does not show.
        player.Sent.Clear();
        raid.Run(2);
        Assert.Empty(OnChannels(player));
    }

    [Fact]
    public void Its_interactions_are_named_by_their_place_on_the_map_and_never_loaded()
    {
        QuestObjectCatalog catalog = Player().Raid.QuestObjects;
        ChannelBunch[] bunches = [.. catalog.ExportBunches(Crowd)];
        Assert.Equal(2, bunches.Length);

        (ObjectExports exports, IReadOnlyList<ulong> roots) = ObjectExports.Read(new BitReader(bunches[1].Payload, bunches[1].PayloadBits));
        Assert.Equal([catalog.Interactions(Crowd)[1]], roots);
        StaticObjectExport[] records = [.. exports.Records.Values.OfType<StaticObjectExport>()];
        Assert.Superset(new HashSet<string>([Cell, "Wreck", Inspect], StringComparer.Ordinal), records.Select(record => record.Path).ToHashSet(StringComparer.Ordinal));
        Assert.All(records, record => Assert.True(record.NoLoad, record.Path));
    }

    [Fact]
    public void Many_objects_share_a_few_channels()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        player.ReportVisible((OtherCell, true, false));
        raid.Run(3);

        ChannelBunch[] opened = [.. OnChannels(player).Where(bunch => bunch.Opened)];
        Assert.True(player.Raid.Channels.QuestObjects.Count < Crowd);
        Assert.Equal(Crowd, opened.SelectMany(Access).Select(entry => entry.Interaction).Distinct().Count());
        Assert.Equal(Crowd, opened.Length);
        Assert.Equal($"ready={Crowd} channels=0 failed=0", player.Channels.QuestObjects);
    }

    /// <summary>A client that loads a level again has the objects as the map places them, with their prompts.</summary>
    [Fact]
    public void A_client_hears_it_again_when_the_level_comes_back()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        player.ReportVisible((Cell, true, false));
        raid.Run(1);
        player.ReportVisible((Cell, false, false));
        raid.Run(1);
        Assert.Equal("ready=0 channels=0 failed=0", player.Channels.QuestObjects);

        player.Sent.Clear();
        player.ReportVisible((Cell, true, false));
        raid.Run(1);
        Assert.Single(OnChannels(player), bunch => bunch.Opened);
        Assert.Equal("ready=1 channels=0 failed=0", player.Channels.QuestObjects);
    }

    [Fact]
    public void An_object_the_client_does_not_find_is_not_sent_again()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        player.ReportVisible((Cell, true, false));
        raid.Run(1);
        player.Sent.Clear();
        player.Channels.ActorChannelFailed(player.Raid.Channels.QuestObjects.First);
        raid.Run(1);

        Assert.Empty(OnChannels(player));
        Assert.Equal("ready=1 channels=0 failed=1", player.Channels.QuestObjects);
    }

    [Fact]
    public void A_goal_finds_the_interactions_that_count_for_it()
    {
        QuestObjectCatalog catalog = Player().Raid.QuestObjects;
        ulong[] interactions = [.. catalog.For(QuestId).Select(use => use.Id)];

        Assert.Equal(Crowd + 1, interactions.Length);
        Assert.Contains(catalog.Interactions(Crowd)[1], interactions);
        Assert.DoesNotContain(catalog.Interactions(Crowd)[0], interactions);
        Assert.Empty(catalog.For(QuestId + 1));
        Assert.Equal((Crowd, "Wreck"), (catalog.Find(catalog.Interactions(Crowd)[1])!.Index, catalog.Find(catalog.Interactions(Crowd)[1])!.Object.Actor));
        Assert.Equal([QuestId], catalog.Ids(["DA_InteractQuest_Elsewhere", Quest]));
    }

    [Fact]
    public void A_map_without_quest_objects_has_no_channels_for_them()
    {
        ChannelLayout layout = new(0, 0, 0, 0, 1, 0, 0, 0);

        Assert.Equal(0, layout.QuestObjects.Count);
    }

    private static ScriptedPlayer Player()
    {
        _ = RealGameData.Require();
        return new ScriptedPlayer(gameData: s_raid.Value) { Member = { Vanished = true } };
    }

    // The bunches on the objects' channels.
    private static ChannelBunch[] OnChannels(ScriptedPlayer player) => [.. player.Sent.Where(bunch => player.Raid.Channels.QuestObjects.Contains(bunch.Channel))];

    // What an opening bunch says of the object's interactions: who may use each, and nothing else.
    private static IEnumerable<(ulong Interaction, InteractionAccess Access)> Access(ChannelBunch bunch)
    {
        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, [Carryables.InteractionAccess]));
        PropertyLayout layout = new(GameReplication.Catalog, ClassPaths.StandardInteractionComponent);
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        NetGuid.Read(reader);
        ActorContentBlock.Read(reader);
        List<(ulong, InteractionAccess)> access = [];
        while (reader.Remaining > 0)
        {
            bool hasLayout = reader.ReadBit();
            Assert.False(reader.ReadBit());
            ulong interaction = NetGuid.Read(reader);
            Assert.True(reader.ReadBit());
            uint size = reader.ReadPacked();
            KeyValuePair<string, object?> member = Assert.Single(codec.Decode(layout, new ActorContentBlock(reader.ReadBitArray(size), size, hasLayout)));
            Assert.Equal(PropertyNames.InteractionAccess, member.Key);
            access.Add((interaction, (InteractionAccess)Assert.IsType<ulong>(member.Value)));
        }

        return access;
    }
}
