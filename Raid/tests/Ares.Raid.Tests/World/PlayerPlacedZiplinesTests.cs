using System.Numerics;
using System.Text.Json;
using Ares.Common.Game.Inventory;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The zipline of the game data in a raid on nothing but a floor: a raider puts it up, everyone gets it, and anyone rides it.</summary>
public sealed class PlayerPlacedZiplinesTests
{
    private const long Other = 43;
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Press = Allowed | (1UL << WeaponProtocol.FireDownBit) | (1UL << WeaponProtocol.FirePressedBit);

    /// <summary>The free loadout hands one out, and it can be put up from there: one press takes it from the belt.</summary>
    [RealDataFact]
    public void The_zipline_of_the_free_loadout_is_put_up_by_one_press()
    {
        DeployableZiplineDefinition rope = Rope();
        Assert.Contains(rope.TechnicalName, FreeQuickItems());
        ScriptedRaiders raid = Field(rope);
        ScriptedPlayer player = raid.First;
        RaidInventory inventory = player.Member.Inventory;

        Draw(raid);
        Assert.Empty(player.Raid.PlacedZiplines.All);
        Control(raid, Press);
        Control(raid, Allowed | (1UL << WeaponProtocol.FireDownBit));

        RaidPlacedZipline placed = Assert.Single(player.Raid.PlacedZiplines.All);
        Assert.Equal((rope, player.Member.Id), (placed.Zipline, placed.Owner.Id));
        Assert.InRange(placed.Place.Span.Start.Location.X, 100, 140);
        Assert.InRange(placed.Place.Span.End.Location.X, 5000, 6000);
        Assert.Equal(1, inventory.Containers[inventory.Belt].Items[0]?.Amount);

        // The button is still down: another one needs another press.
        Control(raid, Allowed | (1UL << WeaponProtocol.FireDownBit));
        raid.Run(1);
        Assert.Single(player.Raid.PlacedZiplines.All);
    }

    [RealDataFact]
    public void It_can_be_held()
    {
        DeployableZiplineDefinition rope = Rope();
        ItemDefinition item = TestGameData.Data.Items.ByTechnicalName[rope.TechnicalName];
        ItemTraits traits = TestGameData.Items.Traits.Of(item.UsableIndex);

        Assert.Equal((rope, rope.ItemClass), (traits.Zipline, traits.HeldClass));
        Assert.NotNull(traits.QuickUse);
        Assert.Equal(rope, HandItemUse.Of(traits)?.Zipline);
    }

    /// <summary>A place where it cannot go leaves it in the belt.</summary>
    [RealDataFact]
    public void Where_it_cannot_go_it_stays_in_the_belt()
    {
        ScriptedRaiders raid = Field(Rope(), wall: true);
        ScriptedPlayer player = raid.First;
        RaidInventory inventory = player.Member.Inventory;

        Draw(raid);
        Control(raid, Press);
        Control(raid, Allowed);

        Assert.Empty(player.Raid.PlacedZiplines.All);
        Assert.Equal(2, inventory.Containers[inventory.Belt].Items[0]?.Amount);
        Assert.Equal(ItemEndUseReason.Cancelled, player.Member.Weapons.UseState?.EndReason);
    }

    [RealDataFact]
    public void Everyone_gets_the_near_anchor_then_the_far_one_then_the_line()
    {
        ScriptedRaiders raid = Field(Rope());
        ScriptedPlayer player = raid.First;
        RaidPlacedZipline placed = Put(raid);

        raid.Run(0.3);
        Assert.Equal([PlacedZiplineBunches.Start(placed.Index)], Opened(player));
        raid.Run(1.5);
        ulong[] all = [PlacedZiplineBunches.Start(placed.Index), PlacedZiplineBunches.End(placed.Index), PlacedZiplineBunches.Line(placed.Index)];
        Assert.Equal(all, Opened(player));

        ScriptedPlayer late = raid.Join(Other, InventoryTests.StandardLoadout() with { UserId = Other });
        raid.Run(1.5);
        Assert.Equal(all, Opened(late));
    }

