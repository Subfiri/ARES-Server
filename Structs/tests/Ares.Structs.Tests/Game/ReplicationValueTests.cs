using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Tests.Game;

public sealed class ReplicationValueTests
{
    private static ReplicationCatalog Catalog => GameReplication.Catalog;

    private static ValueCodec Values(IReadOnlyDictionary<ulong, string>? mappedObjects = null) =>
        new(Catalog, [KnownEnums.NetRole, KnownEnums.GamePhase, KnownEnums.ViewTargetBlendFunction], mappedObjects);

    [Theory]
    [InlineData(-128, 0x80)]
    [InlineData(-1, 0xff)]
    [InlineData(0, 0x00)]
    [InlineData(1, 0x01)]
    [InlineData(127, 0x7f)]
    public void Signed_bytes_use_eight_bits_and_preserve_the_sign(int value, byte encoded)
    {
        ValueCodec codec = Values();
        PropertyDefinition property = Catalog.Property(StructPaths.QuantizedVectorInt8 + ".X");
        BitWriter writer = new();
        codec.Write(writer, property, (sbyte)value);
        Assert.Equal(8, writer.Length);
        Assert.Equal(new[] { encoded }, writer.ToArray());
        Assert.Equal((sbyte)value, Assert.IsType<sbyte>(codec.Read(new BitReader([encoded], 8), property)));
    }

    [Fact]
    public void A_soft_reference_is_a_set_bit_and_the_object_path()
    {
        const string Level = "/Game/Maps/Cave.Cave";
        ValueCodec codec = Values();
        PropertyDefinition property = Catalog.Property($"{ClassPaths.PioneerPlayerController}.{FunctionNames.LoadLevelInstanceBySoftObjectPtr}.{PropertyNames.InLevel}");
        BitWriter expected = new();
        expected.WriteBit(true);
        expected.WriteString(Level);
        BitWriter writer = new();
        codec.Write(writer, property, Level);

        Assert.Equal((expected.Length, Convert.ToHexString(expected.ToArray())), (writer.Length, Convert.ToHexString(writer.ToArray())));
        Assert.Equal(Level, codec.Read(new BitReader(writer.ToArray(), writer.Length), property));

        // One sent by its id instead cannot be read.
        Assert.Throws<InvalidPacketException>(() => codec.Read(new BitReader(new byte[2], 16), property));
    }

    [Fact]
    public void A_tag_container_is_its_number_of_tags_and_the_tags_or_a_set_bit_when_empty()
    {
        ValueCodec codec = Values();
        PropertyDefinition container = Catalog.Property("/Script/Angelscript.StageInfo.Tags");
        PropertyDefinition single = Catalog.Property("/Script/Angelscript.PioneerGameState.LocationTag");
        GameplayTag[] tags = [new("GameMode.Salvage"), new("GameMode.Stage.HideTimer")];
        BitWriter expected = new();
        expected.WriteBit(false);
        expected.WriteBits(2, 6);
        foreach (GameplayTag tag in tags)
        {
            codec.Write(expected, single, tag);
        }

        BitWriter writer = new();
        codec.Write(writer, container, new GameplayTagContainer(tags));
        Assert.Equal((expected.Length, Convert.ToHexString(expected.ToArray())), (writer.Length, Convert.ToHexString(writer.ToArray())));
        Assert.Equal(tags, Assert.IsType<GameplayTagContainer>(codec.Read(new BitReader(writer.ToArray(), writer.Length), container)).Tags);

        BitWriter empty = new();
        codec.Write(empty, container, new GameplayTagContainer([]));
        Assert.Equal((1, "01"), (empty.Length, Convert.ToHexString(empty.ToArray())));
        Assert.Empty(Assert.IsType<GameplayTagContainer>(codec.Read(new BitReader(empty.ToArray(), empty.Length), container)).Tags);

        GameplayTagContainer full = new([.. Enumerable.Repeat(tags[0], GameplayTagContainer.MaxTags + 1)]);
        Assert.Throws<InvalidPacketException>(() => codec.Write(new BitWriter(), container, full));
    }

    [Fact]
    public void Property_blocks_match_the_reference_for_every_class()
    {
        PropertyCodec codec = new(Values());
        foreach ((string classPath, Dictionary<string, object?> changes, string encoded, long bits) in ReplicationValueVectors.Properties)
        {
            PropertyLayout layout = new(Catalog, classPath);
            foreach ((string path, object? value) in changes)
            {
                PropertyDefinition property = Catalog.Property(layout.Command(path).Property);
                Assert.True(
                    Accepts(property, value),
                    $"{classPath} {path}: {property.Kind} rejects {value?.GetType().Name}");
            }

            ActorContentBlock block = codec.Encode(layout, changes);
            Assert.Equal((encoded, bits), (Convert.ToHexStringLower(block.Payload), block.PayloadBits));

            Dictionary<string, object?> decoded = codec.Decode(layout, block, swapActorRoles: false);
            Assert.Equal(changes.Keys.Order(StringComparer.Ordinal), decoded.Keys.Order(StringComparer.Ordinal));
            ActorContentBlock again = codec.Encode(layout, decoded);
            Assert.Equal(encoded, Convert.ToHexStringLower(again.Payload));
        }
    }

