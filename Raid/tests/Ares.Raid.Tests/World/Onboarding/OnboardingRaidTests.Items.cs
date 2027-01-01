using Ares.Common.Game;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World.Onboarding;

/// <summary>What lies in the first raid for the player to take: the map's own pickups and containers.</summary>
public sealed partial class OnboardingRaidTests
{
    private const string PlacedDuck = "Pickup_1";

    [Fact]
    public void A_pickup_of_the_level_is_the_one_the_client_has_already()
    {
        ScriptedPlayer session = Join(s_game.Value);
        WorldPickup pickup = Assert.Single(session.Raid.Pickups.All);
        ShowPickup(session, pickup);

        Assert.All((ulong[])[pickup.Guid, pickup.Interaction, pickup.RootCollider], guid => Assert.True(NetGuid.IsStatic(guid)));
        string level = $"{LevelCopyNames.Package(s_dynamic)}/{s_dynamic.WorldName}/PersistentLevel/{PlacedDuck}";
        Assert.Equal($"{level}/{Pickups.InteractionComponent}", NamedPath(session, pickup.Interaction));
        Assert.Equal($"{level}/{Pickups.RootColliderComponent}", NamedPath(session, pickup.RootCollider));

        // Its channel names the actor of the level and spawns none.
        ChannelBunch open = Assert.Single(session.Sent, bunch => Opens(bunch, pickup));
        BitReader reader = new(open.Payload, open.PayloadBits);
        Assert.Equal(pickup.Guid, NetGuid.Read(reader));
        PickupProperties properties = Properties(session, pickup, ActorContentBlock.Read(reader));
        Assert.Equal(new PickupProperties
        {
            Role = NetRole.Authority,
            RemoteRole = NetRole.SimulatedProxy,
            DataAsset = pickup.DataAsset,
            Item = new PickupItem { DataAssetIndex = pickup.Item.AssetIndex, Quality = 0, Amount = 1, Guid = pickup.Item.Id },
        }, properties);
        Assert.Equal(0, reader.Remaining);
        Assert.Equal(CurrentInteractionState.Idle, InteractionStateAfter(session, pickup, open));
    }

    [Fact]
    public void A_pickup_of_the_level_waits_until_the_client_shows_the_level()
    {
        string later = TestGameData.Dam.Doors[0].Cell;
        ScriptedPlayer session = Join(Game(RaidSettings.Default, later));
        WorldPickup pickup = Assert.Single(session.Raid.Pickups.All);
        double at = session.Now;
        for (int step = 0; step < 100; step++)
        {
            session.Service(at += 0.1);
        }

        Assert.DoesNotContain(session.Sent, bunch => Opens(bunch, pickup));
        Assert.False(session.Channels.HasPickup(pickup.Index));

        session.ReportVisible((later, true, false));
        ShowPickup(session, pickup);
        Assert.Contains(session.Sent, bunch => Opens(bunch, pickup));
    }

    [Fact]
    public void The_player_takes_a_pickup_of_the_level_and_it_is_gone()
    {
        ScriptedPlayer session = Join(s_game.Value);
        WorldPickup pickup = Assert.Single(session.Raid.Pickups.All);
        double at = ShowPickup(session, pickup);
        session.Sent.Clear();

        uint frame = 33;
        session.Input(30, frame, pickup.Interaction, pickup.Interaction, s_start);
        Stand(0.6);

        ContainerItem taken = Assert.Single(session.Member.Inventory.Containers.SelectMany(container => container.Items).OfType<ContainerItem>(), item => item.Id == pickup.Item.Id);
        Assert.Equal((pickup.Item.AssetIndex, 1), (taken.AssetIndex, taken.Amount));

        // The channel opens again for the same actor, which floats to the player and can't be pressed any more.
        ChannelBunch wake = Assert.Single(session.Sent, bunch => Opens(bunch, pickup));
        BitReader reader = new(wake.Payload, wake.PayloadBits);
        Assert.Equal(pickup.Guid, NetGuid.Read(reader));
        PickupProperties properties = Properties(session, pickup, ActorContentBlock.Read(reader));
        Assert.Equal((0, session.Player.Pawn), (properties.Item!.Amount, properties.PickedUpBy));
        Assert.Equal(CurrentInteractionState.SuccessDisabled, InteractionStateAfter(session, pickup, wake));

        // Then the client destroys the actor of its level.
        Stand(1);
        Assert.True(session.Raid.Pickups.All[pickup.Index].Destroyed);
        Assert.False(session.Channels.HasPickup(pickup.Index));
        ChannelBunch destroy = Assert.Single(session.Sent, bunch => bunch.CloseReason == Bunches.Destroyed);
        Assert.True(destroy.Opened);
        Assert.Equal(pickup.Guid, NetGuid.Read(new BitReader(destroy.Payload, destroy.PayloadBits)));
        return;

        void Stand(double seconds)
        {
            for (double end = at + seconds; at < end;)
            {
                session.Service(at += 0.1);
                session.Input(frame, frame += 3, position: s_start);
            }
        }
    }