    /// <summary>A client gets a line that hangs on the near anchor at its own place, whichever way that faces, and that names where it ends.</summary>
    [RealDataFact]
    public void The_line_hangs_on_the_near_anchor_and_names_where_it_ends()
    {
        ScriptedPlayer player = Field(Rope()).First;
        ZiplineSpan span = new(new DeployPlacement(new Vector3D(300, 0, 0), new Rotator(0, 90, 0)), new DeployPlacement(new Vector3D(300, 2000, 0), new Rotator(0, -90, 0)));
        player.Raid.PutDown(player.Member, new PutUpZipline(Rope(), new ZiplinePlace(span, []), 1), player.Raid.Clock());
        RaidPlacedZipline placed = Assert.Single(player.Raid.PlacedZiplines.All);
        ulong[] anchors = [PlacedZiplineBunches.Start(0), PlacedZiplineBunches.End(0)];

        ChannelBunch bunch = player.Raid.PlacedZiplineBunches.Lines.OpenBunch(0, 300, 1, span);
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        _ = MustMapGuids.Read(reader);
        Assert.Equal(PlacedZiplineBunches.Line(0), NetGuid.Read(reader));
        _ = NetGuid.Read(reader);
        _ = NetGuid.Read(reader);

        // The place: a full vector; the line has no rotation, scale or velocity of its own.
        Assert.Equal((true, false), (reader.ReadBit(), reader.ReadBit()));
        Assert.Equal(placed.Start, new Vector3D(Component(), Component(), Component()));
        Assert.Equal(0UL, reader.ReadBits(3));

        ValueCodec values = new(GameReplication.Catalog, [KnownEnums.NetRole],
            new Dictionary<ulong, string> { [anchors[0]] = ClassPaths.Actor, [anchors[1]] = ClassPaths.Actor, [PlacedZiplineBunches.EndPoint(0)] = ClassPaths.SceneComponent });
        Dictionary<string, object?> content = new PropertyCodec(values).Decode(new PropertyLayout(GameReplication.Catalog, ZiplineClasses.LineReplicationClass),
            ActorContentBlock.Read(reader), swapActorRoles: false);
        Assert.Equal((anchors[1], PlacedZiplineBunches.EndPoint(0)), (content[PropertyNames.EndAttachmentActor], content[PropertyNames.EndAttachmentComponent]));
        Assert.Equal(anchors[0], content[$"{PropertyNames.AttachmentReplication}.{PropertyNames.AttachParent}"]);

        // What the client computes from the attachment is where the line is, which has no rotation of its own.
        Vector3D offset = Assert.IsType<Vector3D>(content[$"{PropertyNames.AttachmentReplication}.{PropertyNames.LocationOffset}"]);
        Double3 shown = Double3.From(span.Start.Location) + Double3.From(span.Start.Rotation.Rotate(offset));
        Assert.InRange((shown - Double3.From(placed.Start)).Length(), 0, 0.1);
        Rotator turn = Assert.IsType<Rotator>(content[$"{PropertyNames.AttachmentReplication}.{PropertyNames.RotationOffset}"]);
        Assert.InRange((Double3.From(span.Start.Rotation.Rotate(turn.Rotate(new Vector3D(1, 0, 0)))) - Double3.From(new Vector3D(1, 0, 0))).Length(), 0, 0.01);
        return;

        double Component() => BitConverter.UInt64BitsToDouble(reader.ReadBits(64));
    }

    [RealDataFact]
    public void Another_raider_rides_it()
    {
        ScriptedRaiders raid = Field(Rope());
        RaidPlacedZipline placed = Put(raid);
        ScriptedPlayer other = raid.Join(Other, InventoryTests.StandardLoadout() with { UserId = Other });
        raid.StandAt(other, placed.Start with { Z = 0 });
        raid.Run(1);

        raid.Press(other, PlacedZiplineBunches.AttachInteraction(placed.Index));
        raid.Run(0.1);
        Assert.Equal(placed.Line, other.Channels.SimulatedCharacter?.Zipline?.Line);
    }

    [RealDataFact]
    public void It_goes_with_the_barricade_it_stands_on_and_its_line_first()
    {
        ScriptedRaiders raid = Field(Rope());
        ScriptedPlayer player = raid.First;
        RaidBarricade barricade = player.Raid.Barricades.Place(new RoundShooter(player.Member.Id, 0, 0, default, false), Kit(), new DeployPlacement(new Vector3D(2000, 0, 0), default), raid.World);
        RaidPlacedZipline placed = Put(raid, [.. barricade.Bodies]);
        raid.Run(1.5);
        Assert.Equal(3, Opened(player).Length);

        Assert.True(player.Raid.Barricades.Hurt(barricade.Index, barricade.Health, null, raid.World));
        raid.Run(1);

        Assert.True(player.Raid.PlacedZiplines.All[placed.Index].Gone);
        int[] closed = [.. player.Sent.Where(bunch => bunch.CloseReason == Bunches.Destroyed && Channels(player).Contains(bunch.Channel)).Select(bunch => bunch.Channel)];
        Assert.Equal(3, closed.Length);
        Assert.Equal(closed.Max(), closed[0]);
    }