    [Fact]
    public void Function_calls_match_the_reference_for_every_class()
    {
        RpcCodec codec = new(Values(new Dictionary<ulong, string> { [20] = PlayerClasses.Pawn.Class }));
        foreach ((string classPath, string function, RpcDirection direction, Dictionary<string, object?> parameters, string encoded, long bits)
                 in ReplicationValueVectors.Rpcs)
        {
            ActorContentBlock block = codec.Call(classPath, function, parameters, direction);
            Assert.Equal((encoded, bits), (Convert.ToHexStringLower(block.Payload), block.PayloadBits));

            (NetField field, ActorFieldPayload payload) = Assert.Single(codec.ReadFields(classPath, block, direction));
            Assert.Equal(function, field.Name);
            if (field.Function!.Parameters.Any(path => Catalog.Property(path).Kind == PropertyKind.TextProperty))
            {
                continue;
            }

            Dictionary<string, object?> decoded = codec.ReadParameters(field, payload);
            Assert.Equal(encoded, Convert.ToHexStringLower(codec.Call(classPath, function, decoded, direction).Payload));
        }
    }

    [Fact]
    public void Texts_are_sent_as_their_string_table_entry()
    {
        RpcCodec codec = new(new ValueCodec(Catalog, [KnownEnums.AnnouncementPriority]));
        Dictionary<string, object?> data = new()
        {
            [PropertyNames.Format] = StageTimeAnnouncements.Format,
            [PropertyNames.Timeout] = StageTimeAnnouncements.DisplaySeconds,
            [PropertyNames.Tag] = new GameplayTag(StageTimeAnnouncements.All[0].Tag),
            [PropertyNames.AdditionalTag] = new GameplayTag(StageTimeAnnouncements.All[0].DialogueTag),
            [PropertyNames.Priority] = (ulong)AnnouncementPriority.Critical,
        };
        ActorContentBlock block = codec.Call(ClassPaths.GameModeAnnouncementComponent, FunctionNames.ClientOnStageTimeAnnouncement,
            new Dictionary<string, object?> { [PropertyNames.Data] = data }, RpcDirection.Client);

        // The presence bit, the text and the display time.
        (NetField field, ActorFieldPayload payload) = Assert.Single(codec.ReadFields(ClassPaths.GameModeAnnouncementComponent, block, RpcDirection.Client));
        Assert.Equal(
            "0100000016b8000000bc1c85b595bd40a5bdb99595c9bd5425bd30bd8d85b1a5e985d1a5bdb9bd4c517d51a5b595b94c517d51a5b5950100000000"
                + "44000000183d493505517d49153505253925391d01000000000000",
            Convert.ToHexStringLower(payload.Payload)[..172]);

        IReadOnlyDictionary<string, object> decoded = Assert.IsType<IReadOnlyDictionary<string, object>>(codec.ReadParameters(field, payload)[PropertyNames.Data], exactMatch: false);
        Assert.Equal(data.OrderBy(pair => pair.Key, StringComparer.Ordinal), decoded.Select(pair => KeyValuePair.Create(pair.Key, (object?)pair.Value)).OrderBy(pair => pair.Key, StringComparer.Ordinal));
        Assert.Throws<InvalidPacketException>(() => LocalizedText.Read(new BitReader(new byte[16], 128)));
    }

    [Fact]
    public void Formatted_texts_are_sent_with_what_they_are_filled_in_with()
    {
        LocalizedText text = ExtractionShutdowns.WarningText("DAM_SWAMPLIFT_TITLE");
        BitWriter writer = new();
        text.Write(writer);
        BitReader reader = new(writer.ToArray(), writer.Length);
        Assert.Equal(text, LocalizedText.Read(reader));
        Assert.Equal(0, reader.Remaining);

        // The flags and type of the formatted text, then those of the text to fill in.
        Assert.StartsWith("0100000002" + "000000000b", Convert.ToHexStringLower(writer.ToArray()), StringComparison.Ordinal);

        LocalizedText nested = new InvariantText("a");
        for (int depth = 0; depth < 4; depth++)
        {
            nested = new OrderedFormatText(nested, []);
        }

        writer = new BitWriter();
        nested.Write(writer);
        Assert.Throws<InvalidPacketException>(() => LocalizedText.Read(new BitReader(writer.ToArray(), writer.Length)));
    }