    [RealDataFact]
    public void Everything_the_real_map_places_holds_something_and_can_be_taken()
    {
        string copies = Path.Combine(RealGameData.Directory!, MapTables.LevelCopies(GameNames.Maps.Onboarding));
        Assert.SkipUnless(File.Exists(copies), "The game data was extracted without the onboarding raid.");
        GameDataSet data = GameDataSet.Load(RealGameData.Directory!, MapSelection.Only(GameNames.Maps.Onboarding));
        RaidWorlds worlds = new(new RaidGameData(data, data.Map(GameNames.Maps.Onboarding), ShippedContent.Value), () => 0);
        worlds.Prepare("onboarding", [42]);
        RaidWorld raid = worlds.Current!;

        Assert.Equal(
            [
                "Loot.Container.OnboardingBackpack.A", "Loot.Container.OnboardingBackpack.B", "Loot.Container.OnboardingBackpack.C", "Loot.Container.OnboardingBackpack.D",
                "Loot.Container.OnboardingBackpack.E", "Loot.Container.OnboardingDownedRaider", "Loot.Container.OnboardingMedicalBag", "Loot.Container.OnboardingTutorialContainer",
                "Loot.Container.TorchGinger",
            ],
            raid.Loot.Containers.Select(container => container.Tag).Order(StringComparer.Ordinal));
        Assert.Empty(raid.Loot.Placeholders);
        Assert.All(raid.Loot.Containers, container => Assert.NotEmpty(container.Contents.Stacks));
        Assert.Equal(["DA_Item_HealthPack_01 x1", "DA_Item_Salvage_Trinket_RubberDuck_Standard x1"],
            raid.Pickups.All.Select(pickup => $"{raid.GameData.Items.Carried[pickup.Item.AssetIndex].TechnicalName} x{pickup.Item.Amount}").Order(StringComparer.Ordinal));
        Assert.All(raid.Pickups.All, pickup => Assert.NotNull(pickup.InLevel));
    }

    // Waits until the client has the pickup, beside which the player stands.
    private static double ShowPickup(ScriptedPlayer session, WorldPickup pickup)
    {
        double at = session.Now;
        for (int step = 0; step < 100 && !session.Channels.HasPickup(pickup.Index); step++)
        {
            session.Service(at += 0.1);
        }

        Assert.True(session.Channels.HasPickup(pickup.Index));
        for (int step = 0; step < 5; step++)
        {
            session.Service(at += 0.1);
        }

        return at;
    }

    private static string NamedPath(ScriptedPlayer session, ulong guid) =>
        PathOf(session.Sent.Where(bunch => bunch.PackageExports).Select(Records).First(records => records.ContainsKey(guid)), guid);

    private static bool Opens(ChannelBunch bunch, WorldPickup pickup) =>
        bunch is { Opened: true, MustBeMapped: false, PackageExports: false, CloseReason: null, Name: ChannelName.Actor, PayloadBits: > 0 }
        && NetGuid.Read(new BitReader(bunch.Payload, bunch.PayloadBits)) == pickup.Guid;

    private static PickupProperties Properties(ScriptedPlayer session, WorldPickup pickup, ActorContentBlock block)
    {
        Dictionary<ulong, string> objects = new() { [pickup.DataAsset] = Pickups.DataAssetClass, [session.Player.Pawn] = PlayerClasses.OnboardingPawn.Class };
        return PickupProperties.FromValues(new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole], objects))
            .Decode(new PropertyLayout(GameReplication.Catalog, Pickups.ActorClass), block, swapActorRoles: false));
    }

    // What the client hears about the pickup's interaction right after its channel opened: only its state.
    private static CurrentInteractionState InteractionStateAfter(ScriptedPlayer session, WorldPickup pickup, ChannelBunch open)
    {
        ChannelBunch next = session.Sent.SkipWhile(bunch => bunch != open).Skip(1).First(bunch => bunch.Channel == open.Channel);
        BitReader reader = new(next.Payload, next.PayloadBits);
        bool layout = reader.ReadBit();
        Assert.False(reader.ReadBit());
        Assert.Equal(pickup.Interaction, NetGuid.Read(reader));
        Assert.True(reader.ReadBit());
        uint bits = reader.ReadPacked();
        KeyValuePair<string, object?> state = Assert.Single(new PropertyCodec(new ValueCodec(GameReplication.Catalog, [DoorClasses.InteractionState], new Dictionary<ulong, string>()))
            .Decode(new PropertyLayout(GameReplication.Catalog, Pickups.InteractionClass), new ActorContentBlock(reader.ReadBitArray(bits), bits, layout)));
        Assert.Equal(PropertyNames.CurrentInteractionState, state.Key);
        return (CurrentInteractionState)(ulong)state.Value!;
    }
}