    /// <summary>Its cable goes through no ARC. The made-up one hangs under a line that is otherwise free.</summary>
    [RealDataFact]
    public void An_arc_is_in_its_way()
    {
        DeployableZiplineDefinition rope = Rope();
        ScriptedPlayer player = Field(rope).First;
        Assert.NotNull(Placing().Find(rope));

        Assert.NotNull(player.Raid.Arcs.Spawn(Arcs.Wasp, new Vector3D(1000, 0, 295), default));
        Assert.Null(Placing().Find(rope));
        return;

        MinePlacing Placing() => Assert.IsType<MinePlacing>(player.Raid.PlacingFor(new CameraView(new Vector3D(0, 0, 160), default), player.Raid.Clock(), default(Vector3D)));
    }

    [Fact]
    public void Synthetic_zipline_site_finds_valid_span_and_rejects_blocked_or_out_of_reach()
    {
        PlacementFlags everything = PlacementFlags.BlocksPawn | CollisionChannelMask.Of(CollisionChannel.Visibility);
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        builder.AddPlacement(
            builder.AddBody(SyntheticMaps.Body("floor", boxes: [SyntheticMaps.Box(new Vector3(9000, 9000, 50))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex }),
            cell,
            SyntheticMaps.At(0, 0, -50),
            everything);
        builder.AddPlacement(
            builder.AddBody(SyntheticMaps.Body("wall", boxes: [SyntheticMaps.Box(new Vector3(20, 500, 500))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex }),
            cell,
            SyntheticMaps.At(1200, 0, 500),
            everything);
        CollisionWorld world = new(builder.Build());
        DeployableZiplineAnchor anchor = new("/Game/Test/BP_Anchor.BP_Anchor_C", Height: 120, Cable: new Vector3D(0, 0, 100), LinePoint: new Vector3D(0, 0, 100));
        DeployableZiplineDefinition rope = new(
            "DA_Test_Zipline",
            "/Game/Test/BP_Zipline.BP_Zipline_C",
            ConsumedOnUse: true,
            Reach: 4000,
            Shortest: 200,
            Longest: 5000,
            anchor,
            anchor,
            "/Game/Test/BP_Line.BP_Line_C",
            DeploymentTime: 0.5,
            ThresholdHome: 150,
            []);

        ZiplineSite clear = new(world, rope, _ => false, (_, _) => false);
        ZiplinePlace? place = clear.Find(new Vector3D(0, 0, 160), new Rotator(0, 0, 0), default);
        Assert.NotNull(place);
        Assert.Equal(2, place.On.Length);

        ZiplineSite arcBlocked = new(world, rope, _ => false, (_, _) => true);
        Assert.Null(arcBlocked.Find(new Vector3D(0, 0, 160), new Rotator(0, 0, 0), default));

        ZiplineSite surfaceBlocked = new(world, rope, _ => true, (_, _) => false);
        Assert.Null(surfaceBlocked.Find(new Vector3D(0, 0, 160), new Rotator(0, 0, 0), default));

        Assert.Null(clear.Find(new Vector3D(0, 0, 160), new Rotator(60, 0, 0), default));
    }

    [Fact]
    public void Synthetic_zipline_span_preserves_anchor_placements_and_surface_ids()
    {
        DeployPlacement start = new(new Vector3D(300, 0, 0), default);
        DeployPlacement end = new(new Vector3D(2300, 0, 0), new Rotator(0, 180, 0));
        ZiplinePlace place = new(new ZiplineSpan(start, end), [1, 2]);

        Assert.Equal(start, place.Span.Start);
        Assert.Equal(end, place.Span.End);
        Assert.Equal([1, 2], place.On);
    }

    // What the free loadouts put into the belt.
    private static string[] FreeQuickItems()
    {
        using JsonDocument file = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(ShippedContent.Directory, "free-loadout.json")), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        return [.. Find(file.RootElement)];

        static IEnumerable<string> Find(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().SelectMany(member => member.NameEquals("quickUse")
                ? member.Value.EnumerateArray().Select(item => item.GetProperty("item").GetString()!)
                : Find(member.Value)),
            JsonValueKind.Array => element.EnumerateArray().SelectMany(Find),
            _ => [],
        };
    }

    private static DeployableZiplineDefinition Rope()
    {
        Assert.SkipWhen(TestGameData.Data.Items.DeployableZiplines.IsEmpty, "The game data was extracted before it held the ziplines.");
        return TestGameData.Data.Items.DeployableZiplines.Single();
    }

    private static BarricadeDefinition Kit()
    {
        Assert.SkipWhen(TestGameData.Data.Items.Barricades.IsEmpty, "The game data was extracted before it held the barricades.");
        return TestGameData.Data.Items.Barricades.Single();
    }

    // Takes the zipline in the belt in hand, once the effect of spawning in has ended.
    private static void Draw(ScriptedRaiders raid)
    {
        RaidInventory inventory = raid.First.Member.Inventory;
        raid.Run(SpawnInEffect.Seconds);
        raid.Equip(raid.First, inventory.Containers[inventory.Belt].Items[0]!);
        raid.Run(2);
        Control(raid, Allowed);
    }

    // Two ziplines in the belt of a raider who stands on the floor and looks level along X, with a wall in the way or not.
    private static ScriptedRaiders Field(DeployableZiplineDefinition rope, bool wall = false)
    {
        PlacementFlags everything = PlacementFlags.BlocksPawn | CollisionChannelMask.Of(CollisionChannel.Visibility);
        MapCollisionBuilder floor = SyntheticMaps.Builder();
        int cell = floor.AddCell("/Game/Cell", []);
        floor.AddPlacement(floor.AddBody(Box("floor", new Vector3(9000, 9000, 50))), cell, SyntheticMaps.At(0, 0, -50), everything);
        if (wall)
        {
            floor.AddPlacement(floor.AddBody(Box("wall", new Vector3(20, 500, 500))), cell, SyntheticMaps.At(400, 0, 500), everything);
        }

        MapCollisionBuilder shapes = SyntheticMaps.Builder();
        shapes.AddPlacement(shapes.AddBody(Box("barricade", new Vector3(20, 160, 185))), shapes.AddCell(Kit().ActorPackage, []), SyntheticMaps.At(0, 0, 185), everything);
        ScriptedRaiders raid = new(new ScriptedPlayer(
            loadout: HealingItemUseTests.AddBeltItem(WeaponTests.WithWeapons(), 0, TestGameData.Data.Items.ByTechnicalName[rope.TechnicalName].AssetId, 2),
            collision: floor.Build(), arrivals: shapes.Build())
        {
            Yaw = 0,
            Camera = (160, 0),
        });
        raid.StandAt(raid.First, default);
        return raid;

        static CollisionBody Box(string name, Vector3 half) =>
            SyntheticMaps.Body(name, boxes: [SyntheticMaps.Box(half)]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
    }

    // One input frame of the first raider, and a tick of the raid.
    private static void Control(ScriptedRaiders raid, ulong flags)
    {
        raid.Control(raid.First, flags);
        raid.ServeWithoutInput(raid.First);
    }

    private static RaidPlacedZipline Put(ScriptedRaiders raid, params int[] on)
    {
        ZiplineSpan span = new(new DeployPlacement(new Vector3D(300, 0, 0), default), new DeployPlacement(new Vector3D(2300, 0, 0), new Rotator(0, 180, 0)));
        ScriptedPlayer player = raid.First;
        player.Raid.PutDown(player.Member, new PutUpZipline(Rope(), new ZiplinePlace(span, [.. on]), 1), player.Raid.Clock());
        return player.Raid.PlacedZiplines.All[^1];
    }

    private static ChannelRange Channels(ScriptedPlayer player) => player.Raid.Channels.PlacedZiplines;

    // The actors the client got on the ziplines' channels, in order.
    private static ulong[] Opened(ScriptedPlayer player) => [.. player.Sent.Where(bunch => bunch.Opened && Channels(player).Contains(bunch.Channel)).Select(Actor)];

    private static ulong Actor(ChannelBunch opened)
    {
        BitReader reader = new(opened.Payload, opened.PayloadBits);
        if (opened.MustBeMapped)
        {
            _ = MustMapGuids.Read(reader);
        }

        return NetGuid.Read(reader);
    }
}