    [Fact]
    public void An_array_in_an_array_element_is_sent_whole_under_the_number_of_its_member()
    {
        PropertyCodec codec = new(Values());
        PropertyLayout layout = new(Catalog, ClassPaths.ElectromagneticLightningStorm);
        Dictionary<string, object?>[] bolts = [Bolt(1, new Vector3D(-250, 40, 0), new Vector3D(250, -40, 7)), Bolt(2, new Vector3D(0, 0, 0))];
        ActorContentBlock block = codec.Encode(layout, new Dictionary<string, object?>
        {
            [PropertyNames.LightningRequestsReplicated] = bolts.Select(object? (bolt) => new SparseElement(bolt)).ToArray(),
        });

        object?[] decoded = Assert.IsType<object?[]>(codec.Decode(layout, block, swapActorRoles: false)[PropertyNames.LightningRequestsReplicated], exactMatch: false);
        Assert.Equal(2, decoded.Length);
        foreach ((object? element, Dictionary<string, object?> bolt) in decoded.Zip(bolts))
        {
            IReadOnlyDictionary<string, object?> members = element as IReadOnlyDictionary<string, object?> ?? Assert.IsType<SparseElement>(element).Members;
            Assert.Equal(bolt.Keys.Order(), members.Keys.Order());
            Assert.All(bolt, member => Assert.Equal(member.Value, members[member.Key]));
        }

        ActorContentBlock none = codec.Encode(layout, new Dictionary<string, object?> { [PropertyNames.LightningRequestsReplicated] = Array.Empty<object?>() });
        Assert.Empty(Assert.IsType<IEnumerable<object?>>(codec.Decode(layout, none, swapActorRoles: false)[PropertyNames.LightningRequestsReplicated], exactMatch: false));
        return;

        static Dictionary<string, object?> Bolt(ushort id, params object?[] places) => new()
        {
            [PropertyNames.RelativeHitLocations] = places,
            [PropertyNames.LightningCenter] = new Vector3D(100, 200, 300),
            [PropertyNames.ServerLightingStrikeTimestampsOffsetsInFrames] = places.Select(object? (_, index) => (ulong)(index * 6)).ToArray(),
            [PropertyNames.TimeStampServer] = 61.5,
            [PropertyNames.UniqueId] = id,
        };
    }

    [Fact]
    public void Sparse_struct_elements_skip_the_numbers_of_the_members_they_leave_out()
    {
        // The struct has eight members: the location is its first, the rotation and the place it spawns at its last two.
        PropertyCodec codec = new(Values());
        PropertyLayout layout = new(Catalog, ClassPaths.DistantArcActivityManager);
        Dictionary<string, object?> first = new()
        {
            [PropertyNames.ImpactLocation] = new Vector3D(1, 2, 3),
            [PropertyNames.SpawnRotation] = new Rotator(0, 90, 0),
            [PropertyNames.SpawnLocation] = new Vector3D(4, 5, 6),
        };
        Dictionary<string, object?> second = new() { [PropertyNames.ImpactLocation] = new Vector3D(7, 8, 9) };
        ActorContentBlock block = codec.Encode(layout, new Dictionary<string, object?>
        {
            [PropertyNames.ImpactEffectData] = (object?[])[new SparseElement(first), new SparseElement(second)],
        });

        BitReader reader = new(block.Payload, block.PayloadBits);
        Assert.False(reader.ReadBit());
        Assert.Equal((21U, 2UL), (reader.ReadPacked(), reader.ReadBits(16)));
        Assert.Equal((1U, new Vector3D(1, 2, 3)), (reader.ReadPacked(), Vector()));
        Assert.Equal((7U, false, true, 0x4000UL, false), (reader.ReadPacked(), reader.ReadBit(), reader.ReadBit(), reader.ReadBits(16), reader.ReadBit()));
        Assert.Equal((8U, new Vector3D(4, 5, 6)), (reader.ReadPacked(), Vector()));
        Assert.Equal((9U, new Vector3D(7, 8, 9)), (reader.ReadPacked(), Vector()));
        Assert.Equal((0U, 0U, 0L), (reader.ReadPacked(), reader.ReadPacked(), reader.Remaining));

        object?[] decoded = Assert.IsType<object?[]>(codec.Decode(layout, block, swapActorRoles: false)[PropertyNames.ImpactEffectData], exactMatch: false);
        Assert.Equal([first, second], decoded.Select(element => Assert.IsType<SparseElement>(element).Members));

        Dictionary<string, object?> unknown = new() { [PropertyNames.ImpactIndex] = 1 };
        Assert.Throws<InvalidPacketException>(() => codec.Encode(layout, new Dictionary<string, object?> { [PropertyNames.ImpactEffectData] = (object?[])[new SparseElement(unknown)] }));
        return;

        Vector3D Vector() => new(Double(), Double(), Double());

        double Double() => BitConverter.UInt64BitsToDouble(reader.ReadBits(64));
    }

    [Fact]
    public void Quaternions_are_sent_without_their_last_component_which_is_never_negative()
    {
        ValueCodec codec = Values();
        PropertyDefinition property = Catalog.Property("/Script/CoreUObject.Transform.Rotation");
        BitWriter writer = new();
        codec.Write(writer, property, new Quaternion(0, 0, 0.8, -0.6));
        Assert.Equal(192, writer.Length);
        Quaternion read = Assert.IsType<Quaternion>(codec.Read(new BitReader(writer.ToArray(), writer.Length), property));
        Assert.Equal((-0.8, 0.6), (read.Z, Math.Round(read.W, 12)));
        Assert.Throws<InvalidPacketException>(() => codec.Write(new BitWriter(), property, new Quaternion(1, 1, 0, 0)));
    }

    [Fact]
    public void Arrays_of_structs_number_their_members_through_the_whole_array()
    {
        PropertyCodec codec = new(Values(new Dictionary<ulong, string> { [9] = ClassPaths.SalvageExtractionPointElevator, [11] = ClassPaths.SalvageExtractionPointMetro }));
        PropertyLayout layout = new(Catalog, ClassPaths.ExtractionPointInfoComponent);
        object?[] list = [Entry(9, 0), Entry(11, 300)];
        ActorContentBlock block = codec.Encode(layout, new Dictionary<string, object?> { [PropertyNames.ExtractionPointInfoList] = list });

        BitReader reader = new(block.Payload, block.PayloadBits);
        Assert.False(reader.ReadBit());
        Assert.Equal((uint)layout.Command(PropertyNames.ExtractionPointInfoList).Handle, reader.ReadPacked());
        Assert.Equal(2UL, reader.ReadBits(16));
        Assert.Equal((1U, 9UL, 2U), (reader.ReadPacked(), NetGuid.Read(reader), reader.ReadPacked()));
        Assert.Equal(0.0, BitConverter.UInt64BitsToDouble(reader.ReadBits(64)));
        Assert.Equal((3U, 11UL, 4U), (reader.ReadPacked(), NetGuid.Read(reader), reader.ReadPacked()));
        Assert.Equal(300.0, BitConverter.UInt64BitsToDouble(reader.ReadBits(64)));
        Assert.Equal((0U, 0U), (reader.ReadPacked(), reader.ReadPacked()));
        Assert.Equal(0, reader.Remaining);
        Assert.Equal(list, codec.Decode(layout, block, swapActorRoles: false)[PropertyNames.ExtractionPointInfoList]);

        Dictionary<string, object?> incomplete = new() { [PropertyNames.ExtractionPoint] = 9UL };
        Assert.Throws<InvalidPacketException>(() => codec.Encode(layout, new Dictionary<string, object?> { [PropertyNames.ExtractionPointInfoList] = (object?[])[incomplete] }));
        return;

        static Dictionary<string, object?> Entry(ulong elevator, double time) =>
            new() { [PropertyNames.ExtractionPoint] = elevator, [PropertyNames.TimeLeftAfterShutdown] = time };
    }

    [Fact]
    public void An_enum_in_an_array_element_takes_the_bits_its_maximum_needs()
    {
        PropertyCodec codec = new(new ValueCodec(Catalog, [PointOfInterestClasses.LootValueEnum], new Dictionary<ulong, string> { [9] = PointOfInterestClasses.MarkerClass }));
        PropertyLayout layout = new(Catalog, PointOfInterestClasses.LootValues);
        object?[] list = [new Dictionary<string, object?> { [PropertyNames.Component] = 9UL, [PropertyNames.ThreatLevel] = (ulong)PointOfInterestLootValue.High }];
        ActorContentBlock block = codec.Encode(layout, new Dictionary<string, object?> { [PropertyNames.DynamicThreat] = list });

        BitReader reader = new(block.Payload, block.PayloadBits);
        Assert.False(reader.ReadBit());
        Assert.Equal((uint)layout.Command(PropertyNames.DynamicThreat).Handle, reader.ReadPacked());
        Assert.Equal(1UL, reader.ReadBits(16));
        Assert.Equal((1U, 9UL, 2U), (reader.ReadPacked(), NetGuid.Read(reader), reader.ReadPacked()));
        Assert.Equal(3UL, reader.ReadBits(3));
        Assert.Equal((0U, 0U), (reader.ReadPacked(), reader.ReadPacked()));
        Assert.Equal(0, reader.Remaining);
        Assert.Equal(list, codec.Decode(layout, block, swapActorRoles: false)[PropertyNames.DynamicThreat]);
    }

    [Fact]
    public void The_numbers_in_an_array_take_the_bits_of_their_type()
    {
        PropertyCodec codec = new(new ValueCodec(Catalog, []));
        PropertyLayout layout = new(Catalog, ClassPaths.PioneerPlayerQuestComponent);
        Dictionary<string, object?> amounts = new()
        {
            [PropertyNames.LargeObjectiveKeys] = new object?[] { 70_000L },
            [PropertyNames.MediumObjectiveTotalProgresses] = new object?[] { (ushort)500, (ushort)1 },
            [PropertyNames.LargeObjectiveTotalProgresses] = new object?[] { 66_000U },
        };
        ActorContentBlock block = codec.Encode(layout, amounts);

        // One bit, then for each array: its handle, how many, each element's number and bits, and the end; at last the end of the block.
        Assert.Equal(1 + (3 * (8 + 16 + 8)) + (3 * 8) + 8 + 64 + (2 * 16) + 32 + 8, block.PayloadBits);
        Assert.Equivalent(amounts, codec.Decode(layout, block, swapActorRoles: false), strict: true);
    }

    [Fact]
    public void Struct_parameters_without_their_own_serializer_are_sent_as_their_members()
    {
        RpcCodec codec = new(Values(new Dictionary<ulong, string> { [13280] = PlayerClasses.Pawn.Class }));
        Dictionary<string, object?> transition = new()
        {
            [PropertyNames.BlendTime] = 0f,
            [PropertyNames.BlendFunction] = (ulong)ViewTargetBlendFunction.Cubic,
            [PropertyNames.BlendExp] = 2f,
            [PropertyNames.LockOutgoing] = false,
        };
        ActorContentBlock block = codec.Call(PlayerClasses.PlayerController.Class, FunctionNames.ClientSetViewTarget,
            new Dictionary<string, object?> { [PropertyNames.A] = 13280UL, [PropertyNames.TransitionParams] = transition }, RpcDirection.Client);

        (NetField field, ActorFieldPayload payload) = Assert.Single(codec.ReadFields(PlayerClasses.PlayerController.Class, block, RpcDirection.Client));
        Assert.Equal(("839d030000000400000008", 86L), (Convert.ToHexStringLower(payload.Payload), payload.PayloadBits));
        Dictionary<string, object?> decoded = codec.ReadParameters(field, payload);
        Assert.Equal(13280UL, decoded[PropertyNames.A]);
        Assert.Equal(transition, Assert.IsType<Dictionary<string, object?>>(decoded[PropertyNames.TransitionParams]));
    }

    /// <summary>
    /// The client finds a call by its number among the class's fields, so a call missing from the schema shifts the
    /// numbers of the ones after it.
    /// </summary>
    [Fact]
    public void Calls_on_the_character_have_the_clients_field_numbers()
    {
        NetFieldTable fields = new RpcCodec(Values()).Fields(PlayerClasses.Pawn.Class);

        Assert.Equal((57, 58, 68, 69),
            (fields.Field(FunctionNames.ClientOnPlayerXpLogUpdated).Index, fields.Field(FunctionNames.ClientPostInitializeAbilitySystem).Index,
                fields.Field(FunctionNames.ServerForceSelfDeath).Index, fields.Count));
    }

    [Fact]
    public void Struct_parameters_given_as_null_are_not_sent()
    {
        RpcCodec codec = new(Values());
        ActorContentBlock block = codec.Call(PlayerClasses.PlayerController.Class, FunctionNames.ReceiveXpData,
            new Dictionary<string, object?> { [PropertyNames.XpEventLog] = null, [PropertyNames.XpBasedRewardsLog] = null }, RpcDirection.Client);

        (NetField field, ActorFieldPayload payload) = Assert.Single(codec.ReadFields(PlayerClasses.PlayerController.Class, block, RpcDirection.Client));
        Assert.Equal((FunctionNames.ReceiveXpData, 2L), (field.Name, payload.PayloadBits));
        Assert.Equal([0], payload.Payload);
        Dictionary<string, object?> decoded = codec.ReadParameters(field, payload);
        Assert.Empty(Assert.IsType<IReadOnlyList<object>>(Assert.IsType<Dictionary<string, object?>>(decoded[PropertyNames.XpEventLog])[PropertyNames.Entries], exactMatch: false));
    }

    [Fact]
    public void Arrays_of_structs_without_their_own_serializer_are_sent_as_their_count_and_each_elements_members()
    {
        RpcCodec codec = new(new ValueCodec(Catalog, [KnownEnums.ExperienceRewardSource]));
        Dictionary<string, object?> log = new() { [PropertyNames.Entries] = new object?[] { Entry(5, 709), Entry(-6, 2350) } };
        Dictionary<string, object?> rewards = new()
        {
            [PropertyNames.Rewards] = new object?[]
            {
                new Dictionary<string, object?>
                {
                    [PropertyNames.Reason] = (ulong)ExperienceRewardSource.ExtractionBoost,
                    [PropertyNames.XpMultiplier] = 0.2,
                    [PropertyNames.ItemAssetId] = 7L,
                    [PropertyNames.ItemAmountGrantedByServer] = 0L,
                    [PropertyNames.SoftCapAmount] = -1L,
                },
            },
        };
        ActorContentBlock block = codec.Call(PlayerClasses.PlayerController.Class, FunctionNames.ReceiveXpData,
            new Dictionary<string, object?> { [PropertyNames.XpEventLog] = log, [PropertyNames.XpBasedRewardsLog] = rewards }, RpcDirection.Client);

        // Worked out by hand: a presence bit, a 16-bit count and 64 + 32 bits per entry, then a presence bit, a 16-bit count
        // and 3 + 4 x 64 bits per reward.
        (NetField field, ActorFieldPayload payload) = Assert.Single(codec.ReadFields(PlayerClasses.PlayerController.Class, block, RpcDirection.Client));
        Assert.Equal(1 + 16 + (2 * 96) + 1 + 16 + 3 + (4 * 64), payload.PayloadBits);
        Assert.Equal("05000a000000000000008a050000f4ffffffffffffff5d120000060040333333333333f9e7000000000000000000000000000000e0ffffffffffffff1f", Convert.ToHexStringLower(payload.Payload));

        Dictionary<string, object?> decoded = codec.ReadParameters(field, payload);
        Assert.Equivalent(log, decoded[PropertyNames.XpEventLog], strict: true);
        Assert.Equivalent(rewards, decoded[PropertyNames.XpBasedRewardsLog], strict: true);
        Assert.Equal(block.Payload, codec.Call(PlayerClasses.PlayerController.Class, FunctionNames.ReceiveXpData, decoded, RpcDirection.Client).Payload);
        Assert.Throws<InvalidPacketException>(() => codec.Call(PlayerClasses.PlayerController.Class, FunctionNames.ReceiveXpData, new Dictionary<string, object?>
        {
            [PropertyNames.XpEventLog] = new Dictionary<string, object?> { [PropertyNames.Entries] = Enumerable.Repeat<object?>(Entry(5, 1), 129).ToArray() },
            [PropertyNames.XpBasedRewardsLog] = null,
        }, RpcDirection.Client));
        return;

        static Dictionary<string, object?> Entry(long category, int amount) => new() { [PropertyNames.CategoryId] = category, [PropertyNames.XpAmount] = amount };
    }

    [Fact]
    public void An_empty_array_of_structs_in_a_struct_is_sent_as_its_count()
    {
        RpcCodec codec = new(Values());
        ActorContentBlock block = codec.Call(PlayerClasses.PlayerController.Class, FunctionNames.ReceiveXpData, new Dictionary<string, object?>
        {
            [PropertyNames.XpEventLog] = new Dictionary<string, object?> { [PropertyNames.Entries] = Array.Empty<object?>() },
            [PropertyNames.XpBasedRewardsLog] = new Dictionary<string, object?> { [PropertyNames.Rewards] = Array.Empty<object?>() },
        }, RpcDirection.Client);

        ActorFieldPayload payload = Assert.Single(codec.ReadFields(PlayerClasses.PlayerController.Class, block, RpcDirection.Client)).Payload;
        Assert.Equal(34, payload.PayloadBits);
        Assert.Equal([1, 0, 2, 0, 0], payload.Payload);
    }

    [Fact]
    public void End_of_round_and_spectator_components_have_their_call_fields()
    {
        RpcCodec codec = new(Values());
        ActorContentBlock quest = codec.Call(ClassPaths.EndOfRoundComponent, FunctionNames.ClientFinalizeQuestProgress,
            new Dictionary<string, object?> { [PropertyNames.PlayerWon] = true }, RpcDirection.Client);
        (NetField questField, ActorFieldPayload questPayload) = Assert.Single(codec.ReadFields(ClassPaths.EndOfRoundComponent, quest, RpcDirection.Client));
        Assert.Equal((3, 1L), (questField.Index, questPayload.PayloadBits));

        // The inventory parameter can be sent as not present, rejects incomplete dicts, and round-trips a full FEndOfRoundInventoryData.
        ActorContentBlock inventory = codec.Call(ClassPaths.EndOfRoundComponent, FunctionNames.ClientFinalizeInventory,
            new Dictionary<string, object?> { [PropertyNames.InData] = null }, RpcDirection.Client);
        Assert.Equal((2, 1L), (codec.ReadFields(ClassPaths.EndOfRoundComponent, inventory, RpcDirection.Client)[0].Field.Index,
            codec.ReadFields(ClassPaths.EndOfRoundComponent, inventory, RpcDirection.Client)[0].Payload.PayloadBits));
        Assert.Throws<InvalidPacketException>(() => codec.Call(ClassPaths.EndOfRoundComponent, FunctionNames.ClientFinalizeInventory,
            new Dictionary<string, object?> { [PropertyNames.InData] = new Dictionary<string, object?>() }, RpcDirection.Client));

        Dictionary<string, object?> emptySnapshot = new()
        {
            ["LoadoutFrameItemAssetId"] = 101L,
            ["AugmentItemAssetId"] = 0L,
            ["Items"] = Array.Empty<object?>(),
            ["Weapon0Index"] = -1,
            ["Weapon1Index"] = -1,
            ["ArmorIndex"] = -1,
            ["BackpackIndices"] = Array.Empty<object?>(),
            ["BeltIndices"] = Array.Empty<object?>(),
            ["AuxiliaryIndices"] = Array.Empty<object?>(),
            ["SafePocketIndices"] = new object?[] { 0 },
            ["LoadoutWeight"] = 1.5,
            ["MaxLoadoutWeight"] = 35.0,
        };
        Dictionary<string, object?> itemGuid = new() { ["A"] = 1, ["B"] = 2, ["C"] = 3, ["D"] = 4 };
        Dictionary<string, object?> itemData = new()
        {
            ["ItemDataAssetBase"] = 0UL,
            ["ItemAssetId"] = 999L,
            ["ItemInstanceId"] = itemGuid,
            ["Amount"] = 2L,
            ["Durability"] = 0.75,
            ["Slots"] = new object?[]
            {
                new Dictionary<string, object?>
                {
                    ["SlotAsset"] = 0UL,
                    ["InstanceId"] = new Dictionary<string, object?> { ["A"] = 5, ["B"] = 6, ["C"] = 7, ["D"] = 8 },
                    ["ItemIndex"] = 1,
                },
            },
        };
        Dictionary<string, object?> populatedSnapshot = new(emptySnapshot)
        {
            ["AugmentItemAssetId"] = 202L,
            ["Items"] = new object?[] { new Dictionary<string, object?> { ["Items"] = new object?[] { itemData } } },
            ["Weapon0Index"] = 0,
            ["BackpackIndices"] = new object?[] { 0 },
        };
        Dictionary<string, object?> fullData = new()
        {
            ["LoadoutStartOfRound"] = populatedSnapshot,
            ["LoadoutEndOfRound"] = emptySnapshot,
        };
        ActorContentBlock fullBlock = codec.Call(ClassPaths.EndOfRoundComponent, FunctionNames.ClientFinalizeInventory,
            new Dictionary<string, object?> { [PropertyNames.InData] = fullData }, RpcDirection.Client);
        (NetField fullField, ActorFieldPayload fullPayload) = Assert.Single(codec.ReadFields(ClassPaths.EndOfRoundComponent, fullBlock, RpcDirection.Client));
        Assert.Equal(2, fullField.Index);
        Dictionary<string, object?> decoded = codec.ReadParameters(fullField, fullPayload);
        Dictionary<string, object?> decodedData = Assert.IsType<Dictionary<string, object?>>(decoded[PropertyNames.InData]);
        Dictionary<string, object?> decodedStart = Assert.IsType<Dictionary<string, object?>>(decodedData["LoadoutStartOfRound"]);
        Assert.Equal(101L, decodedStart["LoadoutFrameItemAssetId"]);
        Assert.Equal(202L, decodedStart["AugmentItemAssetId"]);
        Assert.Equal(0, decodedStart["Weapon0Index"]);
        Assert.Equal(-1, decodedStart["Weapon1Index"]);
        Dictionary<string, object?> decodedEnd = Assert.IsType<Dictionary<string, object?>>(decodedData["LoadoutEndOfRound"]);
        Assert.Equal([0], Assert.IsType<object[]>(decodedEnd["SafePocketIndices"]));
        Assert.Equal(1.5, decodedEnd["LoadoutWeight"]);
        Assert.Equal(35.0, decodedEnd["MaxLoadoutWeight"]);

        NetFieldTable spectator = codec.Fields(ClassPaths.PioneerSpectatorManagerComponent);
        Assert.Equal((5, 2), (spectator.Count, spectator.Field(FunctionNames.ServerReadyToSpectate).Index));
    }

    [Fact]
    public void Parameters_at_their_default_are_omitted_and_decode_with_their_type()
    {
        RpcCodec codec = new(Values());
        foreach ((string classPath, string function, RpcDirection direction, Dictionary<string, object?> parameters, _, _) in ReplicationValueVectors.Rpcs)
        {
            Dictionary<string, object?> defaults = parameters.ToDictionary(pair => pair.Key, pair => Zero(pair.Value));
            if (defaults.Values.Any(value => value is null))
            {
                continue;
            }

            (NetField field, ActorFieldPayload payload) = Assert.Single(codec.ReadFields(classPath, codec.Call(classPath, function, defaults, direction), direction));
            if (field.Function!.Parameters.Any(path => Catalog.Property(path).Kind == PropertyKind.TextProperty))
            {
                continue;
            }

            Assert.All(codec.ReadParameters(field, payload), pair => Assert.Equal(defaults[pair.Key], pair.Value));
        }
    }

    private static object? Zero(object? value) => value switch
    {
        float => 0f,
        double => 0d,
        int => 0,
        uint => 0U,
        long => 0L,
        ulong => 0UL,
        short => (short)0,
        ushort => (ushort)0,
        string => "",
        NetworkName => NetworkName.None,
        bool => false,
        _ => null,
    };

    private static bool Accepts(PropertyDefinition property, object? value)
    {
        try
        {
            if (property.Kind != PropertyKind.ArrayProperty)
            {
                Values().Write(new BitWriter(), property, value);
            }

            return true;
        }
        catch (InvalidPacketException)
        {
            return false;
        }
    }

    [Fact]
    public void A_player_state_unique_id_round_trips()
    {
        PropertyCodec codec = new(Values());
        PropertyLayout layout = new(Catalog, PlayerClasses.PlayerState.Class);
        foreach (UniqueNetId id in (UniqueNetId[])[new UniqueNetId(5, "42", "", false, false), new UniqueNetId(31, "0a1b", "Steam", true, false), UniqueNetId.Empty])
        {
            ActorContentBlock block = codec.Encode(layout, new Dictionary<string, object?> { [PropertyNames.UniqueId] = id });
            Assert.Equal(id, codec.Decode(layout, block, swapActorRoles: false)[PropertyNames.UniqueId]);
        }
    }

    [Fact]
    public void An_interactors_accessible_interactions_are_weak_references_written_like_object_references()
    {
        PropertyLayout layout = new(Catalog, ClassPaths.InteractorComponent);
        PropertyCodec codec = new(Values(new Dictionary<ulong, string> { [20] = MultiProbeClasses.InteractionClass, [22] = PlayerClasses.Pawn.Class }));
        ActorContentBlock block = codec.Encode(layout, new Dictionary<string, object?>
        {
            [PropertyNames.SpecialAccessInteractions] = (object?[])[20UL],
            [PropertyNames.ForcedExitInteraction] = 20UL,
        });
        Dictionary<string, object?> read = codec.Decode(layout, block, swapActorRoles: false);
        Assert.Equal([20UL], Assert.IsType<IEnumerable<object?>>(read[PropertyNames.SpecialAccessInteractions], exactMatch: false));
        Assert.Equal(20UL, read[PropertyNames.ForcedExitInteraction]);

        ActorContentBlock none = codec.Encode(layout, new Dictionary<string, object?> { [PropertyNames.SpecialAccessInteractions] = Array.Empty<object?>() });
        Assert.Empty(Assert.IsType<IEnumerable<object?>>(codec.Decode(layout, none, swapActorRoles: false)[PropertyNames.SpecialAccessInteractions], exactMatch: false));
        Assert.Throws<InvalidPacketException>(() => codec.Encode(layout, new Dictionary<string, object?> { [PropertyNames.SpecialAccessInteractions] = (object?[])[22UL] }));
    }

    [Fact]
    public void Object_parameters_need_a_mapped_object_of_the_right_class()
    {
        RpcCodec codec = new(Values(new Dictionary<ulong, string> { [20] = PlayerClasses.Pawn.Class }));
        Dictionary<string, object?> restart = new() { ["NewPawn"] = 20UL };
        ActorContentBlock block = codec.Call("/Script/Engine.PlayerController", "ClientRestart", restart, RpcDirection.Client);
        Assert.Equal((ReplicationValueVectors.ClientRestart, ReplicationValueVectors.ClientRestartBits), (Convert.ToHexStringLower(block.Payload), block.PayloadBits));
        Assert.Equal(20UL, codec.ReadCall("/Script/Engine.PlayerController", block, RpcDirection.Client).Parameters["NewPawn"]);

        Assert.Throws<InvalidPacketException>(() => codec.Call("/Script/Engine.PlayerController", "ClientRestart", new Dictionary<string, object?> { ["NewPawn"] = 22UL }, RpcDirection.Client));
        Assert.Throws<InvalidPacketException>(() => codec.Call("/Script/Engine.PlayerController", "ClientRestart", restart, RpcDirection.Server));
        Assert.Throws<InvalidPacketException>(() => codec.Call("/Script/Engine.PlayerController", "ClientRestart", new Dictionary<string, object?>(), RpcDirection.Client));
    }

    [Fact]
    public void Unique_net_id_arrays_round_trip()
    {
        ValueCodec codec = Values();
        PropertyDefinition property = Catalog.Property("/Script/Angelscript.EndOfRoundJourneyDataWrapper.FullPlayerList");
        UniqueNetId[] expected =
        [
            new(5, "42", "", false, false),
            new(31, "0a1b", "Steam", true, false),
            UniqueNetId.Empty,
        ];

        BitWriter writer = new();
        codec.Write(writer, property, expected.Cast<object?>().ToArray());
        BitReader reader = new(writer.ToArray(), writer.Length);
        IReadOnlyList<object?> decoded = Assert.IsType<IReadOnlyList<object?>>(codec.Read(reader, property), exactMatch: false);

        Assert.Equal(0, reader.Remaining);
        Assert.Equal(expected, decoded.Cast<UniqueNetId>());
    }
}
